using System.Net;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Abas (visualizações salvas): compartilhamento por usuário e equipe e trava "só o dono edita".</summary>
public class VisualizacoesTests(ApiFixture api) : TesteApi(api)
{
    private static async Task<long> NovaAbaAsync(HttpClient http, object extra)
    {
        var corpo = new Dictionary<string, object?> { ["Nome"] = Unico("Aba"), ["EntidadeAlvo"] = "Negocio" };
        foreach (var p in extra.GetType().GetProperties()) corpo[p.Name] = p.GetValue(extra);
        return IdDe(await CriarAsync(http, "/odata/Visualizacoes", corpo));
    }

    private static async Task<HashSet<long>> AbasVisiveisAsync(HttpClient http)
        => (await ListaAsync(http, "/odata/Visualizacoes?$filter=EntidadeAlvo eq 'Negocio'&$select=Id"))
            .Select(IdDe).ToHashSet();

    [Fact]
    public async Task Aba_compartilhada_com_equipe_ou_usuario_so_aparece_para_eles()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var bruno = await ComoAsync(Cenario.EmailBruno);
        using var caio = await ComoAsync(Cenario.EmailCaio);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var daEquipe = await NovaAbaAsync(ana, new { EquipesVisiveis = C.EquipeNorte.ToString() });
        var soCaio = await NovaAbaAsync(ana, new { UsuariosVisiveis = C.Caio.ToString() });
        var paraTodos = await NovaAbaAsync(ana, new { });

        var deBruno = await AbasVisiveisAsync(bruno);
        Assert.Contains(daEquipe, deBruno);
        Assert.DoesNotContain(soCaio, deBruno);
        Assert.Contains(paraTodos, deBruno);

        var deCaio = await AbasVisiveisAsync(caio);
        Assert.DoesNotContain(daEquipe, deCaio);
        Assert.Contains(soCaio, deCaio);
        await EsperarAsync(await caio.GetAsync($"/odata/Visualizacoes({daEquipe})"), HttpStatusCode.NotFound);
        await EsperarAsync(await PatchAsync(caio, $"/odata/Visualizacoes({daEquipe})", new { Nome = "Invadida" }), HttpStatusCode.NotFound);

        // O dono e o administrador sempre veem.
        Assert.True((await AbasVisiveisAsync(ana)).IsSupersetOf([daEquipe, soCaio, paraTodos]));
        Assert.True((await AbasVisiveisAsync(admin)).IsSupersetOf([daEquipe, soCaio, paraTodos]));
    }

    [Fact]
    public async Task So_o_dono_altera_aba_travada_e_muda_o_compartilhamento()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var caio = await ComoAsync(Cenario.EmailCaio);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var travada = await NovaAbaAsync(ana, new { SomenteDonoEdita = true });
        var livre = await NovaAbaAsync(ana, new { });

        Assert.Contains(travada, await AbasVisiveisAsync(caio));
        await EsperarAsync(await PatchAsync(caio, $"/odata/Visualizacoes({travada})", new { Colunas = "Titulo" }), HttpStatusCode.Forbidden);
        await EsperarAsync(await caio.DeleteAsync($"/odata/Visualizacoes({travada})"), HttpStatusCode.Forbidden);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Visualizacoes({travada})", new { Colunas = "Titulo,Valor" }), HttpStatusCode.OK);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Visualizacoes({travada})", new { Nome = Unico("Minha") }), HttpStatusCode.OK);

        // Aba livre: quem vê altera o filtro, mas não com quem ela é compartilhada nem a trava.
        await EsperarAsync(await PatchAsync(caio, $"/odata/Visualizacoes({livre})", new { Filtro = "Valor gt 10" }), HttpStatusCode.OK);
        await EsperarAsync(await PatchAsync(caio, $"/odata/Visualizacoes({livre})", new { UsuariosVisiveis = C.Caio.ToString() }), HttpStatusCode.Forbidden);
        await EsperarAsync(await PatchAsync(caio, $"/odata/Visualizacoes({livre})", new { SomenteDonoEdita = true }), HttpStatusCode.Forbidden);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Visualizacoes({livre})", new { SomenteDonoEdita = true }), HttpStatusCode.OK);
        await EsperarAsync(await caio.DeleteAsync($"/odata/Visualizacoes({livre})"), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.DeleteAsync($"/odata/Visualizacoes({livre})"), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Dono_e_quem_cria_e_nao_muda_e_dados_invalidos_sao_recusados()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        var id = await NovaAbaAsync(ana, new { CriadoPorId = C.Caio, UsuariosVisiveis = $" {C.Caio}, {C.Caio} ,x" });
        await EsperarAsync(await PatchAsync(ana, $"/odata/Visualizacoes({id})", new { CriadoPorId = C.Caio }), HttpStatusCode.OK);
        var salva = await Api.NoBancoAsync(C.EmpresaA, db => db.VisualizacoesSalvas.IgnoreQueryFilters().AsNoTracking().SingleAsync(v => v.Id == id));
        Assert.Equal(C.Ana, salva.CriadoPorId);
        Assert.Equal(C.Caio.ToString(), salva.UsuariosVisiveis);

        var semNome = await EsperarAsync(await ana.PostAsync("/odata/Visualizacoes", Json(new { Nome = "  ", EntidadeAlvo = "Negocio" })), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("nome da aba", semNome);
        await EsperarAsync(await ana.PostAsync("/odata/Visualizacoes", Json(new { Nome = "X", EntidadeAlvo = "Negocio", UsuariosVisiveis = "999999999" })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await ana.PostAsync("/odata/Visualizacoes", Json(new { Nome = "X", EntidadeAlvo = "Negocio", EquipesVisiveis = "999999999" })), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Aba_de_outra_empresa_nao_aparece()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var adminB = await ComoAsync(Cenario.EmailAdminB);
        var id = await NovaAbaAsync(ana, new { });

        Assert.DoesNotContain(id, await AbasVisiveisAsync(adminB));
        await EsperarAsync(await adminB.GetAsync($"/odata/Visualizacoes({id})"), HttpStatusCode.NotFound);
        await EsperarAsync(await adminB.DeleteAsync($"/odata/Visualizacoes({id})"), HttpStatusCode.NotFound);
    }
}
