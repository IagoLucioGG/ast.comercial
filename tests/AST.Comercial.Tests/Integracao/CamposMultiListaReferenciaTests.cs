using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Campos personalizados MultiLista e Referência: cadastro pelo admin, gravação, leitura e fórmulas.</summary>
public class CamposMultiListaReferenciaTests(ApiFixture api) : TesteApi(api)
{
    private sealed record CampoCriado(long Id, string Chave);

    private static async Task<CampoCriado> CriarCampoAsync(HttpClient admin, object corpo, HttpStatusCode esperado = HttpStatusCode.Created)
    {
        var json = await CriarAsync(admin, "/odata/Campos", corpo, esperado);
        return new CampoCriado(IdDe(json), Prop(json, "Chave").GetString()!);
    }

    private static async Task<long> CriarOpcaoAsync(HttpClient admin, long campoId, string rotulo, int ordem)
    {
        var resp = await admin.PostAsync("/odata/Campos@Opcoes", Json(new { CampoId = campoId, Rotulo = rotulo, Valor = rotulo, Ordem = ordem }));
        var corpo = await resp.Content.ReadAsStringAsync();
        Assert.True(resp.IsSuccessStatusCode, corpo);
        return Prop(JsonDocument.Parse(corpo).RootElement, "Id").GetInt64();
    }

    private static Task<HttpResponseMessage> GravarAsync(HttpClient http, long negocio, long campo, object? valor)
        => http.PutAsJsonAsync($"/api/valores-campo/Negocio/{negocio}", new { valores = new Dictionary<string, object?> { [campo.ToString()] = valor } });

    private static async Task<JsonElement?> LerAsync(HttpClient http, long negocio, long campo)
    {
        var json = await LerJsonAsync(await http.GetAsync($"/api/valores-campo/Negocio/{negocio}"));
        return json.TryGetProperty(campo.ToString(), out var v) && v.ValueKind != JsonValueKind.Null ? v : null;
    }

    [Fact]
    public async Task MultiLista_grava_varias_opcoes_valida_e_limpa()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var campo = await CriarCampoAsync(admin, new { Nome = Unico("Segmentos"), Tipo = "MultiLista", EntidadeAlvo = "Negocio", Visivel = true });
        var industria = await CriarOpcaoAsync(admin, campo.Id, "Indústria", 1);
        var varejo = await CriarOpcaoAsync(admin, campo.Id, "Varejo", 2);
        var negocio = await NovoNegocioAsync(C.Ana);

        await EsperarAsync(await GravarAsync(ana, negocio, campo.Id, new[] { varejo, industria }), HttpStatusCode.NoContent);
        var lido = await LerAsync(ana, negocio, campo.Id);
        Assert.Equal(new[] { industria, varejo }, lido!.Value.EnumerateArray().Select(x => x.GetInt64()));

        await EsperarAsync(await GravarAsync(ana, negocio, campo.Id, new[] { industria, 999999999L }), HttpStatusCode.UnprocessableEntity);

        await EsperarAsync(await GravarAsync(ana, negocio, campo.Id, Array.Empty<long>()), HttpStatusCode.NoContent);
        Assert.Null(await LerAsync(ana, negocio, campo.Id));
    }

    [Fact]
    public async Task Renomear_opcao_atualiza_os_nomes_guardados_e_a_formula_ve_a_lista()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = await CriarCampoAsync(admin, new { Nome = Unico("Canais"), Tipo = "MultiLista", EntidadeAlvo = "Negocio", Visivel = true });
        var site = await CriarOpcaoAsync(admin, campo.Id, "Site", 1);
        var feira = await CriarOpcaoAsync(admin, campo.Id, "Feira", 2);
        var apelido = campo.Chave["Negocio_".Length..];
        var resumo = await CriarCampoAsync(admin, new
        {
            Nome = Unico("Resumo canais"), Tipo = "Texto", EntidadeAlvo = "Negocio", Visivel = true,
            Formula = $"($campos.{apelido} || []).join(' + ')",
        });
        var negocio = await NovoNegocioAsync(C.AdminA);

        await EsperarAsync(await GravarAsync(admin, negocio, campo.Id, new[] { site, feira }), HttpStatusCode.NoContent);
        Assert.Equal("Site + Feira", (await LerAsync(admin, negocio, resumo.Id))!.Value.GetString());

        await EsperarAsync(await PatchAsync(admin, $"/odata/Campos@Opcoes({feira})", new { Rotulo = "Feira de negócios" }), HttpStatusCode.OK);
        var guardado = await Api.NoBancoAsync(C.EmpresaA, db => db.ValoresCampo.AsNoTracking()
            .Where(v => v.CampoId == campo.Id && v.RegistroId == negocio).Select(v => v.ValorTextoGrande).SingleAsync());
        Assert.Equal("[\"Site\",\"Feira de neg\\u00F3cios\"]", guardado);
    }

    [Fact]
    public async Task Referencia_exige_o_cadastro_e_aponta_para_registro_da_empresa()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await admin.PostAsync("/odata/Campos", Json(new { Nome = Unico("Sem cadastro"), Tipo = "Referencia", EntidadeAlvo = "Negocio" })),
            HttpStatusCode.UnprocessableEntity);
        var campo = await CriarCampoAsync(admin, new { Nome = Unico("Indicado por"), Tipo = "Referencia", EntidadeReferencia = "Cliente", EntidadeAlvo = "Negocio", Visivel = true });
        var negocio = await NovoNegocioAsync(C.Ana);

        await EsperarAsync(await GravarAsync(ana, negocio, campo.Id, C.ClienteA), HttpStatusCode.NoContent);
        var lido = (await LerAsync(ana, negocio, campo.Id))!.Value;
        Assert.Equal(C.ClienteA, Prop(lido, "id").GetInt64());
        var nomeCliente = await Api.NoBancoAsync(C.EmpresaA, db => db.Clientes.IgnoreQueryFilters().Where(c => c.Id == C.ClienteA).Select(c => c.Nome).SingleAsync());
        Assert.Equal(nomeCliente, Prop(lido, "nome").GetString());

        // Cliente da empresa B e id inexistente são recusados.
        await EsperarAsync(await GravarAsync(ana, negocio, campo.Id, C.ClienteB), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await GravarAsync(ana, negocio, campo.Id, 999999999L), HttpStatusCode.UnprocessableEntity);

        // Com valor preenchido, o campo não troca de cadastro.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Campos({campo.Id})", new { EntidadeReferencia = "Produto" }), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Referencia_a_usuario_mostra_o_nome_e_recusa_usuario_de_outra_empresa()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = await CriarCampoAsync(admin, new { Nome = Unico("Pré-vendas"), Tipo = "Referencia", EntidadeReferencia = "Usuario", EntidadeAlvo = "Negocio", Visivel = true });
        var negocio = await NovoNegocioAsync(C.AdminA);

        await EsperarAsync(await GravarAsync(admin, negocio, campo.Id, C.Caio), HttpStatusCode.NoContent);
        Assert.Equal(C.Caio, Prop((await LerAsync(admin, negocio, campo.Id))!.Value, "id").GetInt64());

        var adminB = await Api.NoBancoAsync(C.EmpresaB, db => db.Usuarios.IgnoreQueryFilters().Where(u => u.Email == Cenario.EmailAdminB).Select(u => u.Id).SingleAsync());
        await EsperarAsync(await GravarAsync(admin, negocio, campo.Id, adminB), HttpStatusCode.UnprocessableEntity);
    }
}
