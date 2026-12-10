using System.Net;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Produtos no negócio (itens e valor pela soma), regras de etapa do funil e cadastro de funis.</summary>
public class ProdutosFunisTests(ApiFixture api) : TesteApi(api)
{
    private async Task<long> NovoProdutoAsync(decimal preco)
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        return IdDe(await CriarAsync(admin, "/odata/Produtos", new { Nome = Unico("Produto"), Preco = preco, Codigo = Unico("P") }));
    }

    // ---- Produtos e itens ----

    [Fact]
    public async Task Vendedor_ve_produtos_mas_nao_cadastra()
    {
        var produto = await NovoProdutoAsync(10m);
        using var ana = await ComoAsync(Cenario.EmailAna);

        Assert.Single(await ListaAsync(ana, $"/odata/Produtos?$filter=Id eq {produto}"));
        await EsperarAsync(await ana.PostAsync("/odata/Produtos", Json(new { Nome = "Proibido", Preco = 1 })), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Item_usa_nome_e_preco_do_produto_e_calcula_o_total()
    {
        var produto = await NovoProdutoAsync(250m);
        var negocio = await NovoNegocioAsync(C.Ana);
        using var ana = await ComoAsync(Cenario.EmailAna);

        var item = await CriarAsync(ana, "/odata/ItensNegocio", new { NegocioId = negocio, ProdutoId = produto, Quantidade = 4, Desconto = 10 });

        Assert.Equal(250m, item.GetProperty("PrecoUnitario").GetDecimal());
        Assert.Equal(900m, item.GetProperty("Total").GetDecimal());
        Assert.StartsWith("Produto", item.GetProperty("Descricao").GetString());
    }

    [Theory]
    [InlineData(0, 10, 0)]     // quantidade zero
    [InlineData(1, -1, 0)]     // preço negativo
    [InlineData(1, 10, 101)]   // desconto acima de 100%
    public async Task Item_invalido_da_422(decimal quantidade, decimal preco, decimal desconto)
    {
        var negocio = await NovoNegocioAsync(C.Ana);
        using var ana = await ComoAsync(Cenario.EmailAna);

        await EsperarAsync(await ana.PostAsync("/odata/ItensNegocio", Json(new
        {
            NegocioId = negocio, Descricao = "Item", Quantidade = quantidade, PrecoUnitario = preco, Desconto = desconto,
        })), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Valor_do_negocio_pela_soma_dos_itens()
    {
        var negocio = await NovoNegocioAsync(C.Ana, valor: null);
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.PostAsync($"/odata/Negocios({negocio})/AtualizarValorPelosItens", null), HttpStatusCode.UnprocessableEntity);

        await CriarAsync(ana, "/odata/ItensNegocio", new { NegocioId = negocio, Descricao = "A", Quantidade = 2, PrecoUnitario = 150 });
        await CriarAsync(ana, "/odata/ItensNegocio", new { NegocioId = negocio, Descricao = "B", Quantidade = 1, PrecoUnitario = 99.9 });

        var resp = await ana.PostAsync($"/odata/Negocios({negocio})/AtualizarValorPelosItens", null);
        await EsperarAsync(resp, HttpStatusCode.OK);
        Assert.Equal(399.9m, (await LerJsonAsync(resp)).GetProperty("valor").GetDecimal());
        Assert.Equal(399.9m, (await LerNegocioAsync(negocio)).Valor);
    }

    [Fact]
    public async Task Funil_que_exige_produtos_ganha_depois_de_ter_item()
    {
        var negocio = await NovoNegocioAsync(C.Ana, funilId: C.FunilRigido);
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.PostAsync($"/odata/Negocios({negocio})/Ganhar", null), HttpStatusCode.UnprocessableEntity);

        await CriarAsync(ana, "/odata/ItensNegocio", new { NegocioId = negocio, Descricao = "Licença", Quantidade = 1, PrecoUnitario = 500 });

        await EsperarAsync(await ana.PostAsync($"/odata/Negocios({negocio})/Ganhar", null), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Item_em_negocio_de_outro_vendedor_e_negado()
    {
        var doCaio = await NovoNegocioAsync(C.Caio);
        using var ana = await ComoAsync(Cenario.EmailAna);

        var resp = await ana.PostAsync("/odata/ItensNegocio", Json(new { NegocioId = doCaio, Descricao = "X", Quantidade = 1, PrecoUnitario = 1 }));
        Assert.True(resp.StatusCode is HttpStatusCode.UnprocessableEntity or HttpStatusCode.Forbidden or HttpStatusCode.NotFound,
            $"Esperava recusa, veio {(int)resp.StatusCode}: {await resp.Content.ReadAsStringAsync()}");
    }

    // ---- Funis e etapas ----

    private async Task<(long Funil, long[] Etapas)> NovoFunilAsync(bool proibirRetorno = false, bool exigirTodas = false)
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var funil = IdDe(await CriarAsync(admin, "/odata/Funis", new { Nome = Unico("Funil"), Ordem = 9, ProibirRetornoEtapa = proibirRetorno, ExigirTodasEtapas = exigirTodas }));
        var etapas = new List<long>();
        for (var i = 1; i <= 3; i++)
            etapas.Add(IdDe(await CriarAsync(admin, $"/odata/Funis({funil})/Etapas", new { Nome = $"Etapa {i}", Ordem = i })));
        return (funil, [.. etapas]);
    }

    private async Task<long> NegocioNaEtapaAsync(long funil, long etapa)
    {
        var id = await NovoNegocioAsync(C.Ana);
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var n = await db.Negocios.SingleAsync(x => x.Id == id);
            (n.FunilId, n.EtapaId) = (funil, etapa);
            await db.SaveChangesAsync();
        });
        return id;
    }

    [Fact]
    public async Task Funil_que_proibe_retorno_nao_deixa_voltar_etapa()
    {
        var (funil, etapas) = await NovoFunilAsync(proibirRetorno: true);
        var negocio = await NegocioNaEtapaAsync(funil, etapas[1]);
        using var ana = await ComoAsync(Cenario.EmailAna);

        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({negocio})", new { EtapaId = etapas[0] }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({negocio})", new { EtapaId = etapas[2] }), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Funil_que_exige_todas_as_etapas_nao_deixa_pular()
    {
        var (funil, etapas) = await NovoFunilAsync(exigirTodas: true);
        var negocio = await NegocioNaEtapaAsync(funil, etapas[0]);
        using var ana = await ComoAsync(Cenario.EmailAna);

        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({negocio})", new { EtapaId = etapas[2] }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({negocio})", new { EtapaId = etapas[1] }), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Etapa_de_outro_funil_e_recusada()
    {
        var (_, etapas) = await NovoFunilAsync();
        var negocio = await NovoNegocioAsync(C.Ana);
        using var ana = await ComoAsync(Cenario.EmailAna);

        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({negocio})", new { EtapaId = etapas[0] }), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Funil_ou_etapa_com_negocios_abertos_nao_pode_ser_arquivado()
    {
        var (funil, etapas) = await NovoFunilAsync();
        await NegocioNaEtapaAsync(funil, etapas[0]);
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        await EsperarAsync(await admin.DeleteAsync($"/odata/Funis({funil})/Etapas({etapas[0]})"), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.DeleteAsync($"/odata/Funis({funil})"), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.DeleteAsync($"/odata/Funis({funil})/Etapas({etapas[2]})"), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Reordenar_etapas_muda_a_ordem()
    {
        var (funil, etapas) = await NovoFunilAsync();
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        var invertidas = Enumerable.Reverse(etapas).ToArray();
        await EsperarAsync(await admin.PostAsync($"/odata/Funis({funil})/ReordenarEtapas", Json(new { Ids = invertidas })), HttpStatusCode.NoContent);

        var ordem = await Api.NoBancoAsync(C.EmpresaA, db => db.EtapasFunil.AsNoTracking().Where(e => e.FunilId == funil).OrderBy(e => e.Ordem).Select(e => e.Id).ToListAsync());
        Assert.Equal(invertidas, ordem);
    }

    [Fact]
    public async Task Vendedor_nao_cria_funil_e_funil_sem_nome_da_422()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        await EsperarAsync(await ana.PostAsync("/odata/Funis", Json(new { Nome = "Funil da Ana" })), HttpStatusCode.Forbidden);
        await EsperarAsync(await admin.PostAsync("/odata/Funis", Json(new { Nome = "  " })), HttpStatusCode.UnprocessableEntity);
    }
}
