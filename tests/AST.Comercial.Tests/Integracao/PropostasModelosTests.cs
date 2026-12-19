using System.Net;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Propostas, fase P6: modelos por equipe e por funil, com padrão por funil e padrão da empresa.</summary>
public class PropostasModelosTests(ApiFixture api) : TesteApi(api)
{
    private static async Task<long> ModeloAsync(HttpClient admin, string nome, object extra)
    {
        var corpo = new Dictionary<string, object?> { ["Nome"] = Unico(nome), ["EntidadeAlvo"] = "Proposta" };
        foreach (var p in extra.GetType().GetProperties()) corpo[p.Name] = p.GetValue(extra);
        var id = IdDe(await CriarAsync(admin, "/odata/ModelosDocumento", corpo));
        await CriarAsync(admin, "/odata/SecoesModelo", new { ModeloDocumentoId = id, Nome = "Corpo", Ordem = 1, ConteudoHtml = $"<h1>{nome}</h1>" });
        return id;
    }

    private static async Task<List<(long Id, bool Padrao)>> DisponiveisAsync(HttpClient http, long negocio)
    {
        var resp = await http.GetAsync($"/api/modelos-documento/disponiveis?negocioId={negocio}");
        await EsperarAsync(resp, HttpStatusCode.OK);
        return (await LerJsonAsync(resp)).EnumerateArray().Select(m => (m.GetProperty("id").GetInt64(), m.GetProperty("padrao").GetBoolean())).ToList();
    }

    private Task<ModeloDocumento> LerModeloAsync(long id)
        => Api.NoBancoAsync(C.EmpresaA, db => db.ModelosDocumento.IgnoreQueryFilters().AsNoTracking().SingleAsync(m => m.Id == id));

    [Fact]
    public async Task Equipe_e_funil_decidem_quais_modelos_aparecem_e_qual_vem_escolhido()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);   // equipe Norte
        using var caio = await ComoAsync(Cenario.EmailCaio); // sem equipe
        var geral = await ModeloAsync(admin, "Geral", new { Padrao = true });
        var norte = await ModeloAsync(admin, "Só Norte", new { EquipesPermitidas = new[] { C.EquipeNorte } });
        var rigido = await ModeloAsync(admin, "Funil rígido", new { FunisPermitidos = new[] { C.FunilRigido }, FunisPadrao = new[] { C.FunilRigido } });
        try
        {
            var negocioPadraoAna = await NovoNegocioAsync(C.Ana, funilId: C.FunilPadrao);
            var negocioRigidoAna = await NovoNegocioAsync(C.Ana, funilId: C.FunilRigido);
            var negocioPadraoCaio = await NovoNegocioAsync(C.Caio, funilId: C.FunilPadrao);
            var negocioRigidoCaio = await NovoNegocioAsync(C.Caio, funilId: C.FunilRigido);

            var anaPadrao = await DisponiveisAsync(ana, negocioPadraoAna);
            Assert.Contains(anaPadrao, m => m.Id == norte);
            Assert.DoesNotContain(anaPadrao, m => m.Id == rigido); // só no funil rígido
            Assert.Equal(geral, anaPadrao.Single(m => m.Padrao).Id); // padrão da empresa

            var anaRigido = await DisponiveisAsync(ana, negocioRigidoAna);
            Assert.Equal(rigido, anaRigido.Single(m => m.Padrao).Id); // padrão do funil vale antes

            var caioPadrao = await DisponiveisAsync(caio, negocioPadraoCaio);
            Assert.DoesNotContain(caioPadrao, m => m.Id == norte); // não é da equipe
            Assert.Contains(await DisponiveisAsync(admin, negocioPadraoCaio), m => m.Id == norte); // administrador vê todos

            // Usar modelo fora do alcance é recusado; sem escolher, vem o padrão do funil.
            await EsperarAsync(await caio.PostAsync("/odata/Propostas", Json(new { Titulo = "X", NegocioId = negocioPadraoCaio, ModeloDocumentoId = norte })), HttpStatusCode.UnprocessableEntity);
            var semModelo = IdDe(await CriarAsync(caio, "/odata/Propostas", new { Titulo = Unico("Sem modelo"), NegocioId = negocioRigidoCaio }));
            var p = await Api.NoBancoAsync(C.EmpresaA, db => db.Propostas.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == semModelo));
            Assert.Equal(rigido, p.ModeloDocumentoId);
            await EsperarAsync(await PatchAsync(caio, $"/odata/Propostas({semModelo})", new { ModeloDocumentoId = norte }), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await caio.PostAsync($"/odata/Propostas({semModelo})/RenderizarDocumento", Json(new { modeloId = norte })), HttpStatusCode.UnprocessableEntity);
            // O modelo que a proposta já tem continua valendo para gerar.
            await EsperarAsync(await caio.PostAsync($"/odata/Propostas({semModelo})/GerarDocumento", Json(new { })), HttpStatusCode.OK);
        }
        finally
        {
            foreach (var m in new[] { geral, norte, rigido }) await admin.DeleteAsync($"/odata/ModelosDocumento({m})");
        }
    }

    [Fact]
    public async Task Padrao_da_empresa_e_padrao_do_funil_sao_unicos_e_validados()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var a = await ModeloAsync(admin, "Padrão A", new { Padrao = true, FunisPadrao = new[] { C.FunilPadrao } });
        var b = await ModeloAsync(admin, "Padrão B", new { });
        try
        {
            await EsperarAsync(await PatchAsync(admin, $"/odata/ModelosDocumento({b})", new { Padrao = true, FunisPadrao = new[] { C.FunilPadrao } }), HttpStatusCode.OK);
            var (ma, mb) = (await LerModeloAsync(a), await LerModeloAsync(b));
            Assert.False(ma.Padrao);
            Assert.Empty(ma.FunisPadrao);
            Assert.True(mb.Padrao);
            Assert.Equal([C.FunilPadrao], mb.FunisPadrao);

            // Padrão num funil em que o modelo não pode ser usado; equipe ou funil que não existem.
            await EsperarAsync(await PatchAsync(admin, $"/odata/ModelosDocumento({b})", new { FunisPermitidos = new[] { C.FunilRigido } }), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await PatchAsync(admin, $"/odata/ModelosDocumento({b})", new { EquipesPermitidas = new[] { 999_999L } }), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await PatchAsync(admin, $"/odata/ModelosDocumento({b})", new { FunisPermitidos = new[] { 999_999L } }), HttpStatusCode.UnprocessableEntity);
            Assert.Empty((await LerModeloAsync(b)).FunisPermitidos);
        }
        finally
        {
            foreach (var m in new[] { a, b }) await admin.DeleteAsync($"/odata/ModelosDocumento({m})");
        }
    }

    [Fact]
    public async Task Duplicar_copia_secoes_e_alcance_mas_nao_o_padrao()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var original = await ModeloAsync(admin, "Original", new { Padrao = true, EquipesPermitidas = new[] { C.EquipeNorte }, FunisPermitidos = new[] { C.FunilPadrao }, FunisPadrao = new[] { C.FunilPadrao }, MargemSuperior = 25 });
        long copia = 0;
        try
        {
            var resp = await admin.PostAsync($"/odata/ModelosDocumento({original})/Duplicar", Json(new { }));
            await EsperarAsync(resp, HttpStatusCode.Created);
            copia = (await LerJsonAsync(resp)).GetProperty("Id").GetInt64();

            var m = await Api.NoBancoAsync(C.EmpresaA, db => db.ModelosDocumento.IgnoreQueryFilters().AsNoTracking().Include(x => x.Secoes).SingleAsync(x => x.Id == copia));
            Assert.StartsWith("Cópia de ", m.Nome);
            Assert.False(m.Padrao);
            Assert.Empty(m.FunisPadrao);
            Assert.Equal([C.EquipeNorte], m.EquipesPermitidas);
            Assert.Equal([C.FunilPadrao], m.FunisPermitidos);
            Assert.Equal(25, m.MargemSuperior);
            Assert.Contains("<h1>Original</h1>", Assert.Single(m.Secoes).ConteudoHtml);
            Assert.True((await LerModeloAsync(original)).Padrao); // o original continua padrão

            using var ana = await ComoAsync(Cenario.EmailAna);
            await EsperarAsync(await ana.PostAsync($"/odata/ModelosDocumento({original})/Duplicar", Json(new { })), HttpStatusCode.Forbidden);
            await EsperarAsync(await admin.PostAsync("/odata/ModelosDocumento(999999)/Duplicar", Json(new { })), HttpStatusCode.NotFound);
        }
        finally
        {
            foreach (var m in new[] { original, copia }.Where(x => x > 0)) await admin.DeleteAsync($"/odata/ModelosDocumento({m})");
        }
    }
}
