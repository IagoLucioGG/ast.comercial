using System.Net;
using System.Net.Http.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Auditoria das ações de automação (paridade 5.2): cada ação executa de verdade e pelas regras do sistema
/// (funil, checklist, motivo de perda, ganhar), com cascata controlada e tudo ou nada.
/// Cada automação filtra pela marca no título, para não pegar negócios dos outros testes.
/// </summary>
public class AutomacoesAcoesTests(ApiFixture api) : TesteApi(api)
{
    private static string Marca() => Guid.NewGuid().ToString("N")[..10];

    private static async Task<long> AutomacaoAsync(HttpClient admin, string marca, string gatilho, params object[] acoes)
    {
        var resp = await admin.PostAsJsonAsync("/api/automacoes", new
        {
            nome = $"Ações {marca} {gatilho}", entidadeAlvo = "Negocio", gatilho, ativo = true,
            filtros = new[] { new { grupo = 0, campoReferencia = "Titulo", operador = "Contem", valor = marca } },
            acoes,
        });
        await EsperarAsync(resp, HttpStatusCode.Created);
        return IdDe(await LerJsonAsync(resp));
    }

    private static object Acao(string tipo, object? configuracao = null) => new { tipo, configuracao = configuracao ?? new { } };

    private async Task<long> NegocioPelaApiAsync(HttpClient http, string titulo, long? funil = null, long? etapa = null, long? responsavel = null)
        => IdDe(await CriarAsync(http, "/odata/Negocios", new
        {
            Titulo = titulo, ClienteId = C.ClienteA, FunilId = funil ?? C.FunilPadrao, EtapaId = etapa ?? C.EtapaPadrao,
            Valor = 1000m, ResponsavelId = responsavel,
        }));

    /// <summary>Funil próprio com duas etapas e, se pedido, item obrigatório de checklist na primeira.</summary>
    private Task<(long Funil, long Etapa1, long Etapa2)> FunilAsync(bool comChecklist)
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var funil = new Funil { EmpresaId = C.EmpresaA, Nome = Unico("Funil automação"), Ordem = 80 };
            db.Funis.Add(funil);
            await db.SaveChangesAsync();
            var e1 = new EtapaFunil { EmpresaId = C.EmpresaA, FunilId = funil.Id, Nome = "Entrada", Ordem = 1 };
            var e2 = new EtapaFunil { EmpresaId = C.EmpresaA, FunilId = funil.Id, Nome = "Saída", Ordem = 2 };
            db.EtapasFunil.AddRange(e1, e2);
            await db.SaveChangesAsync();
            if (comChecklist)
            {
                var ck = new ChecklistEtapa { EmpresaId = C.EmpresaA, EtapaFunilId = e1.Id, Nome = "Antes de sair" };
                db.ChecklistsEtapa.Add(ck);
                await db.SaveChangesAsync();
                db.ItensChecklistEtapa.Add(new ItemChecklistEtapa { EmpresaId = C.EmpresaA, ChecklistEtapaId = ck.Id, Texto = "Qualificar", Obrigatorio = true });
                await db.SaveChangesAsync();
            }
            return (funil.Id, e1.Id, e2.Id);
        });

    private Task<Negocio> NegocioAsync(long id)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Negocios.IgnoreQueryFilters().AsNoTracking().SingleAsync(n => n.Id == id));

    private Task<List<ExecucaoAutomacao>> ExecucoesAsync(long automacao)
        => Api.NoBancoAsync(C.EmpresaA, db => db.ExecucoesAutomacao.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.AutomacaoId == automacao && e.Status != StatusExecucao.FalhaFiltro).OrderBy(e => e.Id).ToListAsync());

    [Fact]
    public async Task Mover_etapa_respeita_o_checklist_e_nao_repete_quando_a_regra_recusa()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (funil, e1, e2) = await FunilAsync(comChecklist: true);
        var automacao = await AutomacaoAsync(admin, marca, "Criado",
            Acao("CriarTarefa", new { titulo = $"Antes {marca}" }), Acao("MoverEtapa", new { etapaId = e2 }));

        var id = await NegocioPelaApiAsync(admin, $"Checklist {marca}", funil, e1);
        await Api.ProcessarFilaAsync(id);

        Assert.Equal(e1, (await NegocioAsync(id)).EtapaId);
        var exec = Assert.Single(await ExecucoesAsync(automacao));
        Assert.Equal(StatusExecucao.Falha, exec.Status);
        Assert.Contains("Recusada pela regra", exec.Erro);
        Assert.Contains("Qualificar", exec.Erro);
        // Tudo ou nada: a tarefa da primeira ação foi desfeita; e a fila não tenta de novo.
        Assert.False(await Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.AnyAsync(a => a.Titulo == $"Antes {marca}")));
        Assert.True(await Api.NoBancoAsync(C.EmpresaA, db => db.FilaAutomacao.AnyAsync(f => f.AutomacaoId == automacao && f.Status == StatusFila.FalhaDefinitiva)));
    }

    [Fact]
    public async Task Mover_etapa_dispara_etapa_mudou_em_cascata_com_origem_e_profundidade()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (funil, e1, e2) = await FunilAsync(comChecklist: false);
        var mover = await AutomacaoAsync(admin, marca, "Criado", Acao("MoverEtapa", new { etapaId = e2 }));
        var etiquetar = await AutomacaoAsync(admin, marca, "EtapaMudou", Acao("AdicionarEtiqueta", new { etiquetaId = C.EtiquetaVip }));

        var id = await NegocioPelaApiAsync(admin, $"Cascata {marca}", funil, e1);
        await Api.ProcessarFilaAsync(id); // move a etapa e enfileira "Etapa mudou"
        await Api.ProcessarFilaAsync(id); // etiqueta

        Assert.Equal(e2, (await NegocioAsync(id)).EtapaId);
        Assert.True(await Api.NoBancoAsync(C.EmpresaA, db => db.EtiquetasRegistro.AnyAsync(e => e.RegistroId == id && e.EtiquetaId == C.EtiquetaVip)));
        var item = await Api.NoBancoAsync(C.EmpresaA, db => db.FilaAutomacao.AsNoTracking().SingleAsync(f => f.AutomacaoId == etiquetar && f.RegistroId == id));
        Assert.Equal(mover, item.AutomacaoOrigemId);
        Assert.Equal(1, item.Profundidade);
    }

    [Fact]
    public async Task Perder_exige_o_motivo_do_funil_e_alterar_status_ganha_pelas_regras()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var semMotivo = await AutomacaoAsync(admin, marca + "a", "Criado", Acao("PerderNegocio"));
        var comMotivo = await AutomacaoAsync(admin, marca + "b", "Criado", Acao("PerderNegocio", new { motivoPerdaId = C.MotivoPerda }));
        var ganhar = await AutomacaoAsync(admin, marca + "c", "Criado", Acao("AlterarStatus", new { statusId = C.StatusGanho }));

        var recusado = await NegocioPelaApiAsync(admin, $"Perde sem motivo {marca}a", C.FunilRigido, C.EtapaRigida);
        var perdido = await NegocioPelaApiAsync(admin, $"Perde com motivo {marca}b", C.FunilRigido, C.EtapaRigida);
        var ganho = await NegocioPelaApiAsync(admin, $"Ganha {marca}c");
        foreach (var n in new[] { recusado, perdido, ganho }) await Api.ProcessarFilaAsync(n);

        Assert.Null((await NegocioAsync(recusado)).FechadoEm);
        Assert.Contains("motivo", (await ExecucoesAsync(semMotivo)).Single().Erro, StringComparison.OrdinalIgnoreCase);

        var p = await NegocioAsync(perdido);
        Assert.Equal(C.MotivoPerda, p.MotivoPerdaId);
        Assert.Equal(C.StatusPerdido, p.StatusId);
        Assert.NotNull(p.FechadoEm);
        Assert.Equal(StatusExecucao.Sucesso, (await ExecucoesAsync(comMotivo)).Single().Status);

        var g = await NegocioAsync(ganho);
        Assert.Equal(C.StatusGanho, g.StatusId);
        Assert.NotNull(g.FechadoEm);
        Assert.Equal(StatusExecucao.Sucesso, (await ExecucoesAsync(ganhar)).Single().Status);
    }

    [Fact]
    public async Task Tarefa_herda_o_responsavel_colaborador_entra_e_responsavel_muda()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await AutomacaoAsync(admin, marca, "Criado",
            Acao("CriarTarefa", new { titulo = $"Retorno {marca}", descricao = "Ligar para o decisor" }),
            Acao("CriarTarefa", new { titulo = $"Da Dora {marca}", responsavelId = C.Dora }),
            Acao("AdicionarColaborador", new { usuarioId = C.Bruno }),
            Acao("AlterarResponsavel", new { usuarioId = C.Caio }));

        var id = await NegocioPelaApiAsync(admin, $"Equipe {marca}", responsavel: C.Ana);
        await Api.ProcessarFilaAsync(id);

        var tarefas = await Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.AsNoTracking().Where(a => a.NegocioId == id).ToListAsync());
        var retorno = tarefas.Single(t => t.Titulo == $"Retorno {marca}");
        Assert.Equal(C.Ana, retorno.ResponsavelId);
        Assert.Equal("Ligar para o decisor", retorno.Descricao);
        Assert.Equal(C.ClienteA, retorno.ClienteId);
        Assert.Equal(C.Dora, tarefas.Single(t => t.Titulo == $"Da Dora {marca}").ResponsavelId);
        Assert.True(await Api.NoBancoAsync(C.EmpresaA, db => db.ColaboradoresNegocio.AnyAsync(c => c.NegocioId == id && c.UsuarioId == C.Bruno)));
        Assert.Equal(C.Caio, (await NegocioAsync(id)).ResponsavelId);
    }

    [Fact]
    public async Task Criar_tarefa_com_nao_repetir_nao_duplica_a_tarefa_aberta()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var automacao = await AutomacaoAsync(admin, marca, "Criado",
            Acao("CriarTarefa", new { titulo = $"Retornar {marca}" }),
            Acao("CriarTarefa", new { titulo = $"Retornar {marca}", naoRepetir = true }),
            Acao("CriarTarefa", new { titulo = $"Retornar {marca}" }));

        var id = await NegocioPelaApiAsync(admin, $"Repete {marca}");
        await Api.ProcessarFilaAsync(id);

        // A segunda ação é ignorada (já há uma aberta igual); a terceira, sem a opção, cria normalmente.
        var tarefas = await Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.AsNoTracking()
            .Where(a => a.NegocioId == id && a.Titulo == $"Retornar {marca}").CountAsync());
        Assert.Equal(2, tarefas);
        Assert.Equal(StatusExecucao.Sucesso, (await ExecucoesAsync(automacao)).Single().Status);

        var invalida = await admin.PostAsJsonAsync("/api/automacoes", new
        {
            nome = $"Inválida {marca}", entidadeAlvo = "Negocio", gatilho = "Criado", ativo = true,
            acoes = new[] { Acao("CriarTarefa", new { titulo = "x", naoRepetir = "sim" }) },
        });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalida.StatusCode);
    }

    [Fact]
    public async Task Concluir_tarefa_no_negocio_conclui_as_abertas_dele()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await NovoNegocioAsync(C.Ana, titulo: $"Concluir {marca}");
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            db.Atividades.AddRange(
                new Atividade { EmpresaId = C.EmpresaA, Titulo = "A", NegocioId = id, TipoAtividadeId = C.TipoLigacao },
                new Atividade { EmpresaId = C.EmpresaA, Titulo = "B", NegocioId = id, TipoAtividadeId = C.TipoLigacao });
            await db.SaveChangesAsync();
        });
        await AutomacaoAsync(admin, marca, "Editado", Acao("ConcluirTarefa"));

        await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({id})", new { Valor = 2000m }), HttpStatusCode.OK);
        await Api.ProcessarFilaAsync(id);

        var abertas = await Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.CountAsync(a => a.NegocioId == id && !a.Concluida));
        Assert.Equal(0, abertas);
    }

    [Fact]
    public async Task Editar_dados_grava_campo_personalizado_e_recusa_status_do_negocio()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = IdDe(await CriarAsync(admin, "/odata/Campos", new { Nome = Unico("Origem automática"), Tipo = "Texto", EntidadeAlvo = "Negocio" }));

        var protegido = await admin.PostAsJsonAsync("/api/automacoes", new
        {
            nome = "Status direto", entidadeAlvo = "Negocio", gatilho = "Criado",
            acoes = new[] { new { tipo = "EditarDados", configuracao = new { alteracoes = new[] { new { campo = "StatusId", valor = (object)C.StatusGanho } } } } },
        });
        var corpo = await EsperarAsync(protegido, HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Ganhar, Perder ou Alterar status", corpo);

        await AutomacaoAsync(admin, marca, "Criado",
            Acao("EditarDados", new { alteracoes = new object[] { new { campoId = campo, valor = "Feira" }, new { campo = "PrevisaoFechamento", valor = "2027-05-10" } } }));
        var id = await NegocioPelaApiAsync(admin, $"Campos {marca}");
        await Api.ProcessarFilaAsync(id);

        var valores = await LerJsonAsync(await admin.GetAsync($"/api/valores-campo/negocio/{id}"));
        Assert.Equal("Feira", valores.GetProperty(campo.ToString()).GetString());
        Assert.Equal(new DateTime(2027, 5, 10), (await NegocioAsync(id)).PrevisaoFechamento!.Value.Date);
    }

    [Fact]
    public async Task Acoes_novas_validam_as_referencias()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        async Task Recusa(object acao)
        {
            var resp = await admin.PostAsJsonAsync("/api/automacoes", new { nome = "Inválida", entidadeAlvo = "Negocio", gatilho = "Criado", acoes = new[] { acao } });
            await EsperarAsync(resp, HttpStatusCode.UnprocessableEntity);
        }
        await Recusa(Acao("AdicionarColaborador", new { usuarioId = 999999999L }));
        await Recusa(Acao("AlterarResponsavel", new { }));
        await Recusa(Acao("PerderNegocio", new { motivoPerdaId = 999999999L }));
        await Recusa(Acao("EditarDados", new { alteracoes = new[] { new { campoId = 999999999L, valor = "x" } } }));
        await Recusa(Acao("CriarTarefa", new { titulo = "x", responsavelId = 999999999L }));
    }
}
