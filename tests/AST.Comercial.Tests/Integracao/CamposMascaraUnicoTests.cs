using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Máscara de preenchimento, "Valor único" (campo chave) e interruptor dos campos personalizados.</summary>
public class CamposMascaraUnicoTests(ApiFixture api) : TesteApi(api)
{
    private static async Task<long> CriarCampoAsync(HttpClient admin, object corpo)
        => IdDe(await CriarAsync(admin, "/odata/Campos", corpo));

    private static Task<HttpResponseMessage> GravarAsync(HttpClient http, long negocio, long campo, object? valor)
        => http.PutAsJsonAsync($"/api/valores-campo/Negocio/{negocio}", new { valores = new Dictionary<string, object?> { [campo.ToString()] = valor } });

    /// <summary>Corpo da resposta com os \uXXXX do JSON já convertidos em acentos.</summary>
    private static string Texto(string corpo) => Regex.Unescape(corpo);

    [Fact]
    public async Task Mascara_aceita_o_valor_no_formato_e_recusa_o_resto()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = await CriarCampoAsync(admin, new { Nome = Unico("Placa"), Tipo = "Texto", EntidadeAlvo = "Negocio", Visivel = true, Mascara = "AAA-9999" });
        var negocio = await NovoNegocioAsync(C.AdminA);

        await EsperarAsync(await GravarAsync(admin, negocio, campo, "ABC-1234"), HttpStatusCode.NoContent);
        foreach (var ruim in new[] { "ABC-12", "AB1-1234", "ABC 1234", "ABC-12345", "ABC-12X4" })
        {
            var corpo = Texto(await EsperarAsync(await GravarAsync(admin, negocio, campo, ruim), HttpStatusCode.UnprocessableEntity));
            Assert.Contains("formato AAA-9999", corpo);
        }
    }

    [Fact]
    public async Task Mascara_so_vale_no_campo_texto()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await CriarCampoAsync(admin, new { Nome = Unico("Qtd"), Tipo = "Numero", EntidadeAlvo = "Negocio", Visivel = true, Mascara = "99" });
        var negocio = await NovoNegocioAsync(C.AdminA);
        await EsperarAsync(await GravarAsync(admin, negocio, id, 12345), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Valor_unico_recusa_repetido_comparando_sem_espacos_nem_maiusculas()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = await CriarCampoAsync(admin, new { Nome = Unico("Código ERP"), Tipo = "Texto", EntidadeAlvo = "Negocio", Visivel = true, ValorUnico = true });
        var primeiro = await NovoNegocioAsync(C.AdminA);
        var segundo = await NovoNegocioAsync(C.AdminA);

        await EsperarAsync(await GravarAsync(admin, primeiro, campo, "  Abc-1 "), HttpStatusCode.NoContent);
        var corpo = Texto(await EsperarAsync(await GravarAsync(admin, segundo, campo, "aBC-1"), HttpStatusCode.UnprocessableEntity));
        Assert.Contains("Já existe negócio com Código ERP", corpo);
        Assert.Contains($"#{primeiro}", corpo);

        // O próprio registro pode regravar o valor; outro valor passa; liberado o primeiro, o segundo pode usar.
        await EsperarAsync(await GravarAsync(admin, primeiro, campo, "ABC-1"), HttpStatusCode.NoContent);
        await EsperarAsync(await GravarAsync(admin, segundo, campo, "ABC-2"), HttpStatusCode.NoContent);
        await EsperarAsync(await GravarAsync(admin, primeiro, campo, null), HttpStatusCode.NoContent);
        await EsperarAsync(await GravarAsync(admin, segundo, campo, "abc-1"), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Valor_unico_em_telefone_compara_so_os_digitos()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = await CriarCampoAsync(admin, new { Nome = Unico("Celular"), Tipo = "Telefone", EntidadeAlvo = "Negocio", Visivel = true, ValorUnico = true });
        var primeiro = await NovoNegocioAsync(C.AdminA);
        var segundo = await NovoNegocioAsync(C.AdminA);

        await EsperarAsync(await GravarAsync(admin, primeiro, campo, "(11) 99999-0000"), HttpStatusCode.NoContent);
        await EsperarAsync(await GravarAsync(admin, segundo, campo, "11999990000"), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await GravarAsync(admin, segundo, campo, "+55 11 99999-0001"), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Ligar_valor_unico_com_repetidos_e_recusado_e_informa_quantos()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = await CriarCampoAsync(admin, new { Nome = Unico("Contrato"), Tipo = "Texto", EntidadeAlvo = "Negocio", Visivel = true });
        var a = await NovoNegocioAsync(C.AdminA);
        var b = await NovoNegocioAsync(C.AdminA);
        var c = await NovoNegocioAsync(C.AdminA);
        await EsperarAsync(await GravarAsync(admin, a, campo, "X-1"), HttpStatusCode.NoContent);
        await EsperarAsync(await GravarAsync(admin, b, campo, "x-1 "), HttpStatusCode.NoContent);
        await EsperarAsync(await GravarAsync(admin, c, campo, "Y-9"), HttpStatusCode.NoContent);

        var corpo = Texto(await EsperarAsync(await PatchAsync(admin, $"/odata/Campos({campo})", new { ValorUnico = true }), HttpStatusCode.UnprocessableEntity));
        Assert.Contains("1 valor se repete em 2 registros", corpo);

        await EsperarAsync(await GravarAsync(admin, b, campo, "X-2"), HttpStatusCode.NoContent);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Campos({campo})", new { ValorUnico = true }), HttpStatusCode.OK);
        await EsperarAsync(await GravarAsync(admin, c, campo, "x-1"), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Valor_unico_nao_vale_em_tipo_sem_comparacao_e_interruptor_so_no_booleano()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await EsperarAsync(await admin.PostAsync("/odata/Campos", Json(new { Nome = Unico("Aceite"), Tipo = "Booleano", EntidadeAlvo = "Negocio", ValorUnico = true })),
            HttpStatusCode.UnprocessableEntity);

        var sim = await CriarAsync(admin, "/odata/Campos", new { Nome = Unico("Ativo"), Tipo = "Booleano", EntidadeAlvo = "Negocio", ExibirComoInterruptor = true });
        Assert.True(Prop(sim, "ExibirComoInterruptor").GetBoolean());
        var nao = await CriarAsync(admin, "/odata/Campos", new { Nome = Unico("Texto"), Tipo = "Texto", EntidadeAlvo = "Negocio", ExibirComoInterruptor = true });
        Assert.False(Prop(nao, "ExibirComoInterruptor").GetBoolean());
    }
}
