using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
namespace AST.Comercial.Tests.Integracao;

/// <summary>Kits (produto com partes): estrutura, escolha no negócio e na proposta, preço e ciclos.</summary>
public class KitsProdutoTests(ApiFixture api) : TesteApi(api)
{
    private async Task<long> NovoProdutoAsync(HttpClient admin, string nome, decimal preco)
        => IdDe(await CriarAsync(admin, "/odata/Produtos", new { Nome = Unico(nome), Preco = preco, Codigo = Unico("K") }));

    private static Task<HttpResponseMessage> SalvarKitAsync(HttpClient http, long kit, object corpo)
        => http.PutAsJsonAsync($"/odata/Produtos@Kit({kit})", corpo);

    private sealed record Cenario3(long Kit, long Monitor, long Teclado, long Azul, long Verde, long Vermelho,
        long ParteMonitor, long ParteTeclado, long ParteAzul, long ParteVerde, long ParteVermelho);

    /// <summary>Kit "Estação": 2 monitores (sempre), teclado (opcional) e um grupo "Cor" de escolha apenas um.</summary>
    private async Task<Cenario3> KitEstacaoAsync(HttpClient admin, bool somaDasPartes = false, decimal precoKit = 1000m)
    {
        var kit = await NovoProdutoAsync(admin, "Estação", precoKit);
        var monitor = await NovoProdutoAsync(admin, "Monitor", 300m);
        var teclado = await NovoProdutoAsync(admin, "Teclado", 50m);
        var azul = await NovoProdutoAsync(admin, "Capa azul", 10m);
        var verde = await NovoProdutoAsync(admin, "Capa verde", 20m);
        var vermelho = await NovoProdutoAsync(admin, "Capa vermelha", 30m);
        var resp = await SalvarKitAsync(admin, kit, new
        {
            EhKit = true, PrecoPelasPartes = somaDasPartes,
            Grupos = new[] { new { Chave = "cor", Nome = "Cor", ApenasUm = true } },
            Partes = new object[]
            {
                new { Grupo = (string?)null, ProdutoId = monitor, Quantidade = 2m, Opcional = false },
                new { Grupo = (string?)null, ProdutoId = teclado, Quantidade = 1m, Opcional = true },
                new { Grupo = "cor", ProdutoId = azul, Quantidade = 1m, Opcional = false },
                new { Grupo = "cor", ProdutoId = verde, Quantidade = 1m, Opcional = false },
                new { Grupo = "cor", ProdutoId = vermelho, Quantidade = 1m, Opcional = false },
            },
        });
        await EsperarAsync(resp, HttpStatusCode.OK);
        var estrutura = await LerJsonAsync(resp);
        long ParteDe(long produto) => Prop(estrutura, "partes").EnumerateArray().Single(p => Prop(p, "produtoId").GetInt64() == produto).GetProperty("id").GetInt64();
        return new Cenario3(kit, monitor, teclado, azul, verde, vermelho, ParteDe(monitor), ParteDe(teclado), ParteDe(azul), ParteDe(verde), ParteDe(vermelho));
    }

    private static async Task<List<string>> NomesDasPartesAsync(HttpClient http, string url, long itemId)
    {
        var json = await LerJsonAsync(await http.GetAsync(url));
        return [.. json.EnumerateArray().Where(p => Prop(p, "itemId").GetInt64() == itemId).Select(p => Prop(p, "nome").GetString()!)];
    }

    [Fact]
    public async Task Detalhe_do_kit_traz_grupos_e_partes()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var k = await KitEstacaoAsync(admin);
        var kit = await LerJsonAsync(await admin.GetAsync($"/odata/Produtos@Kit({k.Kit})"));
        Assert.True(Prop(kit, "ehKit").GetBoolean());
        Assert.Single(Prop(kit, "grupos").EnumerateArray());
        Assert.Equal(5, Prop(kit, "partes").GetArrayLength());
        Assert.True(Prop(await LerJsonAsync(await admin.GetAsync($"/odata/Produtos({k.Kit})")), "EhKit").GetBoolean());
    }

    [Fact]
    public async Task Negocio_exige_escolha_do_grupo_apenas_um_e_guarda_as_partes()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var k = await KitEstacaoAsync(admin);
        var negocio = await NovoNegocioAsync(C.Ana);
        using var ana = await ComoAsync(Cenario.EmailAna);

        // Sem escolher a cor (nem pelo POST comum nem pelo de kit), o servidor recusa.
        Assert.Contains("Cor", await EsperarAsync(await ana.PostAsync("/odata/ItensNegocio@Kit", Json(new { NegocioId = negocio, ProdutoId = k.Kit })), HttpStatusCode.UnprocessableEntity));
        await EsperarAsync(await ana.PostAsync("/odata/ItensNegocio", Json(new { NegocioId = negocio, ProdutoId = k.Kit })), HttpStatusCode.UnprocessableEntity);
        // Duas cores no grupo "apenas um".
        await EsperarAsync(await ana.PostAsync("/odata/ItensNegocio@Kit", Json(new { NegocioId = negocio, ProdutoId = k.Kit, Partes = new[] { k.ParteAzul, k.ParteVerde } })),
            HttpStatusCode.UnprocessableEntity);
        // Parte de outro kit.
        var outro = await KitEstacaoAsync(admin);
        await EsperarAsync(await ana.PostAsync("/odata/ItensNegocio@Kit", Json(new { NegocioId = negocio, ProdutoId = k.Kit, Partes = new[] { outro.ParteAzul } })),
            HttpStatusCode.UnprocessableEntity);

        var item = await CriarAsync(ana, "/odata/ItensNegocio@Kit", new { NegocioId = negocio, ProdutoId = k.Kit, Quantidade = 2, Partes = new[] { k.ParteVerde } });
        var itemId = IdDe(item);
        Assert.Equal(1000m, Prop(item, "PrecoUnitario").GetDecimal()); // preço do próprio kit
        Assert.Equal(2000m, Prop(item, "Total").GetDecimal());
        var url = $"/odata/ItensNegocio@Partes?negocioId={negocio}";
        // Monitor (obrigatório) + cor escolhida; teclado opcional não entra.
        Assert.Equal(2, (await NomesDasPartesAsync(ana, url, itemId)).Count);
        Assert.DoesNotContain((await NomesDasPartesAsync(ana, url, itemId)), n => n.StartsWith("Teclado"));

        // Troca a cor e inclui o teclado opcional.
        await EsperarAsync(await ana.PutAsJsonAsync($"/odata/ItensNegocio@Kit({itemId})", new { Partes = new[] { k.ParteVermelho, k.ParteTeclado } }), HttpStatusCode.OK);
        var nomes = await NomesDasPartesAsync(ana, url, itemId);
        Assert.Equal(3, nomes.Count);
        Assert.Contains(nomes, n => n.StartsWith("Capa vermelha"));
        Assert.Contains(nomes, n => n.StartsWith("Teclado"));
        Assert.DoesNotContain(nomes, n => n.StartsWith("Capa verde"));
        // Escolha inválida na troca não mexe nas partes.
        await EsperarAsync(await ana.PutAsJsonAsync($"/odata/ItensNegocio@Kit({itemId})", new { Partes = new[] { k.ParteAzul, k.ParteVerde } }), HttpStatusCode.UnprocessableEntity);
        Assert.Equal(3, (await NomesDasPartesAsync(ana, url, itemId)).Count);
    }

    [Fact]
    public async Task Kit_sem_escolha_a_fazer_usa_o_padrao_no_post_comum()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var kit = await NovoProdutoAsync(admin, "Kit simples", 500m);
        var a = await NovoProdutoAsync(admin, "Parte A", 10m);
        var b = await NovoProdutoAsync(admin, "Parte B", 20m);
        await EsperarAsync(await SalvarKitAsync(admin, kit, new
        {
            EhKit = true, Partes = new object[] { new { ProdutoId = a, Quantidade = 1m }, new { ProdutoId = b, Quantidade = 3m, Opcional = true } },
        }), HttpStatusCode.OK);
        var negocio = await NovoNegocioAsync(C.Ana);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var item = await CriarAsync(ana, "/odata/ItensNegocio", new { NegocioId = negocio, ProdutoId = kit });
        var nomes = await NomesDasPartesAsync(ana, $"/odata/ItensNegocio@Partes?negocioId={negocio}", IdDe(item));
        Assert.Single(nomes); // só a obrigatória
    }

    [Fact]
    public async Task Preco_do_kit_pode_ser_a_soma_das_partes_com_lista_de_preco()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var k = await KitEstacaoAsync(admin, somaDasPartes: true);
        var lista = IdDe(await CriarAsync(admin, "/odata/ListasPreco", new { Nome = Unico("Lista kit"), Padrao = true }));
        try
        {
            await CriarAsync(admin, "/odata/ItensListaPreco", new { ListaPrecoId = lista, ProdutoId = k.Monitor, Preco = 250m });
            var negocio = await NovoNegocioAsync(C.Ana);
            using var ana = await ComoAsync(Cenario.EmailAna);
            // 2 × monitor (lista 250) + capa verde (cadastro 20) = 520, não os 1000 do kit
            var item = await CriarAsync(ana, "/odata/ItensNegocio@Kit", new { NegocioId = negocio, ProdutoId = k.Kit, Quantidade = 2, Partes = new[] { k.ParteVerde } });
            Assert.Equal(520m, Prop(item, "PrecoUnitario").GetDecimal());
            Assert.Equal(1040m, Prop(item, "Total").GetDecimal());
            // Trocar as partes refaz o preço: + teclado (50) e capa vermelha (30) = 580.
            var troca = await ana.PutAsJsonAsync($"/odata/ItensNegocio@Kit({IdDe(item)})", new { Partes = new[] { k.ParteVermelho, k.ParteTeclado } });
            await EsperarAsync(troca, HttpStatusCode.OK);
            Assert.Equal(580m, Prop(await LerJsonAsync(troca), "PrecoUnitario").GetDecimal());

            // Na proposta vale a mesma regra.
            var proposta = IdDe(await CriarAsync(admin, "/odata/Propostas", new { Titulo = Unico("Proposta kit"), NegocioId = negocio, ClienteId = C.ClienteA }));
            var itemProposta = await CriarAsync(admin, "/odata/Propostas@ProdutosKit", new { PropostaId = proposta, ProdutoId = k.Kit, Quantidade = 3, Partes = new[] { k.ParteAzul } });
            Assert.Equal(510m, Prop(itemProposta, "PrecoUnitario").GetDecimal()); // 2 × 250 + 10
            Assert.Equal(1530m, Prop(itemProposta, "Total").GetDecimal());
        }
        finally
        {
            await PatchAsync(admin, $"/odata/ListasPreco({lista})", new { Padrao = false });
        }
    }

    [Fact]
    public async Task Proposta_guarda_as_partes_mostra_no_documento_e_copia_na_revisao()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var k = await KitEstacaoAsync(admin);
        var negocio = await NovoNegocioAsync(C.AdminA);
        var proposta = IdDe(await CriarAsync(admin, "/odata/Propostas", new { Titulo = Unico("Proposta kit"), NegocioId = negocio, ClienteId = C.ClienteA }));
        await EsperarAsync(await admin.PostAsync("/odata/Propostas@ProdutosKit", Json(new { PropostaId = proposta, ProdutoId = k.Kit })), HttpStatusCode.UnprocessableEntity);
        var item = await CriarAsync(admin, "/odata/Propostas@ProdutosKit", new { PropostaId = proposta, ProdutoId = k.Kit, Quantidade = 1, Partes = new[] { k.ParteAzul, k.ParteTeclado } });
        var itemId = IdDe(item);
        Assert.Equal(1000m, Prop(item, "PrecoUnitario").GetDecimal());
        var nomes = await NomesDasPartesAsync(admin, $"/odata/Propostas@ProdutosPartes?propostaId={proposta}", itemId);
        Assert.Equal(3, nomes.Count);

        await EsperarAsync(await admin.PutAsJsonAsync($"/odata/Propostas@ProdutosKit({itemId})", new { Partes = new[] { k.ParteVerde } }), HttpStatusCode.OK);
        Assert.Equal(2, (await NomesDasPartesAsync(admin, $"/odata/Propostas@ProdutosPartes?propostaId={proposta}", itemId)).Count);
        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({proposta})/Recalcular", null), HttpStatusCode.OK);

        // Documento: o nome do item inclui as partes, e $item.Partes traz só a lista.
        var modelo = IdDe(await CriarAsync(admin, "/odata/ModelosDocumento", new { Nome = Unico("Modelo kit"), EntidadeAlvo = "Proposta", MargemSuperior = 20, MargemInferior = 10, MargemLateral = 12 }));
        await CriarAsync(admin, "/odata/SecoesModelo", new
        {
            ModeloDocumentoId = modelo, Nome = "Itens", Ordem = 1,
            ConteudoHtml = "<table><tbody><tr data-each=\"itens\"><td>$item.ProdutoNome</td><td>[$item.Partes]</td></tr></tbody></table>",
        });
        var resp = await admin.PostAsJsonAsync($"/odata/Propostas({proposta})/RenderizarDocumento", new { modeloId = modelo });
        await EsperarAsync(resp, HttpStatusCode.OK);
        var html = Prop(await LerJsonAsync(resp), "Html").GetString()!;
        Assert.Contains("inclui:", html);
        Assert.Contains("Monitor", html);
        Assert.Contains("Capa verde", html);

        // Visão pública traz as partes do item.
        var compartilhar = await admin.PostAsync($"/odata/Propostas({proposta})/Compartilhar", null);
        await EsperarAsync(compartilhar, HttpStatusCode.OK);
        var chave = (await LerJsonAsync(compartilhar)).GetProperty("chave").GetString()!;
        using var anonimo = Api.ClienteAnonimo();
        var publico = await LerJsonAsync(await anonimo.GetAsync($"/api/publico/propostas/{chave}"));
        var partes = Prop(Prop(publico, "Itens")[0], "Partes").EnumerateArray().Select(x => x.GetString()).ToList();
        Assert.Equal(2, partes.Count);
        Assert.Contains(partes, p => p!.Contains("Capa verde"));
    }

    [Fact]
    public async Task Kit_que_contem_a_si_mesmo_direta_ou_indiretamente_e_recusado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var a = await NovoProdutoAsync(admin, "Kit A", 10m);
        var b = await NovoProdutoAsync(admin, "Kit B", 10m);
        var c = await NovoProdutoAsync(admin, "Kit C", 10m);
        var folha = await NovoProdutoAsync(admin, "Folha", 1m);
        // Direto
        Assert.Contains("si mesmo", await EsperarAsync(await SalvarKitAsync(admin, a, new { EhKit = true, Partes = new[] { new { ProdutoId = a, Quantidade = 1m } } }), HttpStatusCode.UnprocessableEntity));
        // A → B → C, depois C → A
        await EsperarAsync(await SalvarKitAsync(admin, a, new { EhKit = true, Partes = new[] { new { ProdutoId = b, Quantidade = 1m } } }), HttpStatusCode.OK);
        await EsperarAsync(await SalvarKitAsync(admin, b, new { EhKit = true, Partes = new[] { new { ProdutoId = c, Quantidade = 1m } } }), HttpStatusCode.OK);
        await EsperarAsync(await SalvarKitAsync(admin, c, new { EhKit = true, Partes = new[] { new { ProdutoId = a, Quantidade = 1m } } }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await SalvarKitAsync(admin, b, new { EhKit = true, Partes = new[] { new { ProdutoId = a, Quantidade = 1m } } }), HttpStatusCode.UnprocessableEntity);
        // C pode conter outro produto sem ciclo.
        await EsperarAsync(await SalvarKitAsync(admin, c, new { EhKit = true, Partes = new[] { new { ProdutoId = folha, Quantidade = 1m } } }), HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("sem partes")]
    [InlineData("quantidade zero")]
    [InlineData("apenas um com uma parte")]
    [InlineData("grupo inexistente")]
    [InlineData("parte repetida")]
    public async Task Estrutura_invalida_do_kit_da_422(string caso)
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var kit = await NovoProdutoAsync(admin, "Kit inválido", 10m);
        var p1 = await NovoProdutoAsync(admin, "P1", 1m);
        object corpo = caso switch
        {
            "sem partes" => new { EhKit = true, Partes = Array.Empty<object>() },
            "quantidade zero" => new { EhKit = true, Partes = new[] { new { ProdutoId = p1, Quantidade = 0m } } },
            "apenas um com uma parte" => new
            {
                EhKit = true, Grupos = new[] { new { Chave = "g", Nome = "G", ApenasUm = true } },
                Partes = new[] { new { Grupo = "g", ProdutoId = p1, Quantidade = 1m } },
            },
            "grupo inexistente" => new { EhKit = true, Partes = new[] { new { Grupo = "nada", ProdutoId = p1, Quantidade = 1m } } },
            _ => new { EhKit = true, Partes = new[] { new { ProdutoId = p1, Quantidade = 1m }, new { ProdutoId = p1, Quantidade = 2m } } },
        };
        await EsperarAsync(await SalvarKitAsync(admin, kit, corpo), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Vendedor_nao_edita_a_estrutura_do_kit()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var kit = await NovoProdutoAsync(admin, "Kit protegido", 10m);
        var p1 = await NovoProdutoAsync(admin, "P1", 1m);
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await SalvarKitAsync(ana, kit, new { EhKit = true, Partes = new[] { new { ProdutoId = p1, Quantidade = 1m } } }), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Item_que_nao_e_kit_recusa_escolha_de_partes()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var comum = await NovoProdutoAsync(admin, "Comum", 10m);
        var negocio = await NovoNegocioAsync(C.Ana);
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.PostAsync("/odata/ItensNegocio@Kit", Json(new { NegocioId = negocio, ProdutoId = comum })), HttpStatusCode.UnprocessableEntity);
        var item = await CriarAsync(ana, "/odata/ItensNegocio", new { NegocioId = negocio, ProdutoId = comum });
        await EsperarAsync(await ana.PutAsJsonAsync($"/odata/ItensNegocio@Kit({IdDe(item)})", new { Partes = Array.Empty<long>() }), HttpStatusCode.UnprocessableEntity);
    }
}
