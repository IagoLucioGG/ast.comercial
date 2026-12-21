using System.Net;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Formulários: um padrão por entidade, nome único, formulários de negócio no seed e formulários por funil.</summary>
public class FormulariosTests(ApiFixture api) : TesteApi(api)
{
    private static async Task<long> NovoFormularioAsync(HttpClient admin, string entidade, bool padrao = false, string? nome = null)
        => IdDe(await CriarAsync(admin, "/odata/Formularios", new { Nome = nome ?? Unico("Formulário"), EntidadeAlvo = entidade, Padrao = padrao }));

    [Fact]
    public async Task Marcar_um_formulario_como_padrao_desmarca_o_anterior_da_mesma_entidade()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        // Proposta: nenhum outro teste de API depende do formulário padrão dela.
        var primeiro = await NovoFormularioAsync(admin, "Proposta", padrao: true);
        var segundo = await NovoFormularioAsync(admin, "Proposta", padrao: true);
        var outraEntidade = await NovoFormularioAsync(admin, "Atividade");

        var padroes = await Api.NoBancoAsync(C.EmpresaA, db => db.Formularios.AsNoTracking()
            .Where(f => f.EntidadeAlvo == Domain.Entidades.EntidadeAlvo.Proposta && f.Padrao).Select(f => f.Id).ToListAsync());
        Assert.Equal([segundo], padroes);

        await EsperarAsync(await PatchAsync(admin, $"/odata/Formularios({primeiro})", new { Padrao = true }), HttpStatusCode.OK);
        Assert.False(await Api.NoBancoAsync(C.EmpresaA, db => db.Formularios.AsNoTracking().Where(f => f.Id == segundo).Select(f => f.Padrao).SingleAsync()));
        // O padrão de outra entidade não muda.
        Assert.True(await Api.NoBancoAsync(C.EmpresaA, db => db.Formularios.AsNoTracking()
            .AnyAsync(f => f.EntidadeAlvo == Domain.Entidades.EntidadeAlvo.Atividade && f.Padrao && f.Id != outraEntidade)));
    }

    [Fact]
    public async Task Nome_repetido_na_mesma_entidade_e_recusado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var nome = Unico("Repetido");
        await NovoFormularioAsync(admin, "Proposta", nome: nome);
        await EsperarAsync(await admin.PostAsync("/odata/Formularios", Json(new { Nome = nome, EntidadeAlvo = "Proposta" })), HttpStatusCode.Conflict);
        await EsperarAsync(await admin.PostAsync("/odata/Formularios", Json(new { Nome = "  ", EntidadeAlvo = "Proposta" })), HttpStatusCode.UnprocessableEntity);
        // Mesmo nome em outra entidade é permitido.
        await NovoFormularioAsync(admin, "Produto", nome: nome);
    }

    [Fact]
    public async Task Empresa_nova_ganha_o_formulario_de_propostas()
    {
        var propostas = await Api.NoBancoAsync(C.EmpresaB, db => db.Formularios.AsNoTracking()
            .Where(f => f.EntidadeAlvo == Domain.Entidades.EntidadeAlvo.Proposta).Include(f => f.Campos).ToListAsync());
        var padrao = Assert.Single(propostas, f => f.Padrao);
        Assert.Equal("Propostas", padrao.Nome);
        Assert.Contains(padrao.Campos, c => c.NomeCampoFixo == "DataExpiracao");
    }

    [Fact]
    public async Task Empresa_nova_ganha_os_formularios_de_negocio()
    {
        var forms = await Api.NoBancoAsync(C.EmpresaB, db => db.Formularios.AsNoTracking()
            .Where(f => f.EntidadeAlvo == Domain.Entidades.EntidadeAlvo.Negocio).Include(f => f.Campos).ToListAsync());

        var padrao = Assert.Single(forms, f => f.Padrao);
        Assert.Equal("Negócios", padrao.Nome);
        Assert.Contains(padrao.Campos, c => c.NomeCampoFixo == "PrevisaoFechamento");
        Assert.Contains(forms, f => f.Nome == "Negócios (mini)" && !f.Padrao);
    }

    [Fact]
    public async Task Funil_escolhe_formularios_de_negocio_e_eles_ficam_protegidos()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var funil = IdDe(await CriarAsync(admin, "/odata/Funis", new { Nome = Unico("Funil com formulário"), Ordem = 60 }));
        var completo = await NovoFormularioAsync(admin, "Negocio");
        var rapido = await NovoFormularioAsync(admin, "Negocio");
        var deCliente = await NovoFormularioAsync(admin, "Cliente");

        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({funil})", new { FormularioId = completo, FormularioRapidoId = rapido }), HttpStatusCode.OK);
        var salvo = await Api.NoBancoAsync(C.EmpresaA, db => db.Funis.AsNoTracking().SingleAsync(f => f.Id == funil));
        Assert.Equal((completo, rapido), (salvo.FormularioId, salvo.FormularioRapidoId));

        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({funil})", new { FormularioId = deCliente }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({funil})", new { FormularioRapidoId = 999999999L }), HttpStatusCode.UnprocessableEntity);

        // Em uso no funil: não exclui nem deixa de ser de negócio.
        var corpo = await EsperarAsync(await admin.DeleteAsync($"/odata/Formularios({rapido})"), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("em uso no funil", corpo);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Formularios({completo})", new { EntidadeAlvo = "Cliente" }), HttpStatusCode.UnprocessableEntity);

        // Tirando do funil, pode excluir.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({funil})", new { FormularioRapidoId = (long?)null }), HttpStatusCode.OK);
        await EsperarAsync(await admin.DeleteAsync($"/odata/Formularios({rapido})"), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Vendedor_le_o_formulario_do_funil()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        var json = await LerJsonAsync(await ana.GetAsync($"/odata/Funis({C.FunilPadrao})?$select=Id,FormularioId,FormularioRapidoId"));
        Assert.True(json.TryGetProperty("FormularioRapidoId", out _));
    }
}
