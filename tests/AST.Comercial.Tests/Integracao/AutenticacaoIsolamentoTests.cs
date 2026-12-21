using System.Net;
using System.Net.Http.Json;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Login, exigência de token e isolamento de dados entre empresas (tenants).</summary>
public class AutenticacaoIsolamentoTests(ApiFixture api) : TesteApi(api)
{
    [Fact]
    public async Task Senha_errada_da_401()
    {
        using var http = Api.ClienteAnonimo();
        var resp = await http.PostAsJsonAsync("/api/autenticacao/login", new { email = Cenario.EmailAna, senha = "errada" });
        await EsperarAsync(resp, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Sem_token_nao_acessa_dados()
    {
        using var http = Api.ClienteAnonimo();
        await EsperarAsync(await http.GetAsync("/odata/Negocios"), HttpStatusCode.Unauthorized);
        await EsperarAsync(await http.GetAsync("/api/metas/progresso"), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Token_invalido_da_401()
    {
        using var http = Api.ClienteAnonimo();
        http.DefaultRequestHeaders.Authorization = new("Bearer", "eyJhbGciOiJIUzI1NiJ9.e30.assinatura-falsa");
        await EsperarAsync(await http.GetAsync("/odata/Negocios"), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Admin_de_uma_empresa_nao_ve_negocio_da_outra()
    {
        using var adminA = await ComoAsync(Cenario.EmailAdminA);
        var proprio = await NovoNegocioAsync(C.AdminA);

        var visiveis = await IdsVisiveisAsync(adminA, proprio, C.NegocioEmpresaB);

        Assert.Contains(proprio, visiveis);
        Assert.DoesNotContain(C.NegocioEmpresaB, visiveis);
    }

    [Fact]
    public async Task Admin_nao_le_nem_altera_negocio_de_outra_empresa_pelo_id()
    {
        using var adminA = await ComoAsync(Cenario.EmailAdminA);

        await EsperarAsync(await adminA.GetAsync($"/odata/Negocios({C.NegocioEmpresaB})"), HttpStatusCode.NotFound);
        await EsperarAsync(await PatchAsync(adminA, $"/odata/Negocios({C.NegocioEmpresaB})", new { Titulo = "invadido" }), HttpStatusCode.NotFound);
        await EsperarAsync(await adminA.DeleteAsync($"/odata/Negocios({C.NegocioEmpresaB})"), HttpStatusCode.NotFound);
        await EsperarAsync(await adminA.PostAsync($"/odata/Negocios({C.NegocioEmpresaB})/Ganhar", null), HttpStatusCode.NotFound);

        var negocio = await Api.NoBancoAsync(C.EmpresaB, db => Task.FromResult(db.Negocios.Single(n => n.Id == C.NegocioEmpresaB)));
        Assert.Equal("Negócio secreto da B", negocio.Titulo);
        Assert.True(negocio.Ativo);
    }

    [Fact]
    public async Task Admin_da_outra_empresa_ve_so_o_que_e_dela()
    {
        using var adminB = await ComoAsync(Cenario.EmailAdminB);
        var daA = await NovoNegocioAsync(C.AdminA);

        var visiveis = await IdsVisiveisAsync(adminB, daA, C.NegocioEmpresaB);

        Assert.Equal([C.NegocioEmpresaB], visiveis);
    }

    [Fact]
    public async Task Nao_grava_referencia_a_registro_de_outra_empresa()
    {
        using var adminA = await ComoAsync(Cenario.EmailAdminA);

        var corpo = await EsperarAsync(await adminA.PostAsync("/odata/Negocios", Json(new
        {
            Titulo = "Cliente alheio", ClienteId = C.ClienteB, FunilId = C.FunilPadrao, EtapaId = C.EtapaPadrao,
        })), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("ClienteId", corpo);

        var proprio = await NovoNegocioAsync(C.AdminA);
        await EsperarAsync(await PatchAsync(adminA, $"/odata/Negocios({proprio})", new { ClienteId = C.ClienteB }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await adminA.PostAsync("/odata/Atividades", Json(new { Titulo = "Ligar", ClienteId = C.ClienteB })), HttpStatusCode.UnprocessableEntity);

        Assert.Equal(C.ClienteA, (await LerNegocioAsync(proprio)).ClienteId);
    }

    [Fact]
    public async Task Referencia_ao_catalogo_global_continua_valendo()
    {
        using var adminA = await ComoAsync(Cenario.EmailAdminA);
        var proprio = await NovoNegocioAsync(C.AdminA);

        await EsperarAsync(await PatchAsync(adminA, $"/odata/Negocios({proprio})", new { MoedaId = C.MoedaUsd }), HttpStatusCode.OK);
        Assert.Equal(C.MoedaUsd, (await LerNegocioAsync(proprio)).MoedaId);
    }
}
