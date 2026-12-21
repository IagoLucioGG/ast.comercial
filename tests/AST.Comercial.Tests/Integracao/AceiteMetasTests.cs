using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Aceite do cliente (COM-MET): as cinco métricas fixas das metas (valor ganho, negócios ganhos, negócios criados,
/// atividades concluídas e propostas aprovadas), escopo, validações, cor e permissões.
/// Cada teste usa um funil novo e a meta filtra por ele, para não depender dos dados dos outros testes.
/// </summary>
public class AceiteMetasTests(ApiFixture api) : TesteApi(api)
{
    private static (DateTime Inicio, DateTime Fim) MesAtual()
    {
        var agora = DateTime.UtcNow;
        var inicio = new DateTime(agora.Year, agora.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        return (inicio, inicio.AddMonths(1).AddSeconds(-1));
    }

    /// <summary>Funil novo com uma etapa, só para este teste.</summary>
    private Task<(long Funil, long Etapa)> FunilIsoladoAsync()
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var funil = new Funil { EmpresaId = C.EmpresaA, Nome = Unico("Funil meta"), Ordem = 80 };
            db.Funis.Add(funil);
            await db.SaveChangesAsync();
            var etapa = new EtapaFunil { EmpresaId = C.EmpresaA, FunilId = funil.Id, Nome = "Única", Ordem = 1 };
            db.EtapasFunil.Add(etapa);
            await db.SaveChangesAsync();
            return (funil.Id, etapa.Id);
        });

    private Task<long> NegocioAsync(long funil, long etapa, long responsavel, bool ganho = false)
        => NovoNegocioAsync(responsavel, 1000m, "Meta aceite", funilId: funil, ajuste: n =>
        {
            n.EtapaId = etapa;
            if (!ganho) return;
            n.StatusId = C.StatusGanho;
            n.FechadoEm = DateTime.UtcNow;
        });

    private static object CorpoMeta(string metrica, decimal alvo, long? funil, long? usuario = null, long? equipe = null, string? cor = null)
    {
        var (inicio, fim) = MesAtual();
        return new { Nome = Unico("Meta aceite"), Metrica = metrica, Alvo = alvo, FunilId = funil, UsuarioId = usuario, EquipeId = equipe, Cor = cor, Inicio = inicio.ToString("O"), Fim = fim.ToString("O") };
    }

    private async Task<JsonElement> ProgressoDaMetaAsync(HttpClient http, long metaId)
    {
        var (inicio, fim) = MesAtual();
        var resp = await http.GetAsync($"/api/metas/progresso?inicio={inicio:O}&fim={fim:O}");
        await EsperarAsync(resp, HttpStatusCode.OK);
        return (await LerJsonAsync(resp)).EnumerateArray().Single(m => Prop(m, "id").GetInt64() == metaId);
    }

    [Fact]
    public async Task Negocios_ganhos_contam_por_empresa_por_equipe_e_por_usuario_e_o_ranking_so_vale_fora_do_usuario()
    {
        var (funil, etapa) = await FunilIsoladoAsync();
        await NegocioAsync(funil, etapa, C.Ana, ganho: true);
        await NegocioAsync(funil, etapa, C.Bruno, ganho: true);
        await NegocioAsync(funil, etapa, C.Caio, ganho: true);
        await NegocioAsync(funil, etapa, C.Fabio);   // aberto: não conta

        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var empresa = IdDe(await CriarAsync(admin, "/odata/Metas", CorpoMeta("QuantidadeGanhos", 6, funil)));
        var equipe = IdDe(await CriarAsync(admin, "/odata/Metas", CorpoMeta("QuantidadeGanhos", 4, funil, equipe: C.EquipeNorte)));
        var usuario = IdDe(await CriarAsync(admin, "/odata/Metas", CorpoMeta("QuantidadeGanhos", 2, funil, usuario: C.Caio)));

        var deEmpresa = await ProgressoDaMetaAsync(admin, empresa);
        Assert.Equal("empresa", Prop(deEmpresa, "escopo").GetString());
        Assert.Equal(3m, Prop(deEmpresa, "realizado").GetDecimal());
        Assert.Equal(50m, Prop(deEmpresa, "percentual").GetDecimal());
        Assert.Equal(3, Prop(deEmpresa, "ranking").GetArrayLength());

        var deEquipe = await ProgressoDaMetaAsync(admin, equipe);   // Ana e Bruno estão na equipe Norte; Caio não
        Assert.Equal("equipe", Prop(deEquipe, "escopo").GetString());
        Assert.Equal(2m, Prop(deEquipe, "realizado").GetDecimal());

        var deUsuario = await ProgressoDaMetaAsync(admin, usuario);
        Assert.Equal("usuario", Prop(deUsuario, "escopo").GetString());
        Assert.Equal(1m, Prop(deUsuario, "realizado").GetDecimal());
        Assert.Equal(50m, Prop(deUsuario, "percentual").GetDecimal());
        Assert.Equal(0, Prop(deUsuario, "ranking").GetArrayLength());
    }

    [Fact]
    public async Task Negocios_criados_contam_so_os_do_funil_da_meta()
    {
        var (funil, etapa) = await FunilIsoladoAsync();
        await NegocioAsync(funil, etapa, C.Ana);
        await NegocioAsync(funil, etapa, C.Ana);
        await NegocioAsync(funil, etapa, C.Caio);
        await NovoNegocioAsync(C.Ana);   // outro funil: fora

        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var meta = IdDe(await CriarAsync(admin, "/odata/Metas", CorpoMeta("NegociosCriados", 10, funil)));

        var progresso = await ProgressoDaMetaAsync(admin, meta);
        Assert.Equal(3m, Prop(progresso, "realizado").GetDecimal());
        Assert.Equal(30m, Prop(progresso, "percentual").GetDecimal());
        Assert.Equal(funil, Prop(progresso, "funilId").GetInt64());
    }

    [Fact]
    public async Task Atividades_concluidas_contam_so_as_concluidas_no_periodo_de_negocios_do_funil()
    {
        var (funil, etapa) = await FunilIsoladoAsync();
        var negocio = await NegocioAsync(funil, etapa, C.Fabio);
        var agora = DateTime.UtcNow;
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            db.Atividades.AddRange(
                new Atividade { EmpresaId = C.EmpresaA, Titulo = "Feita 1", NegocioId = negocio, ResponsavelId = C.Fabio, Concluida = true, ConcluidaEm = agora },
                new Atividade { EmpresaId = C.EmpresaA, Titulo = "Feita 2", NegocioId = negocio, ResponsavelId = C.Fabio, Concluida = true, ConcluidaEm = agora },
                new Atividade { EmpresaId = C.EmpresaA, Titulo = "Pendente", NegocioId = negocio, ResponsavelId = C.Fabio },
                new Atividade { EmpresaId = C.EmpresaA, Titulo = "Feita em outro mês", NegocioId = negocio, ResponsavelId = C.Fabio, Concluida = true, ConcluidaEm = agora.AddMonths(-3) });
            await db.SaveChangesAsync();
        });

        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var meta = IdDe(await CriarAsync(admin, "/odata/Metas", CorpoMeta("AtividadesConcluidas", 4, funil)));

        var progresso = await ProgressoDaMetaAsync(admin, meta);
        Assert.Equal(2m, Prop(progresso, "realizado").GetDecimal());
        Assert.Equal(50m, Prop(progresso, "percentual").GetDecimal());
    }

    [Fact]
    public async Task Propostas_aprovadas_ignoram_pendentes_e_modelos()
    {
        var (funil, etapa) = await FunilIsoladoAsync();
        var negocio = await NegocioAsync(funil, etapa, C.Fabio);
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            db.Propostas.AddRange(
                new Proposta { EmpresaId = C.EmpresaA, Titulo = "Aprovada 1", NegocioId = negocio, ResponsavelId = C.Fabio, StatusAprovacao = StatusAprovacaoProposta.Aprovada },
                new Proposta { EmpresaId = C.EmpresaA, Titulo = "Aprovada 2", NegocioId = negocio, ResponsavelId = C.Fabio, StatusAprovacao = StatusAprovacaoProposta.Aprovada },
                new Proposta { EmpresaId = C.EmpresaA, Titulo = "Pendente", NegocioId = negocio, ResponsavelId = C.Fabio, StatusAprovacao = StatusAprovacaoProposta.Pendente },
                new Proposta { EmpresaId = C.EmpresaA, Titulo = "Modelo aprovado", NegocioId = negocio, ResponsavelId = C.Fabio, StatusAprovacao = StatusAprovacaoProposta.Aprovada, IsTemplate = true });
            await db.SaveChangesAsync();
        });

        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var meta = IdDe(await CriarAsync(admin, "/odata/Metas", CorpoMeta("PropostasAprovadas", 4, funil)));

        Assert.Equal(2m, Prop(await ProgressoDaMetaAsync(admin, meta), "realizado").GetDecimal());
    }

    [Fact]
    public async Task Meta_recusa_dados_invalidos_com_a_mensagem_certa()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (inicio, fim) = MesAtual();

        async Task<string> Recusada(object corpo) => await EsperarAsync(await admin.PostAsJsonAsync("/odata/Metas", corpo), HttpStatusCode.UnprocessableEntity);

        Assert.Contains("nome da meta", await Recusada(new { Nome = "  ", Metrica = "QuantidadeGanhos", Alvo = 5, Inicio = inicio, Fim = fim }));
        Assert.Contains("alvo deve ser maior que zero", await Recusada(new { Nome = Unico("Meta"), Metrica = "QuantidadeGanhos", Alvo = 0, Inicio = inicio, Fim = fim }));
        Assert.Contains("fim da meta deve ser posterior ao início", await Recusada(new { Nome = Unico("Meta"), Metrica = "QuantidadeGanhos", Alvo = 5, Inicio = fim, Fim = inicio }));
        Assert.Contains("ao mesmo tempo", await Recusada(new { Nome = Unico("Meta"), Metrica = "QuantidadeGanhos", Alvo = 5, UsuarioId = C.Ana, EquipeId = C.EquipeNorte, Inicio = inicio, Fim = fim }));
        Assert.Contains("Usuário não encontrado", await Recusada(new { Nome = Unico("Meta"), Metrica = "QuantidadeGanhos", Alvo = 5, UsuarioId = 999_999_999L, Inicio = inicio, Fim = fim }));
        Assert.Contains("Funil não encontrado", await Recusada(new { Nome = Unico("Meta"), Metrica = "QuantidadeGanhos", Alvo = 5, FunilId = 999_999_999L, Inicio = inicio, Fim = fim }));
        Assert.Contains("#RRGGBB", await Recusada(new { Nome = Unico("Meta"), Metrica = "QuantidadeGanhos", Alvo = 5, Cor = "vermelho", Inicio = inicio, Fim = fim }));
        Assert.Contains("Escopo inválido", await EsperarAsync(await admin.GetAsync("/api/metas/progresso?escopo=planeta"), HttpStatusCode.UnprocessableEntity));
    }

    [Fact]
    public async Task Cor_valida_e_gravada_em_minusculas_e_meta_de_contagem_descarta_a_moeda()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (inicio, fim) = MesAtual();
        var criada = await CriarAsync(admin, "/odata/Metas", new
        {
            Nome = Unico("Meta colorida"), Metrica = "QuantidadeGanhos", Alvo = 5, Cor = "#AABBCC", MoedaId = C.MoedaBrl,
            Inicio = inicio.ToString("O"), Fim = fim.ToString("O"),
        });
        var id = IdDe(criada);

        var gravada = await Api.NoBancoAsync(C.EmpresaA, db => db.Metas.AsNoTracking().SingleAsync(m => m.Id == id));
        Assert.Equal("#aabbcc", gravada.Cor);
        Assert.Null(gravada.MoedaId);

        var progresso = await ProgressoDaMetaAsync(admin, id);
        Assert.Equal("#aabbcc", Prop(progresso, "cor").GetString());
    }

    [Fact]
    public async Task Editar_muda_o_alvo_e_excluir_tira_a_meta_do_progresso()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (funil, _) = await FunilIsoladoAsync();
        var id = IdDe(await CriarAsync(admin, "/odata/Metas", CorpoMeta("NegociosCriados", 10, funil)));

        await EsperarAsync(await PatchAsync(admin, $"/odata/Metas({id})", new { Alvo = 20 }), HttpStatusCode.OK);
        Assert.Equal(20m, Prop(await ProgressoDaMetaAsync(admin, id), "alvo").GetDecimal());

        await EsperarAsync(await admin.DeleteAsync($"/odata/Metas({id})"), HttpStatusCode.NoContent);
        var (inicio, fim) = MesAtual();
        var resp = await admin.GetAsync($"/api/metas/progresso?inicio={inicio:O}&fim={fim:O}");
        await EsperarAsync(resp, HttpStatusCode.OK);
        Assert.DoesNotContain((await LerJsonAsync(resp)).EnumerateArray(), m => Prop(m, "id").GetInt64() == id);
    }

    /// <summary>
    /// Comportamento atual, registrado no documento de aceite como decisão pendente: o realizado é calculado sobre os
    /// negócios que quem consulta enxerga. Para o vendedor (escopo "Próprios"), a meta da empresa mostra só a parte dele.
    /// Se o cliente decidir mostrar o total da empresa para todos, trocar o valor esperado abaixo.
    /// </summary>
    [Fact]
    public async Task Realizado_da_meta_da_empresa_depende_do_que_quem_consulta_enxerga()
    {
        var (funil, etapa) = await FunilIsoladoAsync();
        await NegocioAsync(funil, etapa, C.Ana, ganho: true);
        await NegocioAsync(funil, etapa, C.Caio, ganho: true);
        await NegocioAsync(funil, etapa, C.Caio, ganho: true);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var meta = IdDe(await CriarAsync(admin, "/odata/Metas", CorpoMeta("QuantidadeGanhos", 6, funil)));

        using var ana = await ComoAsync(Cenario.EmailAna);
        Assert.Equal(3m, Prop(await ProgressoDaMetaAsync(admin, meta), "realizado").GetDecimal());
        Assert.Equal(1m, Prop(await ProgressoDaMetaAsync(ana, meta), "realizado").GetDecimal());
    }

    [Fact]
    public async Task Vendedor_ve_o_progresso_mas_nao_cria_edita_nem_exclui_metas()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (funil, _) = await FunilIsoladoAsync();
        var existente = IdDe(await CriarAsync(admin, "/odata/Metas", CorpoMeta("NegociosCriados", 10, funil)));

        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.GetAsync("/api/metas/progresso"), HttpStatusCode.OK);
        await EsperarAsync(await ana.PostAsJsonAsync("/odata/Metas", CorpoMeta("NegociosCriados", 10, funil)), HttpStatusCode.Forbidden);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Metas({existente})", new { Alvo = 1 }), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.DeleteAsync($"/odata/Metas({existente})"), HttpStatusCode.Forbidden);
    }
}
