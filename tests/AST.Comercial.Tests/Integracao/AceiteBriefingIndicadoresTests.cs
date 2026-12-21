using System.Net;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Aceite do cliente (COM-BRI, COM-NEG): briefing do dia e radar da tela Resumo (api/ast/briefing) e indicadores do
/// negócio (dias na etapa, dias sem movimentação, prazo vencido e próxima atividade) usados no card e no detalhe.
/// </summary>
public class AceiteBriefingIndicadoresTests(ApiFixture api) : TesteApi(api)
{
    private static async Task<JsonElement> BriefingAsync(HttpClient http, string escopo)
    {
        var resp = await http.GetAsync($"/api/ast/briefing?escopo={escopo}");
        await EsperarAsync(resp, HttpStatusCode.OK);
        return await LerJsonAsync(resp);
    }

    private static JsonElement? ItemDoRadar(JsonElement briefing, string tipo, string titulo)
    {
        foreach (var item in Prop(briefing, "radar").EnumerateArray())
            if (Prop(item, "tipo").GetString() == tipo && Prop(item, "titulo").GetString() == titulo) return item;
        return null;
    }

    private static bool RadarTem(JsonElement briefing, string titulo)
        => Prop(briefing, "radar").EnumerateArray().Any(i => Prop(i, "titulo").GetString() == titulo);

    private static decimal Numero(JsonElement briefing, string contagem) => Prop(Prop(briefing, "contagens"), contagem).GetDecimal();

    private Task<long> NovaAtividadeAsync(long responsavel, string titulo, DateTime? vencimento, long? negocio = null, bool concluida = false)
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var a = new Atividade
            {
                EmpresaId = C.EmpresaA, Titulo = titulo, ResponsavelId = responsavel, DataVencimento = vencimento, NegocioId = negocio,
                TipoAtividadeId = C.TipoLigacao, Concluida = concluida, ConcluidaEm = concluida ? DateTime.UtcNow : null,
            };
            db.Atividades.Add(a);
            await db.SaveChangesAsync();
            return a.Id;
        });

    private static DateTime Antigo(int ano, int dia) => new(ano, 1, dia, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task Briefing_conta_negocios_e_atividades_e_monta_o_radar_com_nivel_e_destino()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        var antes = await BriefingAsync(ana, "meus");

        var comAtraso = await NovoNegocioAsync(C.Ana, 4321m, "Negócio do briefing");
        var tituloAtrasada = Unico("Ligar atrasada");
        var tituloHoje = Unico("Reunião de hoje");
        var atrasadaId = await NovaAtividadeAsync(C.Ana, tituloAtrasada, Antigo(2001, 1), comAtraso);
        await NovaAtividadeAsync(C.Ana, tituloHoje, DateTime.UtcNow);
        // Negócio em risco: criado há 40 dias (parado além do dobro do prazo padrão), sem atividade e com previsão vencida.
        var tituloRisco = Unico("Negócio esquecido");
        var emRisco = await NovoNegocioAsync(C.Ana, 9_999_999m, tituloRisco, ajuste: n => n.PrevisaoFechamento = DateTime.UtcNow.AddDays(-30));
        await Api.NoBancoAsync(C.EmpresaA, db => db.Negocios.IgnoreQueryFilters().Where(n => n.Id == emRisco)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.CriadoEm, DateTime.UtcNow.AddDays(-40))));

        var depois = await BriefingAsync(ana, "meus");

        Assert.Equal("meus", Prop(depois, "escopo").GetString());
        Assert.Equal(Numero(antes, "negociosAbertos") + 2, Numero(depois, "negociosAbertos"));
        Assert.Equal(Numero(antes, "valorAberto") + 4321m + 9_999_999m, Numero(depois, "valorAberto"));
        Assert.Equal(Numero(antes, "atividadesAtrasadas") + 1, Numero(depois, "atividadesAtrasadas"));
        Assert.Equal(Numero(antes, "atividadesHoje") + 1, Numero(depois, "atividadesHoje"));
        Assert.Equal(Numero(antes, "negociosEmRisco") + 1, Numero(depois, "negociosEmRisco"));

        var atrasada = ItemDoRadar(depois, "atividade_atrasada", tituloAtrasada);
        Assert.NotNull(atrasada);
        Assert.Equal("risco", Prop(atrasada.Value, "nivel").GetString());
        Assert.Equal(atrasadaId, Prop(atrasada.Value, "atividadeId").GetInt64());
        Assert.Equal($"/negocios/{comAtraso}", Prop(atrasada.Value, "rota").GetString());
        Assert.Contains("Venceu em 01/01", Prop(atrasada.Value, "detalhe").GetString());

        var hoje = ItemDoRadar(depois, "atividade_hoje", tituloHoje);
        Assert.NotNull(hoje);
        Assert.Equal("atencao", Prop(hoje.Value, "nivel").GetString());
        Assert.Equal("/atividades", Prop(hoje.Value, "rota").GetString());
        Assert.StartsWith("Hoje às ", Prop(hoje.Value, "detalhe").GetString());

        var risco = ItemDoRadar(depois, "negocio_risco", tituloRisco);
        Assert.NotNull(risco);
        Assert.Equal("risco", Prop(risco.Value, "nivel").GetString());
        Assert.Equal($"/negocios/{emRisco}", Prop(risco.Value, "rota").GetString());
        Assert.Contains("saúde", Prop(risco.Value, "detalhe").GetString());

        var frases = Prop(depois, "frases").EnumerateArray().Select(f => f.GetString() ?? "").ToList();
        Assert.Contains(frases, f => f.Contains("negócio") && f.Contains("aberto"));
        Assert.Contains(frases, f => f.Contains("atrasada"));
        Assert.Contains(frases, f => f.Contains("hoje"));
    }

    [Fact]
    public async Task Briefing_respeita_o_recorte_e_nao_mostra_o_que_o_usuario_nao_ve()
    {
        var doCaio = Unico("Atrasada do Caio");
        var doFabio = Unico("Atrasada do Fabio");
        await NovaAtividadeAsync(C.Caio, doCaio, Antigo(1999, 1));
        await NovaAtividadeAsync(C.Fabio, doFabio, Antigo(1999, 2));

        // A vendedora só enxerga as próprias atividades, em qualquer recorte.
        using var ana = await ComoAsync(Cenario.EmailAna);
        foreach (var recorte in new[] { "meus", "equipe", "todos" })
        {
            var briefing = await BriefingAsync(ana, recorte);
            Assert.False(RadarTem(briefing, doCaio), $"recorte {recorte}");
            Assert.False(RadarTem(briefing, doFabio), $"recorte {recorte}");
        }

        // O administrador vê tudo no recorte "Todos", e só o que é dele em "Meus".
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var todos = await BriefingAsync(admin, "todos");
        Assert.Equal("todos", Prop(todos, "escopo").GetString());
        Assert.True(RadarTem(todos, doCaio));
        Assert.True(RadarTem(todos, doFabio));
        var meus = await BriefingAsync(admin, "meus");
        Assert.False(RadarTem(meus, doCaio));
        Assert.False(RadarTem(meus, doFabio));
        // Recorte desconhecido cai em "Meus".
        Assert.Equal("meus", Prop(await BriefingAsync(admin, "qualquer"), "escopo").GetString());
    }

    [Fact]
    public async Task Atividade_concluida_pelo_radar_sai_do_radar_e_das_contagens()
    {
        using var fabio = await ComoAsync(Cenario.EmailFabio);
        var titulo = Unico("Atrasada que será concluída");
        var id = await NovaAtividadeAsync(C.Fabio, titulo, Antigo(2000, 5));
        var antes = await BriefingAsync(fabio, "meus");
        Assert.True(RadarTem(antes, titulo));

        // É a mesma chamada do botão "Concluir" do radar.
        await EsperarAsync(await fabio.PostAsync($"/odata/Atividades({id})/Concluir", null), HttpStatusCode.NoContent);

        var depois = await BriefingAsync(fabio, "meus");
        Assert.False(RadarTem(depois, titulo));
        Assert.Equal(Numero(antes, "atividadesAtrasadas") - 1, Numero(depois, "atividadesAtrasadas"));
    }

    [Fact]
    public async Task Briefing_exige_login()
    {
        using var anonimo = Api.ClienteAnonimo();
        await EsperarAsync(await anonimo.GetAsync("/api/ast/briefing"), HttpStatusCode.Unauthorized);
    }

    // ---- Indicadores do negócio (cabeçalho do detalhe e card do kanban) ----

    private static async Task<List<JsonElement>> IndicadoresAsync(HttpClient http, params long[] ids)
    {
        var resp = await http.GetAsync($"/api/negocios/indicadores?ids={string.Join(",", ids)}");
        await EsperarAsync(resp, HttpStatusCode.OK);
        return [.. (await LerJsonAsync(resp)).EnumerateArray()];
    }

    /// <summary>Funil novo com uma etapa de prazo curto (2 dias), só para o teste.</summary>
    private Task<(long Funil, long Etapa)> FunilComPrazoAsync()
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var funil = new Funil { EmpresaId = C.EmpresaA, Nome = Unico("Funil indicadores"), Ordem = 82 };
            db.Funis.Add(funil);
            await db.SaveChangesAsync();
            var etapa = new EtapaFunil { EmpresaId = C.EmpresaA, FunilId = funil.Id, Nome = "Com prazo", Ordem = 1, DiasParaExpirar = 2 };
            db.EtapasFunil.Add(etapa);
            await db.SaveChangesAsync();
            return (funil.Id, etapa.Id);
        });

    [Fact]
    public async Task Indicadores_mostram_dias_na_etapa_prazo_vencido_proxima_atividade_e_atrasadas()
    {
        var (funil, etapa) = await FunilComPrazoAsync();
        var negocio = await NovoNegocioAsync(C.Ana, funilId: funil, ajuste: n => n.EtapaId = etapa);
        await Api.NoBancoAsync(C.EmpresaA, db => db.Negocios.IgnoreQueryFilters().Where(n => n.Id == negocio)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.EtapaDesde, DateTime.UtcNow.AddDays(-5).AddHours(-1))));
        var proxima = Unico("Reunião de proposta");
        await NovaAtividadeAsync(C.Ana, proxima, DateTime.UtcNow.AddDays(2), negocio);
        await NovaAtividadeAsync(C.Ana, Unico("Esquecida"), DateTime.UtcNow.AddDays(-1), negocio);

        using var ana = await ComoAsync(Cenario.EmailAna);
        var i = Assert.Single(await IndicadoresAsync(ana, negocio));

        Assert.Equal("Aberto", Prop(i, "situacao").GetString());
        Assert.Equal(5, Prop(i, "diasNaEtapa").GetInt32());
        Assert.Equal(2, Prop(i, "prazoEtapaDias").GetInt32());
        Assert.True(Prop(i, "prazoEtapaVencido").GetBoolean());
        Assert.Equal(0, Prop(i, "diasParado").GetInt32());
        Assert.Equal(1, Prop(i, "atividadesAtrasadas").GetInt32());
        var proximaAtividade = Prop(i, "proximaAtividade");
        Assert.Equal(proxima, Prop(proximaAtividade, "titulo").GetString());
        Assert.Equal("Ligação", Prop(proximaAtividade, "tipo").GetString());
    }

    [Fact]
    public async Task Indicadores_de_negocio_dentro_do_prazo_sem_atividade_ficam_sem_vencido_e_sem_proxima()
    {
        var (funil, etapa) = await FunilComPrazoAsync();
        var negocio = await NovoNegocioAsync(C.Ana, funilId: funil, ajuste: n => n.EtapaId = etapa);

        using var ana = await ComoAsync(Cenario.EmailAna);
        var i = Assert.Single(await IndicadoresAsync(ana, negocio));

        Assert.Equal(0, Prop(i, "diasNaEtapa").GetInt32());
        Assert.False(Prop(i, "prazoEtapaVencido").GetBoolean());
        Assert.Equal(JsonValueKind.Null, Prop(i, "proximaAtividade").ValueKind);
        Assert.Contains(Prop(i, "motivos").EnumerateArray(), m => (m.GetString() ?? "").Contains("Sem próxima atividade"));
    }

    [Fact]
    public async Task Indicador_de_negocio_ganho_nao_tem_prazo_vencido()
    {
        var (funil, etapa) = await FunilComPrazoAsync();
        var negocio = await NovoNegocioAsync(C.Ana, funilId: funil, ajuste: n =>
        {
            n.EtapaId = etapa;
            n.StatusId = C.StatusGanho;
            n.FechadoEm = DateTime.UtcNow;
        });
        await Api.NoBancoAsync(C.EmpresaA, db => db.Negocios.IgnoreQueryFilters().Where(n => n.Id == negocio)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.EtapaDesde, DateTime.UtcNow.AddDays(-30))));

        using var ana = await ComoAsync(Cenario.EmailAna);
        var i = Assert.Single(await IndicadoresAsync(ana, negocio));

        Assert.Equal("Ganho", Prop(i, "situacao").GetString());
        Assert.False(Prop(i, "prazoEtapaVencido").GetBoolean());
        Assert.Equal(100, Prop(i, "saude").GetInt32());
    }

    [Fact]
    public async Task Indicadores_ignoram_negocio_que_o_usuario_nao_ve_e_limitam_a_consulta()
    {
        var meu = await NovoNegocioAsync(C.Ana);
        var doCaio = await NovoNegocioAsync(C.Caio);

        using var ana = await ComoAsync(Cenario.EmailAna);
        var visiveis = await IndicadoresAsync(ana, meu, doCaio);
        Assert.Equal([meu], visiveis.Select(i => Prop(i, "id").GetInt64()).ToArray());

        var demais = string.Join(",", Enumerable.Range(1, 501));
        var corpo = await EsperarAsync(await ana.GetAsync($"/api/negocios/indicadores?ids={demais}"), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("no máximo 500", corpo);
    }
}
