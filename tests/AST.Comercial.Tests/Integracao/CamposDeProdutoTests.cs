using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
namespace AST.Comercial.Tests.Integracao;

/// <summary>Campos de produto por grupo, referência a produto limitada por grupo e filtro de produto por campo.</summary>
public class CamposDeProdutoTests(ApiFixture api) : TesteApi(api)
{
    private Task<long> NovoGrupoAsync(HttpClient admin)
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var g = new AST.Comercial.Domain.Entidades.GrupoProduto { EmpresaId = C.EmpresaA, Nome = Unico("Grupo") };
            db.GruposProduto.Add(g);
            await db.SaveChangesAsync();
            return g.Id;
        });

    private async Task<long> NovoProdutoAsync(HttpClient admin, long? grupo, string nome = "Produto")
        => IdDe(await CriarAsync(admin, "/odata/Produtos", new { Nome = Unico(nome), Preco = 10m, GrupoProdutoId = grupo }));

    private static async Task<(long Id, string Chave)> NovoCampoAsync(HttpClient admin, object corpo, HttpStatusCode esperado = HttpStatusCode.Created)
    {
        var json = await CriarAsync(admin, "/odata/Campos", corpo, esperado);
        return esperado == HttpStatusCode.Created ? (IdDe(json), Prop(json, "Chave").GetString()!) : (0, "");
    }

    private static Task<HttpResponseMessage> GravarAsync(HttpClient http, string entidade, long registro, long campo, object? valor)
        => http.PutAsJsonAsync($"/api/valores-campo/{entidade}/{registro}", new { valores = new Dictionary<string, object?> { [campo.ToString()] = valor } });

    // ---- 8.4 campos de produto por grupo ----

    [Fact]
    public async Task Campo_por_grupo_so_aparece_e_so_e_exigido_no_grupo_do_produto()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var g1 = await NovoGrupoAsync(admin);
        var g2 = await NovoGrupoAsync(admin);
        var restrito = await NovoCampoAsync(admin, new
        {
            Nome = Unico("Voltagem"), Tipo = "Texto", EntidadeAlvo = "Produto", Visivel = true, Obrigatorio = true, ValeParaGruposProduto = new[] { g1 },
        });
        var livre = await NovoCampoAsync(admin, new { Nome = Unico("Observação"), Tipo = "Texto", EntidadeAlvo = "Produto", Visivel = true });
        var p1 = await NovoProdutoAsync(admin, g1);
        var p2 = await NovoProdutoAsync(admin, g2);
        var semGrupo = await NovoProdutoAsync(admin, null);

        // Exibição: oculto e não exigido fora do grupo.
        var estado1 = Prop(await LerJsonAsync(await admin.GetAsync($"/api/formulas/estado/Produto/{p1}")), restrito.Chave);
        Assert.False(Prop(estado1, "oculto").GetBoolean());
        Assert.True(Prop(estado1, "obrigatorio").GetBoolean());
        foreach (var fora in new[] { p2, semGrupo })
        {
            var estado = Prop(await LerJsonAsync(await admin.GetAsync($"/api/formulas/estado/Produto/{fora}")), restrito.Chave);
            Assert.True(Prop(estado, "oculto").GetBoolean());
            Assert.False(Prop(estado, "obrigatorio").GetBoolean());
        }

        // Obrigatoriedade no servidor: só o produto do grupo é obrigado a preencher.
        Assert.Contains("Voltagem", await EsperarAsync(await GravarAsync(admin, "Produto", p1, livre.Id, "x"), HttpStatusCode.UnprocessableEntity));
        await EsperarAsync(await GravarAsync(admin, "Produto", p2, livre.Id, "x"), HttpStatusCode.NoContent);
        await EsperarAsync(await GravarAsync(admin, "Produto", semGrupo, livre.Id, "x"), HttpStatusCode.NoContent);
        // Valor no campo de outro grupo é recusado; no do grupo certo, aceito.
        Assert.Contains("não vale", await EsperarAsync(await GravarAsync(admin, "Produto", p2, restrito.Id, "220V"), HttpStatusCode.UnprocessableEntity));
        await EsperarAsync(await GravarAsync(admin, "Produto", p1, restrito.Id, "220V"), HttpStatusCode.NoContent);
        await EsperarAsync(await GravarAsync(admin, "Produto", p1, livre.Id, "ok"), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Vale_para_os_grupos_confere_grupo_existente_e_so_vale_em_produto()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await NovoCampoAsync(admin, new { Nome = Unico("Grupo falso"), Tipo = "Texto", EntidadeAlvo = "Produto", ValeParaGruposProduto = new[] { 999999999L } },
            HttpStatusCode.UnprocessableEntity);
        var g = await NovoGrupoAsync(admin);
        // Em outra entidade a opção é ignorada (o campo vale para todos).
        var emNegocio = await NovoCampoAsync(admin, new { Nome = Unico("Em negócio"), Tipo = "Texto", EntidadeAlvo = "Negocio", ValeParaGruposProduto = new[] { g } });
        var json = await LerJsonAsync(await admin.GetAsync($"/odata/Campos({emNegocio.Id})"));
        Assert.Equal(0, Prop(json, "ValeParaGruposProduto").GetArrayLength());
    }

    // ---- 2.21 referência a produto limitada a grupos ----

    [Fact]
    public async Task Referencia_a_produto_limitada_a_grupos_recusa_e_nao_oferece_os_de_fora()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var g1 = await NovoGrupoAsync(admin);
        var g2 = await NovoGrupoAsync(admin);
        var g3 = await NovoGrupoAsync(admin);
        var campo = await NovoCampoAsync(admin, new
        {
            Nome = Unico("Produto principal"), Tipo = "Referencia", EntidadeReferencia = "Produto", EntidadeAlvo = "Negocio", Visivel = true,
            GruposProdutoReferencia = new[] { g1, g2 },
        });
        var p1 = await NovoProdutoAsync(admin, g1, "Dentro 1");
        var p2 = await NovoProdutoAsync(admin, g2, "Dentro 2");
        var p3 = await NovoProdutoAsync(admin, g3, "Fora");
        var p4 = await NovoProdutoAsync(admin, null, "Sem grupo");
        var negocio = await NovoNegocioAsync(C.AdminA);

        await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, campo.Id, p1), HttpStatusCode.NoContent);
        await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, campo.Id, p2), HttpStatusCode.NoContent);
        await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, campo.Id, p3), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, campo.Id, p4), HttpStatusCode.UnprocessableEntity);

        var resp = await admin.PostAsJsonAsync($"/api/valores-campo/Negocio/{negocio}/{campo.Id}/opcoes", new { busca = "" });
        await EsperarAsync(resp, HttpStatusCode.OK);
        var ids = (await LerJsonAsync(resp)).EnumerateArray().Select(x => x.GetProperty("id").GetInt64()).ToHashSet();
        Assert.Contains(p1, ids);
        Assert.Contains(p2, ids);
        Assert.DoesNotContain(p3, ids);
        Assert.DoesNotContain(p4, ids);

        // Grupo inexistente na configuração é recusado; em campo que não aponta para produto a opção é ignorada.
        await NovoCampoAsync(admin, new
        {
            Nome = Unico("Ref falsa"), Tipo = "Referencia", EntidadeReferencia = "Produto", EntidadeAlvo = "Negocio", GruposProdutoReferencia = new[] { 999999999L },
        }, HttpStatusCode.UnprocessableEntity);
        var outra = await NovoCampoAsync(admin, new
        {
            Nome = Unico("Ref cliente"), Tipo = "Referencia", EntidadeReferencia = "Cliente", EntidadeAlvo = "Negocio", GruposProdutoReferencia = new[] { g1 },
        });
        Assert.Equal(0, Prop(await LerJsonAsync(await admin.GetAsync($"/odata/Campos({outra.Id})")), "GruposProdutoReferencia").GetArrayLength());
    }

    // ---- 2.21 campo de produto como filtro ----

    [Fact]
    public async Task Campo_marcado_como_filtro_filtra_a_busca_de_produtos()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var lista = await NovoCampoAsync(admin, new { Nome = Unico("Linha"), Tipo = "Lista", EntidadeAlvo = "Produto", Visivel = true, UsarComoFiltroProduto = true });
        var op1 = IdDe(await CriarAsync(admin, "/odata/Campos@Opcoes", new { CampoId = lista.Id, Rotulo = "Premium", Valor = "premium", Ordem = 1 }));
        var op2 = IdDe(await CriarAsync(admin, "/odata/Campos@Opcoes", new { CampoId = lista.Id, Rotulo = "Básica", Valor = "basica", Ordem = 2 }));
        var sim = await NovoCampoAsync(admin, new { Nome = Unico("Importado"), Tipo = "Booleano", EntidadeAlvo = "Produto", Visivel = true, UsarComoFiltroProduto = true });
        var texto = await NovoCampoAsync(admin, new { Nome = Unico("Marca"), Tipo = "Texto", EntidadeAlvo = "Produto", Visivel = true, UsarComoFiltroProduto = true });
        var semFiltro = await NovoCampoAsync(admin, new { Nome = Unico("Interno"), Tipo = "Texto", EntidadeAlvo = "Produto", Visivel = true });

        var a = await NovoProdutoAsync(admin, null, "A");
        var b = await NovoProdutoAsync(admin, null, "B");
        var c = await NovoProdutoAsync(admin, null, "C");
        await EsperarAsync(await GravarAsync(admin, "Produto", a, lista.Id, op1), HttpStatusCode.NoContent);
        await EsperarAsync(await GravarAsync(admin, "Produto", b, lista.Id, op2), HttpStatusCode.NoContent);
        await EsperarAsync(await GravarAsync(admin, "Produto", a, sim.Id, true), HttpStatusCode.NoContent);
        await EsperarAsync(await GravarAsync(admin, "Produto", c, texto.Id, "Acme Brasil"), HttpStatusCode.NoContent);
        await EsperarAsync(await GravarAsync(admin, "Produto", a, semFiltro.Id, "x"), HttpStatusCode.NoContent);

        async Task<HashSet<long>> BuscarAsync(string campos)
            => (await ListaAsync(admin, $"/odata/Produtos?$select=Id&$filter=Id in ({a},{b},{c}){campos}")).Select(IdDe).ToHashSet();

        Assert.Equal(new HashSet<long> { a }, await BuscarAsync($"&campo={lista.Id}:{op1}"));
        Assert.Equal(new HashSet<long> { b }, await BuscarAsync($"&campo={lista.Id}:{op2}"));
        Assert.Equal(new HashSet<long> { a }, await BuscarAsync($"&campo={sim.Id}:true"));
        Assert.Equal(new HashSet<long> { c }, await BuscarAsync($"&campo={texto.Id}:acme"));
        Assert.Empty(await BuscarAsync($"&campo={lista.Id}:{op1}&campo={texto.Id}:acme")); // todos precisam valer
        Assert.Equal(new HashSet<long> { a, b, c }, await BuscarAsync(""));
        // Campo que não é filtro de produto não filtra (a condição nunca é atendida).
        Assert.Empty(await BuscarAsync($"&campo={semFiltro.Id}:x"));
        await EsperarAsync(await admin.GetAsync($"/odata/Produtos?campo=abc"), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Filtro_de_produto_so_vale_em_campo_de_produto_de_tipo_filtravel()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await NovoCampoAsync(admin, new { Nome = Unico("Anexo filtro"), Tipo = "Anexo", EntidadeAlvo = "Produto", UsarComoFiltroProduto = true }, HttpStatusCode.UnprocessableEntity);
        var emNegocio = await NovoCampoAsync(admin, new { Nome = Unico("Negócio filtro"), Tipo = "Texto", EntidadeAlvo = "Negocio", UsarComoFiltroProduto = true });
        Assert.False(Prop(await LerJsonAsync(await admin.GetAsync($"/odata/Campos({emNegocio.Id})")), "UsarComoFiltroProduto").GetBoolean());
    }
}
