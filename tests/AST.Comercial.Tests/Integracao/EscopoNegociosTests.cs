using System.Net;
using System.Net.Http.Json;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Escopos do perfil sobre negócios: quem vê (Próprios/Equipe/Todos), quem edita e quem exclui,
/// e a extensão desses escopos para colaboradores.
/// </summary>
public class EscopoNegociosTests(ApiFixture api) : TesteApi(api)
{
    // ---- Ver ----

    [Fact]
    public async Task Vendedor_com_escopo_proprios_ve_so_os_seus()
    {
        var daAna = await NovoNegocioAsync(C.Ana);
        var doBruno = await NovoNegocioAsync(C.Bruno);
        var doCaio = await NovoNegocioAsync(C.Caio);
        using var ana = await ComoAsync(Cenario.EmailAna);

        var visiveis = await IdsVisiveisAsync(ana, daAna, doBruno, doCaio);

        Assert.Equal([daAna], visiveis);
        await EsperarAsync(await ana.GetAsync($"/odata/Negocios({doCaio})"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Escopo_equipe_ve_os_da_equipe_e_nao_os_de_fora()
    {
        var daAna = await NovoNegocioAsync(C.Ana);
        var doBruno = await NovoNegocioAsync(C.Bruno);
        var doCaio = await NovoNegocioAsync(C.Caio);
        using var bruno = await ComoAsync(Cenario.EmailBruno);

        var visiveis = await IdsVisiveisAsync(bruno, daAna, doBruno, doCaio);

        Assert.Equal([daAna, doBruno], visiveis);
    }

    [Fact]
    public async Task Escopo_todos_ve_todos()
    {
        var daAna = await NovoNegocioAsync(C.Ana);
        var doCaio = await NovoNegocioAsync(C.Caio);
        using var dora = await ComoAsync(Cenario.EmailDora);

        Assert.Equal([daAna, doCaio], await IdsVisiveisAsync(dora, daAna, doCaio));
    }

    [Fact]
    public async Task Colaborador_passa_a_ver_e_editar_o_negocio()
    {
        var doCaio = await NovoNegocioAsync(C.Caio);
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        Assert.Empty(await IdsVisiveisAsync(ana, doCaio));

        await EsperarAsync(await admin.PutAsJsonAsync($"/api/negocios/{doCaio}/colaboradores", new { usuarioIds = new[] { C.Ana } }), HttpStatusCode.OK);

        Assert.Equal([doCaio], await IdsVisiveisAsync(ana, doCaio));
        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({doCaio})", new { Titulo = "Editado pela colaboradora" }), HttpStatusCode.OK);
        Assert.Equal("Editado pela colaboradora", (await LerNegocioAsync(doCaio)).Titulo);

        // Removida da colaboração, volta a não ver.
        await EsperarAsync(await admin.PutAsJsonAsync($"/api/negocios/{doCaio}/colaboradores", new { usuarioIds = Array.Empty<long>() }), HttpStatusCode.OK);
        Assert.Empty(await IdsVisiveisAsync(ana, doCaio));
    }

    // ---- Editar ----

    [Fact]
    public async Task Ve_todos_mas_so_edita_os_seus()
    {
        var daDora = await NovoNegocioAsync(C.Dora);
        var doCaio = await NovoNegocioAsync(C.Caio, titulo: "Original");
        using var dora = await ComoAsync(Cenario.EmailDora);

        await EsperarAsync(await PatchAsync(dora, $"/odata/Negocios({daDora})", new { Valor = 2500 }), HttpStatusCode.OK);
        var corpo = await EsperarAsync(await PatchAsync(dora, $"/odata/Negocios({doCaio})", new { Titulo = "Alterado" }), HttpStatusCode.Forbidden);

        Assert.Contains("só pode editar", corpo);
        Assert.Equal("Original", (await LerNegocioAsync(doCaio)).Titulo);
        Assert.Equal(2500m, (await LerNegocioAsync(daDora)).Valor);
    }

    [Fact]
    public async Task Escopo_equipe_edita_o_do_colega()
    {
        var daAna = await NovoNegocioAsync(C.Ana);
        using var bruno = await ComoAsync(Cenario.EmailBruno);

        await EsperarAsync(await PatchAsync(bruno, $"/odata/Negocios({daAna})", new { Titulo = "Ajustado pelo Bruno" }), HttpStatusCode.OK);
        Assert.Equal("Ajustado pelo Bruno", (await LerNegocioAsync(daAna)).Titulo);
    }

    [Fact]
    public async Task Nao_da_para_transferir_o_negocio_de_outro_para_si()
    {
        var doCaio = await NovoNegocioAsync(C.Caio);
        using var dora = await ComoAsync(Cenario.EmailDora);

        await EsperarAsync(await PatchAsync(dora, $"/odata/Negocios({doCaio})", new { ResponsavelId = C.Dora }), HttpStatusCode.Forbidden);
        Assert.Equal(C.Caio, (await LerNegocioAsync(doCaio)).ResponsavelId);
    }

    // ---- Excluir ----

    [Fact]
    public async Task Sem_permissao_de_excluir_da_403_mesmo_no_proprio()
    {
        var daAna = await NovoNegocioAsync(C.Ana);
        using var ana = await ComoAsync(Cenario.EmailAna);

        var corpo = await EsperarAsync(await ana.DeleteAsync($"/odata/Negocios({daAna})"), HttpStatusCode.Forbidden);

        Assert.Contains("Sem permissão para excluir", corpo);
        Assert.True((await LerNegocioAsync(daAna)).Ativo);
    }

    [Fact]
    public async Task Escopo_de_exclusao_proprios_exclui_o_seu_e_nao_o_do_colega()
    {
        var doBruno = await NovoNegocioAsync(C.Bruno);
        var daAna = await NovoNegocioAsync(C.Ana);
        using var bruno = await ComoAsync(Cenario.EmailBruno);

        await EsperarAsync(await bruno.DeleteAsync($"/odata/Negocios({daAna})"), HttpStatusCode.Forbidden);
        await EsperarAsync(await bruno.DeleteAsync($"/odata/Negocios({doBruno})"), HttpStatusCode.NoContent);

        Assert.True((await LerNegocioAsync(daAna)).Ativo);
        Assert.False((await LerNegocioAsync(doBruno)).Ativo);
    }

    [Fact]
    public async Task Admin_exclui_qualquer_um()
    {
        var doCaio = await NovoNegocioAsync(C.Caio);
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        await EsperarAsync(await admin.DeleteAsync($"/odata/Negocios({doCaio})"), HttpStatusCode.NoContent);
        Assert.False((await LerNegocioAsync(doCaio)).Ativo);
    }

    // ---- Matriz de permissões ----

    [Fact]
    public async Task Vendedor_nao_acessa_configuracoes_de_administrador()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);

        await EsperarAsync(await ana.GetAsync("/odata/PermissoesPerfil"), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.PostAsync("/odata/Etiquetas", Json(new { Nome = "Criada pela vendedora" })), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.PostAsync("/api/formulas/testar", Json(new { Formula = "1" })), HttpStatusCode.Forbidden);
    }
}
