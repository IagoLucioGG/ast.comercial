using System.Net;
using System.Text;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Comportamentos transversais da API: cabeçalhos de segurança, rota inexistente, sanitização e erros.</summary>
public class InfraestruturaHttpTests(ApiFixture api) : TesteApi(api)
{
    [Fact]
    public async Task Respostas_trazem_cabecalhos_de_seguranca()
    {
        using var http = Api.ClienteAnonimo();
        var resp = await http.GetAsync("/odata/Negocios");

        Assert.Equal("DENY", resp.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("nosniff", resp.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("max-age", resp.Headers.GetValues("Strict-Transport-Security").Single());
        Assert.False(resp.Headers.Contains("Server"));
    }

    [Fact]
    public async Task Rota_inexistente_responde_404_em_json()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var corpo = await EsperarAsync(await admin.GetAsync("/api/rota-que-nao-existe"), HttpStatusCode.NotFound);
        Assert.Contains("Rota não encontrada", corpo);
    }

    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("<iframe src=x>")]
    [InlineData("x'; DROP TABLE \"Negocio\"; --")]
    [InlineData("javascript:alert(1)")]
    [InlineData("<img src=x onerror=alert(1)>")]
    public async Task Conteudo_malicioso_e_bloqueado(string titulo)
    {
        var id = await NovoNegocioAsync(C.Ana, titulo: "Original");
        using var ana = await ComoAsync(Cenario.EmailAna);

        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { Titulo = titulo }), HttpStatusCode.BadRequest);
        Assert.Equal("Original", (await LerNegocioAsync(id)).Titulo);
    }

    [Theory]
    [InlineData("Telefone = (11) 99999-0000")]
    [InlineData("Reunião = confirmada")]
    [InlineData("Condição especial: 10% à vista")]
    [InlineData("Documentação.pdf enviada")]
    public async Task Texto_comum_nao_e_confundido_com_ataque(string titulo)
    {
        var id = await NovoNegocioAsync(C.Ana);
        using var ana = await ComoAsync(Cenario.EmailAna);

        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { Titulo = titulo }), HttpStatusCode.OK);
        Assert.Equal(titulo, (await LerNegocioAsync(id)).Titulo);
    }

    [Fact]
    public async Task Corpo_json_quebrado_da_400_sem_vazar_detalhes()
    {
        var id = await NovoNegocioAsync(C.Ana);
        using var ana = await ComoAsync(Cenario.EmailAna);

        var resp = await ana.PatchAsync($"/odata/Negocios({id})", new StringContent("{\"Titulo\": ", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
        Assert.DoesNotContain("   at ", await resp.Content.ReadAsStringAsync()); // sem stack trace
    }

    [Fact]
    public async Task Filtro_odata_respeita_o_limite_de_pagina()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var resp = await admin.GetAsync("/odata/Negocios?$top=1000");
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }
}
