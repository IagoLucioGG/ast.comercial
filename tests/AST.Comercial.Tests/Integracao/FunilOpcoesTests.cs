using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Negocios;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Opções do funil: pode ganhar, pode perder, pode gerar propostas, visualizações, automação por etapa
/// e o prazo da etapa (Negocio.EtapaDesde e o gatilho "Vencido").
/// </summary>
public class FunilOpcoesTests(ApiFixture api) : TesteApi(api)
{
    private static string Marca() => Guid.NewGuid().ToString("N")[..10];

    /// <summary>Funil com duas etapas (prazo de 2 dias na primeira), criado pelo admin com as opções informadas.</summary>
    private async Task<(long Funil, long Etapa1, long Etapa2)> NovoFunilAsync(object? config = null, int? prazoEtapa1 = 2)
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var funil = IdDe(await CriarAsync(admin, "/odata/Funis", new { Nome = Unico("Funil"), Ordem = 30 }));
        var e1 = IdDe(await CriarAsync(admin, $"/odata/Funis({funil})/Etapas", new { Nome = "Início", Ordem = 1, DiasParaExpirar = prazoEtapa1 }));
        var e2 = IdDe(await CriarAsync(admin, $"/odata/Funis({funil})/Etapas", new { Nome = "Fechamento", Ordem = 2 }));
        if (config is not null)
            await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({funil})", config), HttpStatusCode.OK);
        return (funil, e1, e2);
    }

    private Task<long> NegocioNoFunilAsync(long funil, long etapa, string titulo = "Negócio de funil")
        => NovoNegocioAsync(C.Ana, titulo: titulo, ajuste: n => (n.FunilId, n.EtapaId) = (funil, etapa));

    private Task DefinirEtapaDesdeAsync(long negocio, DateTime quando)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Negocios.IgnoreQueryFilters().Where(n => n.Id == negocio)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.EtapaDesde, quando)));

    private static object Acao(string tipo, object? configuracao = null) => new { tipo, configuracao = configuracao ?? new { } };

    // ---- Pode ganhar / pode perder ----

    [Fact]
    public async Task Funil_novo_pode_tudo_por_padrao_e_as_opcoes_desligadas_ficam_gravadas()
    {
        var (padrao, _, _) = await NovoFunilAsync();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var lido = (await ListaAsync(admin, $"/odata/Funis?$filter=Id eq {padrao}")).Single();
        foreach (var campo in new[] { "PodeGanhar", "PodePerder", "PodeGerarPropostas", "PermiteKanban", "PermiteTabela" })
            Assert.True(Prop(lido, campo).GetBoolean(), campo);

        var criado = await CriarAsync(admin, "/odata/Funis", new { Nome = Unico("Sem tudo"), Ordem = 31, PodeGanhar = false, PodePerder = false, PodeGerarPropostas = false });
        var id = IdDe(criado);
        var f = await Api.NoBancoAsync(C.EmpresaA, db => db.Funis.AsNoTracking().SingleAsync(x => x.Id == id));
        Assert.False(f.PodeGanhar);
        Assert.False(f.PodePerder);
        Assert.False(f.PodeGerarPropostas);
        Assert.True(f.PermiteKanban);
    }

    [Fact]
    public async Task Ganhar_e_recusado_no_funil_que_nao_permite()
    {
        var (funil, etapa, _) = await NovoFunilAsync(new { PodeGanhar = false });
        var id = await NegocioNoFunilAsync(funil, etapa);
        using var ana = await ComoAsync(Cenario.EmailAna);

        var corpo = await EsperarAsync(await ana.PostAsync($"/odata/Negocios({id})/Ganhar", null), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("não permite ganhar", corpo);
        // Perder continua valendo.
        await EsperarAsync(await ana.PostAsync($"/odata/Negocios({id})/Perder", Json(new { MotivoPerdaId = C.MotivoPerda })), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Perder_e_recusado_no_funil_que_nao_permite_e_o_patch_de_status_continua_barrado()
    {
        var (funil, etapa, _) = await NovoFunilAsync(new { PodePerder = false });
        var id = await NegocioNoFunilAsync(funil, etapa);
        using var ana = await ComoAsync(Cenario.EmailAna);

        var corpo = await EsperarAsync(await ana.PostAsync($"/odata/Negocios({id})/Perder", Json(new { MotivoPerdaId = C.MotivoPerda })), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("não permite perder", corpo);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { StatusId = C.StatusPerdido }), HttpStatusCode.UnprocessableEntity);
        Assert.Null((await LerNegocioAsync(id)).FechadoEm);
        await EsperarAsync(await ana.PostAsync($"/odata/Negocios({id})/Ganhar", null), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Automacoes_de_ganhar_perder_e_alterar_status_respeitam_as_opcoes_do_funil()
    {
        var marca = Marca();
        var (funil, etapa, _) = await NovoFunilAsync(new { PodeGanhar = false, PodePerder = false });
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        async Task<long> AutomacaoAsync(string sufixo, object acao)
        {
            var resp = await admin.PostAsJsonAsync("/api/automacoes", new
            {
                nome = $"Opções {marca}{sufixo}", entidadeAlvo = "Negocio", gatilho = "Criado", ativo = true,
                filtros = new[] { new { grupo = 0, campoReferencia = "Titulo", operador = "Contem", valor = marca + sufixo } },
                acoes = new[] { acao },
            });
            await EsperarAsync(resp, HttpStatusCode.Created);
            return IdDe(await LerJsonAsync(resp));
        }
        var ganhar = await AutomacaoAsync("a", Acao("GanharNegocio"));
        var perder = await AutomacaoAsync("b", Acao("PerderNegocio", new { motivoPerdaId = C.MotivoPerda }));
        var status = await AutomacaoAsync("c", Acao("AlterarStatus", new { statusId = C.StatusGanho }));

        var ids = new List<long>();
        foreach (var s in new[] { "a", "b", "c" })
        {
            var id = IdDe(await CriarAsync(admin, "/odata/Negocios", new { Titulo = $"Auto {marca}{s}", ClienteId = C.ClienteA, FunilId = funil, EtapaId = etapa, Valor = 1m }));
            await Api.ProcessarFilaAsync(id);
            ids.Add(id);
        }

        foreach (var id in ids) Assert.Null((await LerNegocioAsync(id)).FechadoEm);
        foreach (var (auto, trecho) in new[] { (ganhar, "não permite ganhar"), (perder, "não permite perder"), (status, "não permite ganhar") })
        {
            var exec = await Api.NoBancoAsync(C.EmpresaA, db => db.ExecucoesAutomacao.IgnoreQueryFilters().AsNoTracking()
                .Where(e => e.AutomacaoId == auto && e.Status != StatusExecucao.FalhaFiltro).SingleAsync());
            Assert.Equal(StatusExecucao.Falha, exec.Status);
            Assert.Contains(trecho, exec.Erro);
        }
    }

    // ---- Pode gerar propostas ----

    [Fact]
    public async Task Proposta_ligada_a_negocio_de_funil_que_nao_permite_e_recusada()
    {
        var (funil, etapa, _) = await NovoFunilAsync(new { PodeGerarPropostas = false });
        var (livre, etapaLivre, _) = await NovoFunilAsync();
        var bloqueado = await NegocioNoFunilAsync(funil, etapa);
        var liberado = await NegocioNoFunilAsync(livre, etapaLivre);
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        var corpo = await EsperarAsync(await admin.PostAsync("/odata/Propostas", Json(new { Titulo = Unico("Proposta"), NegocioId = bloqueado, ClienteId = C.ClienteA })), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("não permite gerar propostas", corpo);

        var existente = IdDe(await CriarAsync(admin, "/odata/Propostas", new { Titulo = Unico("Proposta"), NegocioId = liberado, ClienteId = C.ClienteA }));
        // Copiar ou mover a proposta para o negócio do funil bloqueado também é recusado.
        var copia = await EsperarAsync(await admin.PostAsJsonAsync($"/odata/Propostas({existente})/Duplicar", new { negocioId = bloqueado }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("não permite gerar propostas", copia);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({existente})", new { NegocioId = bloqueado }), HttpStatusCode.UnprocessableEntity);

        // Sem negócio, a proposta nasce normalmente; religando o funil, o negócio volta a aceitar.
        await CriarAsync(admin, "/odata/Propostas", new { Titulo = Unico("Avulsa"), ClienteId = C.ClienteA });
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({funil})", new { PodeGerarPropostas = true }), HttpStatusCode.OK);
        await CriarAsync(admin, "/odata/Propostas", new { Titulo = Unico("Proposta"), NegocioId = bloqueado, ClienteId = C.ClienteA });
    }

    // ---- Visualizações ----

    [Fact]
    public async Task Funil_precisa_de_ao_menos_uma_visualizacao()
    {
        var (funil, _, _) = await NovoFunilAsync();
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        var corpo = await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({funil})", new { PermiteKanban = false, PermiteTabela = false }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("ao menos uma visualização", corpo);
        await EsperarAsync(await admin.PostAsync("/odata/Funis", Json(new { Nome = Unico("Sem vista"), PermiteKanban = false, PermiteTabela = false })), HttpStatusCode.UnprocessableEntity);

        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({funil})", new { PermiteKanban = false }), HttpStatusCode.OK);
        var f = await Api.NoBancoAsync(C.EmpresaA, db => db.Funis.AsNoTracking().SingleAsync(x => x.Id == funil));
        Assert.False(f.PermiteKanban);
        Assert.True(f.PermiteTabela);
    }

    // ---- Automação por etapa ----

    [Fact]
    public async Task Etapa_mudou_filtra_pela_etapa_de_destino_com_o_campo_EtapaId()
    {
        var marca = Marca();
        var (funil, e1, e2) = await NovoFunilAsync();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var resp = await admin.PostAsJsonAsync("/api/automacoes", new
        {
            nome = $"Por etapa {marca}", entidadeAlvo = "Negocio", gatilho = "EtapaMudou", ativo = true,
            filtros = new object[]
            {
                new { grupo = 0, campoReferencia = "Titulo", operador = "Contem", valor = marca },
                new { grupo = 0, campoReferencia = "EtapaId", operador = "Igual", valor = e2.ToString() },
            },
            acoes = new[] { Acao("CriarTarefa", new { titulo = $"Entrou {marca}" }) },
        });
        await EsperarAsync(resp, HttpStatusCode.Created);
        var automacao = IdDe(await LerJsonAsync(resp));

        var naOutra = await NegocioNoFunilAsync(funil, e2, $"Já na etapa {marca}");
        var id = await NegocioNoFunilAsync(funil, e1, $"Move {marca}");
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { EtapaId = e2 }), HttpStatusCode.OK);
        await Api.ProcessarFilaAsync(id);
        // De volta para a primeira etapa: o filtro não bate.
        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { EtapaId = e1 }), HttpStatusCode.OK);
        await Api.ProcessarFilaAsync(id);

        var tarefas = await Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.AsNoTracking().Where(a => a.NegocioId == id && a.Titulo == $"Entrou {marca}").CountAsync());
        Assert.Equal(1, tarefas);
        var filtradas = await Api.NoBancoAsync(C.EmpresaA, db => db.ExecucoesAutomacao.IgnoreQueryFilters()
            .CountAsync(e => e.AutomacaoId == automacao && e.Status == StatusExecucao.FalhaFiltro));
        Assert.Equal(1, filtradas);
        Assert.Equal(0, await Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.CountAsync(a => a.NegocioId == naOutra)));
    }

    // ---- EtapaDesde ----

    [Fact]
    public async Task EtapaDesde_nasce_com_o_negocio_e_so_muda_quando_a_etapa_muda()
    {
        var (funil, e1, e2) = await NovoFunilAsync();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var antes = DateTime.UtcNow.AddSeconds(-5);

        // Pela API (OData).
        var id = IdDe(await CriarAsync(admin, "/odata/Negocios", new { Titulo = Unico("Entrada"), ClienteId = C.ClienteA, FunilId = funil, EtapaId = e1, EtapaDesde = "2001-01-01T00:00:00Z" }));
        var criado = await LerNegocioAsync(id);
        Assert.True(criado.EtapaDesde > antes && criado.EtapaDesde < DateTime.UtcNow.AddSeconds(5), "criado pela API");

        // Direto no banco (importações e integrações) também nasce preenchido.
        var direto = await LerNegocioAsync(await NegocioNoFunilAsync(funil, e1));
        Assert.True(direto.EtapaDesde > antes, "criado no banco");

        // Editar outro campo, ou tentar gravar EtapaDesde, não mexe.
        var passado = DateTime.UtcNow.AddDays(-10);
        await DefinirEtapaDesdeAsync(id, passado);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({id})", new { Titulo = Unico("Renomeado"), EtapaDesde = DateTime.UtcNow.ToString("O") }), HttpStatusCode.OK);
        Assert.Equal(passado, (await LerNegocioAsync(id)).EtapaDesde, TimeSpan.FromMilliseconds(5));

        // Mover de etapa pela API renova.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({id})", new { EtapaId = e2 }), HttpStatusCode.OK);
        Assert.True((await LerNegocioAsync(id)).EtapaDesde > antes, "mudou de etapa");
    }

    [Fact]
    public async Task EtapaDesde_renova_na_automacao_de_mover_etapa_e_no_remanejamento_de_funil()
    {
        var marca = Marca();
        var (funil, e1, e2) = await NovoFunilAsync();
        var (outro, outraEtapa, _) = await NovoFunilAsync();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var resp = await admin.PostAsJsonAsync("/api/automacoes", new
        {
            nome = $"Mover {marca}", entidadeAlvo = "Negocio", gatilho = "Criado", ativo = true,
            filtros = new[] { new { grupo = 0, campoReferencia = "Titulo", operador = "Contem", valor = marca } },
            acoes = new[] { Acao("MoverEtapa", new { etapaId = e2 }) },
        });
        await EsperarAsync(resp, HttpStatusCode.Created);

        var passado = DateTime.UtcNow.AddDays(-10);
        var antes = DateTime.UtcNow.AddSeconds(-5);
        var id = IdDe(await CriarAsync(admin, "/odata/Negocios", new { Titulo = $"Auto {marca}", ClienteId = C.ClienteA, FunilId = funil, EtapaId = e1 }));
        await DefinirEtapaDesdeAsync(id, passado);
        await Api.ProcessarFilaAsync(id);
        var n = await LerNegocioAsync(id);
        Assert.Equal(e2, n.EtapaId);
        Assert.True(n.EtapaDesde > antes, "automação");

        await DefinirEtapaDesdeAsync(id, passado);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({id})", new { FunilId = outro, EtapaId = outraEtapa }), HttpStatusCode.OK);
        Assert.True((await LerNegocioAsync(id)).EtapaDesde > antes, "remanejamento");
    }

    // ---- Vencido (prazo da etapa) ----

    private sealed class PublicadorTeste : IFilaAutomacaoPublicador
    {
        public ConcurrentBag<EventoAutomacao> Eventos { get; } = [];
        public Task PublicarEventoAsync(EventoAutomacao evento, CancellationToken cancellationToken = default)
        {
            Eventos.Add(evento);
            return Task.CompletedTask;
        }
    }

    private async Task<List<EventoAutomacao>> VarrerAsync(HashSet<long> nossos)
    {
        var pub = new PublicadorTeste();
        await Api.NoBancoAsync(C.EmpresaA, db => VencimentoEtapaNegocios.ExecutarAsync(db, pub, DateTime.UtcNow, CancellationToken.None));
        return [.. pub.Eventos.Where(e => nossos.Contains(e.RegistroId)).OrderBy(e => e.RegistroId)];
    }

    [Fact]
    public async Task Vencido_sai_uma_vez_por_entrada_na_etapa_e_so_para_negocio_aberto_com_prazo()
    {
        var (funil, e1, e2) = await NovoFunilAsync(prazoEtapa1: 2); // e2 não tem prazo
        var vencido = await NegocioNoFunilAsync(funil, e1, "Vencido");
        var noPrazo = await NegocioNoFunilAsync(funil, e1, "No prazo");
        var semPrazo = await NegocioNoFunilAsync(funil, e2, "Etapa sem prazo");
        var perdido = await NegocioNoFunilAsync(funil, e1, "Perdido");
        var nossos = new HashSet<long> { vencido, noPrazo, semPrazo, perdido };
        await DefinirEtapaDesdeAsync(vencido, DateTime.UtcNow.AddDays(-3));
        await DefinirEtapaDesdeAsync(noPrazo, DateTime.UtcNow.AddDays(-1));
        await DefinirEtapaDesdeAsync(semPrazo, DateTime.UtcNow.AddDays(-30));
        await DefinirEtapaDesdeAsync(perdido, DateTime.UtcNow.AddDays(-30));
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.PostAsync($"/odata/Negocios({perdido})/Perder", Json(new { MotivoPerdaId = C.MotivoPerda })), HttpStatusCode.NoContent);

        var primeira = await VarrerAsync(nossos);
        var evento = Assert.Single(primeira);
        Assert.Equal((vencido, "Negocio", "Vencido"), (evento.RegistroId, evento.EntidadeAlvo, evento.Gatilho));
        Assert.Contains($"\"EtapaId\":{e1}", evento.DadosEvento);
        Assert.Empty(await VarrerAsync(nossos)); // não repete

        // Saiu da etapa e voltou: é uma entrada nova, e o aviso volta a valer quando passar do prazo de novo.
        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({vencido})", new { EtapaId = e2 }), HttpStatusCode.OK);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({vencido})", new { EtapaId = e1 }), HttpStatusCode.OK);
        Assert.Empty(await VarrerAsync(nossos)); // acabou de entrar
        // Simula o tempo passando: o aviso da primeira entrada foi há 20 dias e a entrada nova, há 3.
        await Api.NoBancoAsync(C.EmpresaA, db => db.Negocios.IgnoreQueryFilters().Where(n => n.Id == vencido)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.EtapaDesde, DateTime.UtcNow.AddDays(-3)).SetProperty(n => n.PrazoEtapaNotificadoEm, DateTime.UtcNow.AddDays(-20))));
        Assert.Equal([vencido], (await VarrerAsync(nossos)).Select(e => e.RegistroId));
        Assert.Empty(await VarrerAsync(nossos));

        // O prazo apertou depois: quem estava no prazo vence na varredura seguinte.
        await DefinirEtapaDesdeAsync(noPrazo, DateTime.UtcNow.AddDays(-5));
        Assert.Equal([noPrazo], (await VarrerAsync(nossos)).Select(e => e.RegistroId));
    }

    [Fact]
    public async Task Gatilho_Vencido_aceita_automacao_de_negocio_e_roda_com_filtro_por_etapa()
    {
        var marca = Marca();
        var (funil, e1, _) = await NovoFunilAsync(prazoEtapa1: 1);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var resp = await admin.PostAsJsonAsync("/api/automacoes", new
        {
            nome = $"Vencido {marca}", entidadeAlvo = "Negocio", gatilho = "Vencido", ativo = true,
            filtros = new object[]
            {
                new { grupo = 0, campoReferencia = "Titulo", operador = "Contem", valor = marca },
                new { grupo = 0, campoReferencia = "EtapaId", operador = "Igual", valor = e1.ToString() },
            },
            acoes = new[] { Acao("CriarTarefa", new { titulo = $"Cobrar {marca}" }) },
        });
        await EsperarAsync(resp, HttpStatusCode.Created);

        var catalogo = await LerJsonAsync(await admin.GetAsync("/api/automacoes/catalogo"));
        var vencido = Prop(catalogo, "gatilhos").EnumerateArray().Single(g => Prop(g, "valor").GetString() == "Vencido");
        Assert.True(Prop(vencido, "implementado").GetBoolean());
        await EsperarAsync(await admin.PostAsJsonAsync("/api/automacoes", new
        {
            nome = $"Vencido cliente {marca}", entidadeAlvo = "Cliente", gatilho = "Vencido", ativo = true, acoes = new[] { Acao("CriarTarefa", new { titulo = "x" }) },
        }), HttpStatusCode.UnprocessableEntity);

        var id = await NegocioNoFunilAsync(funil, e1, $"Parado {marca}");
        await DefinirEtapaDesdeAsync(id, DateTime.UtcNow.AddDays(-4));
        // O varredor real usa o publicador de produção (que enfileira nas automações ativas).
        await Api.NoEscopoAsync(sp => VencimentoEtapaNegocios.ExecutarAsync(
            sp.GetRequiredService<AST.Comercial.Infrastructure.Data.AppDbContext>(), sp.GetRequiredService<IFilaAutomacaoPublicador>(), DateTime.UtcNow, CancellationToken.None));
        await Api.ProcessarFilaAsync(id);

        Assert.Equal(1, await Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.CountAsync(a => a.NegocioId == id && a.Titulo == $"Cobrar {marca}")));
    }

    [Fact]
    public void Regras_puras_do_prazo_da_etapa()
    {
        var agora = new DateTime(2026, 1, 10, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(3, PrazoEtapa.DiasNaEtapa(agora.AddDays(-3).AddHours(-2), agora));
        Assert.Equal(0, PrazoEtapa.DiasNaEtapa(agora.AddDays(1), agora));
        Assert.True(PrazoEtapa.Vencido(agora.AddDays(-3), 2, agora));
        Assert.False(PrazoEtapa.Vencido(agora.AddDays(-2), 2, agora));
        Assert.False(PrazoEtapa.Vencido(agora.AddDays(-30), null, agora));
        Assert.False(PrazoEtapa.Vencido(agora.AddDays(-30), 0, agora));
    }
}
