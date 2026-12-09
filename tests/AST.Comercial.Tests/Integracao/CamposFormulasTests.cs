using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Campos calculados (recalculados ao salvar), regras condicionais de campos personalizados
/// (ocultar/obrigatório/bloquear) e regras em campos nativos aplicadas no servidor.
/// </summary>
public class CamposFormulasTests(ApiFixture api) : TesteApi(api)
{
    private static string Valores(long id) => $"/api/valores-campo/negocio/{id}";

    private static async Task<Dictionary<long, JsonElement>> LerValoresAsync(HttpClient http, long id)
    {
        var resp = await http.GetAsync(Valores(id));
        await EsperarAsync(resp, HttpStatusCode.OK);
        var json = await LerJsonAsync(resp);
        return json.EnumerateObject().ToDictionary(p => long.Parse(p.Name), p => p.Value);
    }

    private static decimal? Decimal(Dictionary<long, JsonElement> valores, long campoId)
        => valores.TryGetValue(campoId, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() : null;

    private static Task<HttpResponseMessage> GravarAsync(HttpClient http, long id, Dictionary<long, object?> valores)
        => http.PutAsJsonAsync(Valores(id), new { valores = valores.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value) });

    private async Task<Dictionary<string, JsonElement>> EstadoAsync(HttpClient http, long id, object? emEdicao = null)
    {
        var resp = emEdicao is null
            ? await http.GetAsync($"/api/formulas/estado/Negocio/{id}")
            : await http.PostAsJsonAsync($"/api/formulas/estado/Negocio/{id}", emEdicao);
        await EsperarAsync(resp, HttpStatusCode.OK);
        return (await LerJsonAsync(resp)).EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
    }

    // ---- Fórmulas ----

    [Fact]
    public async Task Campo_calculado_e_gravado_ao_criar_e_recalculado_ao_editar()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        var criado = await ana.PostAsync("/odata/Negocios", Json(new
        {
            Titulo = "Com comissão", ClienteId = C.ClienteA, FunilId = C.FunilPadrao, EtapaId = C.EtapaPadrao, Valor = 1000,
        }));
        await EsperarAsync(criado, HttpStatusCode.Created);
        var id = (await LerJsonAsync(criado)).GetProperty("Id").GetInt64();

        Assert.Equal(100m, Decimal(await LerValoresAsync(ana, id), C.CampoComissao));

        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { Valor = 2500 }), HttpStatusCode.OK);

        Assert.Equal(250m, Decimal(await LerValoresAsync(ana, id), C.CampoComissao));
    }

    [Fact]
    public async Task Formula_usa_campo_personalizado_e_recalcula_quando_ele_muda()
    {
        var id = await NovoNegocioAsync(C.Ana, valor: 1000m);
        using var ana = await ComoAsync(Cenario.EmailAna);
        Assert.Equal(1000m, Decimal(await LerValoresAsync(ana, id), C.CampoValorLiquido));

        await EsperarAsync(await GravarAsync(ana, id, new() { [C.CampoDesconto] = 300 }), HttpStatusCode.NoContent);

        var valores = await LerValoresAsync(ana, id);
        Assert.Equal(300m, Decimal(valores, C.CampoDesconto));
        Assert.Equal(700m, Decimal(valores, C.CampoValorLiquido));
    }

    [Fact]
    public async Task Valor_enviado_para_campo_calculado_e_ignorado()
    {
        var id = await NovoNegocioAsync(C.Ana, valor: 1000m);
        using var ana = await ComoAsync(Cenario.EmailAna);

        await EsperarAsync(await GravarAsync(ana, id, new() { [C.CampoComissao] = 999999 }), HttpStatusCode.NoContent);

        Assert.Equal(100m, Decimal(await LerValoresAsync(ana, id), C.CampoComissao));
    }

    [Fact]
    public async Task Vendedor_nao_le_campos_de_negocio_que_nao_ve()
    {
        var doCaio = await NovoNegocioAsync(C.Caio);
        using var ana = await ComoAsync(Cenario.EmailAna);

        await EsperarAsync(await ana.GetAsync(Valores(doCaio)), HttpStatusCode.NotFound);
        await EsperarAsync(await GravarAsync(ana, doCaio, new() { [C.CampoDesconto] = 10 }), HttpStatusCode.NotFound);
        await EsperarAsync(await ana.GetAsync($"/api/formulas/estado/Negocio/{doCaio}"), HttpStatusCode.NotFound);
    }

    // ---- Regras condicionais (campos personalizados) ----

    [Fact]
    public async Task Obrigatorio_por_condicao_aparece_no_estado_e_e_exigido_ao_gravar()
    {
        var grande = await NovoNegocioAsync(C.Ana, valor: 10000m);
        var pequeno = await NovoNegocioAsync(C.Ana, valor: 1000m);
        using var ana = await ComoAsync(Cenario.EmailAna);

        Assert.True((await EstadoAsync(ana, grande))[C.ChaveJustificativa].GetProperty("obrigatorio").GetBoolean());
        Assert.False((await EstadoAsync(ana, pequeno))[C.ChaveJustificativa].GetProperty("obrigatorio").GetBoolean());

        var corpo = await EsperarAsync(await GravarAsync(ana, grande, new() { [C.CampoJustificativa] = "" }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Preencha o campo", corpo);
        await EsperarAsync(await GravarAsync(ana, pequeno, new() { [C.CampoJustificativa] = "" }), HttpStatusCode.NoContent);
        await EsperarAsync(await GravarAsync(ana, grande, new() { [C.CampoJustificativa] = "Cliente estratégico" }), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Estado_em_edicao_considera_valores_ainda_nao_salvos()
    {
        var id = await NovoNegocioAsync(C.Ana, valor: 1000m);
        using var ana = await ComoAsync(Cenario.EmailAna);

        var estado = await EstadoAsync(ana, id, new { nativos = new { Valor = 9000 } });

        Assert.True(estado[C.ChaveJustificativa].GetProperty("obrigatorio").GetBoolean());
        Assert.Equal(1000m, (await LerNegocioAsync(id)).Valor); // não grava nada
    }

    [Fact]
    public async Task Ocultar_quando_reage_ao_campo_personalizado()
    {
        var id = await NovoNegocioAsync(C.Ana);
        using var ana = await ComoAsync(Cenario.EmailAna);
        Assert.True((await EstadoAsync(ana, id))[C.ChaveMotivoDesconto].GetProperty("oculto").GetBoolean());

        await EsperarAsync(await GravarAsync(ana, id, new() { [C.CampoDesconto] = 50 }), HttpStatusCode.NoContent);

        Assert.False((await EstadoAsync(ana, id))[C.ChaveMotivoDesconto].GetProperty("oculto").GetBoolean());
    }

    [Fact]
    public async Task Campo_bloqueado_por_condicao_recusa_alteracao()
    {
        var travado = await NovoNegocioAsync(C.Ana, titulo: Cenario.TituloErpTravado);
        var livre = await NovoNegocioAsync(C.Ana);
        using var ana = await ComoAsync(Cenario.EmailAna);

        Assert.True((await EstadoAsync(ana, travado))[C.ChaveCodigoErp].GetProperty("bloqueado").GetBoolean());
        var corpo = await EsperarAsync(await GravarAsync(ana, travado, new() { [C.CampoCodigoErp] = "ERP-1" }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("bloqueado", corpo);
        await EsperarAsync(await GravarAsync(ana, livre, new() { [C.CampoCodigoErp] = "ERP-2" }), HttpStatusCode.NoContent);
    }

    // ---- Regras em campos nativos ----

    [Fact]
    public async Task Campo_nativo_bloqueado_por_regra_recusa_patch()
    {
        var travado = await NovoNegocioAsync(C.Ana, valor: 1000m, titulo: Cenario.TituloValorTravado);
        using var ana = await ComoAsync(Cenario.EmailAna);

        var corpo = await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({travado})", new { Valor = 5 }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("bloqueado", corpo);
        Assert.Equal(1000m, (await LerNegocioAsync(travado)).Valor);

        // Outros campos do mesmo registro continuam editáveis.
        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({travado})", new { PrevisaoFechamento = "2027-03-01T00:00:00Z" }), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Campo_nativo_obrigatorio_por_regra_exige_valor_ao_salvar()
    {
        var id = await NovoNegocioAsync(C.Ana, titulo: Cenario.TituloExigePrevisao);
        using var ana = await ComoAsync(Cenario.EmailAna);

        var corpo = await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { Valor = 1500 }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Preencha o campo", corpo);

        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { Valor = 1500, PrevisaoFechamento = "2027-03-01T00:00:00Z" }), HttpStatusCode.OK);
        Assert.Equal(1500m, (await LerNegocioAsync(id)).Valor);
    }
}
