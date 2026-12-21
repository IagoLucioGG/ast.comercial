using System.Net;
using System.Text.Json;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Listas de preço: regras do cadastro, preço sugerido no negócio pela lista padrão e cópia dos preços base.</summary>
public class ListasPrecoTests(ApiFixture api) : TesteApi(api)
{
    private static async Task<long> ProdutoAsync(HttpClient admin, decimal preco)
        => IdDe(await CriarAsync(admin, "/odata/Produtos", new { Nome = Unico("Produto lista"), Preco = preco, Disponivel = true }));

    private static async Task<decimal> PrecoNoNegocioAsync(HttpClient http, long negocio, long produto)
    {
        var item = await CriarAsync(http, "/odata/ItensNegocio", new { NegocioId = negocio, ProdutoId = produto, Quantidade = 1 });
        return Prop(item, "PrecoUnitario").GetDecimal();
    }

    [Fact]
    public async Task Lista_padrao_e_unica_e_sugere_o_preco_no_negocio_enquanto_vigente()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var produto = await ProdutoAsync(admin, 100m);
        var lista = IdDe(await CriarAsync(admin, "/odata/ListasPreco", new { Nome = Unico("Atacado"), Padrao = true }));
        var outra = IdDe(await CriarAsync(admin, "/odata/ListasPreco", new { Nome = Unico("Varejo"), Padrao = true }));
        try
        {
            // Só uma lista padrão por empresa: a última marcada vence.
            Assert.False(Prop(await LerJsonAsync(await admin.GetAsync($"/odata/ListasPreco({lista})")), "Padrao").GetBoolean());
            await EsperarAsync(await PatchAsync(admin, $"/odata/ListasPreco({lista})", new { Padrao = true }), HttpStatusCode.OK);
            Assert.False(Prop(await LerJsonAsync(await admin.GetAsync($"/odata/ListasPreco({outra})")), "Padrao").GetBoolean());

            await CriarAsync(admin, "/odata/ItensListaPreco", new { ListaPrecoId = lista, ProdutoId = produto, Preco = 80m });
            var negocio = await NovoNegocioAsync(C.Ana);
            Assert.Equal(80m, await PrecoNoNegocioAsync(admin, negocio, produto));

            // Fora da vigência, volta ao preço do produto.
            await EsperarAsync(await PatchAsync(admin, $"/odata/ListasPreco({lista})", new
            {
                VigenciaInicio = DateTime.UtcNow.Date.AddDays(-30), VigenciaFim = DateTime.UtcNow.Date.AddDays(-1),
            }), HttpStatusCode.OK);
            Assert.Equal(100m, await PrecoNoNegocioAsync(admin, negocio, produto));
        }
        finally
        {
            await admin.DeleteAsync($"/odata/ListasPreco({lista})");
            await admin.DeleteAsync($"/odata/ListasPreco({outra})");
        }
    }

    [Fact]
    public async Task Item_repetido_preco_negativo_e_vigencia_invertida_sao_recusados()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var produto = await ProdutoAsync(admin, 10m);
        var lista = IdDe(await CriarAsync(admin, "/odata/ListasPreco", new { Nome = Unico("Regras") }));

        await CriarAsync(admin, "/odata/ItensListaPreco", new { ListaPrecoId = lista, ProdutoId = produto, Preco = 9m });
        var repetido = await EsperarAsync(await admin.PostAsync("/odata/ItensListaPreco", Json(new { ListaPrecoId = lista, ProdutoId = produto, Preco = 8m })), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("já está na lista", repetido);
        var outro = await ProdutoAsync(admin, 10m);
        await EsperarAsync(await admin.PostAsync("/odata/ItensListaPreco", Json(new { ListaPrecoId = lista, ProdutoId = outro, Preco = -1m })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await PatchAsync(admin, $"/odata/ListasPreco({lista})", new
        {
            VigenciaInicio = DateTime.UtcNow.Date, VigenciaFim = DateTime.UtcNow.Date.AddDays(-5),
        }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsync("/odata/ListasPreco", Json(new { Nome = " " })), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Copiar_precos_base_cria_os_que_faltam_e_so_sobrescreve_quando_pedido()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var produto = await ProdutoAsync(admin, 55m);
        var lista = IdDe(await CriarAsync(admin, "/odata/ListasPreco", new { Nome = Unico("Cópia") }));
        await CriarAsync(admin, "/odata/ItensListaPreco", new { ListaPrecoId = lista, ProdutoId = produto, Preco = 50m });
        var foraDaLista = await ProdutoAsync(admin, 33m);

        async Task<decimal> PrecoNaLista(long p)
        {
            var itens = await ListaAsync(admin, $"/odata/ItensListaPreco?$filter=ListaPrecoId eq {lista} and ProdutoId eq {p}");
            return Prop(itens.Single(), "Preco").GetDecimal();
        }

        var sem = await LerJsonAsync(await admin.PostAsync($"/api/listas-preco/{lista}/copiar-precos-base", null));
        int Contagem(string nome) => sem.EnumerateObject().First(p => p.Name.Equals(nome, StringComparison.OrdinalIgnoreCase)).Value.GetInt32();
        Assert.True(Contagem("criados") >= 1 && Contagem("ignorados") >= 1, sem.ToString());
        Assert.Equal(50m, await PrecoNaLista(produto));
        Assert.Equal(33m, await PrecoNaLista(foraDaLista));

        await EsperarAsync(await admin.PostAsync($"/api/listas-preco/{lista}/copiar-precos-base?sobrescrever=true", null), HttpStatusCode.OK);
        Assert.Equal(55m, await PrecoNaLista(produto));
    }

    [Fact]
    public async Task Vendedor_consulta_mas_nao_cria_lista()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.GetAsync("/odata/ListasPreco"), HttpStatusCode.OK);
        await EsperarAsync(await ana.PostAsync("/odata/ListasPreco", Json(new { Nome = Unico("Da vendedora") })), HttpStatusCode.Forbidden);
    }
}
