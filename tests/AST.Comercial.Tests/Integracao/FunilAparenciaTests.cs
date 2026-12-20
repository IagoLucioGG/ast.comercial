using System.Net;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Aparência e textos do funil: nome da unidade, ícone, cor e botões de ganhar e perder.</summary>
public class FunilAparenciaTests(ApiFixture api) : TesteApi(api)
{
    [Fact]
    public async Task Funil_novo_nasce_sem_aparencia_propria()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = IdDe(await CriarAsync(admin, "/odata/Funis", new { Nome = Unico("Padrão"), Ordem = 40 }));
        var f = await Api.NoBancoAsync(C.EmpresaA, db => db.Funis.AsNoTracking().SingleAsync(x => x.Id == id));
        Assert.Null(f.NomeSingular);
        Assert.Null(f.NomePlural);
        Assert.False(f.UnidadeFeminina);
        Assert.Null(f.Icone);
        Assert.Null(f.Cor);
        Assert.Null(f.TextoGanhar);
        Assert.Null(f.TextoPerder);
        Assert.Null(f.CorGanhar);
        Assert.Null(f.CorPerder);
    }

    [Fact]
    public async Task Grava_e_devolve_a_aparencia_do_funil_normalizada()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = IdDe(await CriarAsync(admin, "/odata/Funis", new
        {
            Nome = Unico("Oportunidades"), Ordem = 41,
            NomeSingular = "  Oportunidade ", NomePlural = "Oportunidades", UnidadeFeminina = true,
            Icone = "mdi-target", Cor = "#3b82f6",
            TextoGanhar = "Fechar", TextoPerder = "Cancelar", CorGanhar = "#0a7d4b", CorPerder = "#B91C1C",
        }));

        var lido = (await ListaAsync(admin, $"/odata/Funis?$filter=Id eq {id}")).Single();
        Assert.Equal("Oportunidade", Prop(lido, "NomeSingular").GetString());
        Assert.Equal("Oportunidades", Prop(lido, "NomePlural").GetString());
        Assert.True(Prop(lido, "UnidadeFeminina").GetBoolean());
        Assert.Equal("mdi-target", Prop(lido, "Icone").GetString());
        Assert.Equal("#3B82F6", Prop(lido, "Cor").GetString());
        Assert.Equal("Fechar", Prop(lido, "TextoGanhar").GetString());
        Assert.Equal("Cancelar", Prop(lido, "TextoPerder").GetString());
        Assert.Equal("#0A7D4B", Prop(lido, "CorGanhar").GetString());

        // Texto em branco volta ao padrão.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({id})", new { NomeSingular = " ", NomePlural = "", TextoGanhar = "", Cor = (string?)null, UnidadeFeminina = true }), HttpStatusCode.OK);
        var f = await Api.NoBancoAsync(C.EmpresaA, db => db.Funis.AsNoTracking().SingleAsync(x => x.Id == id));
        Assert.Null(f.NomeSingular);
        Assert.Null(f.NomePlural);
        Assert.False(f.UnidadeFeminina); // sem nome próprio, o gênero volta ao padrão
        Assert.Null(f.TextoGanhar);
        Assert.Null(f.Cor);
        Assert.Equal("Cancelar", f.TextoPerder);
    }

    [Fact]
    public async Task Singular_e_plural_vao_juntos()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await EsperarAsync(await admin.PostAsync("/odata/Funis", Json(new { Nome = Unico("Só singular"), Ordem = 45, NomeSingular = "Projeto" })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsync("/odata/Funis", Json(new { Nome = Unico("Só plural"), Ordem = 46, NomePlural = "Projetos" })), HttpStatusCode.UnprocessableEntity);
        await CriarAsync(admin, "/odata/Funis", new { Nome = Unico("Os dois"), Ordem = 47, NomeSingular = "Projeto", NomePlural = "Projetos" });
    }

    [Theory]
    [InlineData("Cor", "azul")]
    [InlineData("Cor", "#12345")]
    [InlineData("CorGanhar", "#GGGGGG")]
    [InlineData("CorPerder", "red")]
    [InlineData("Icone", "mdi-nao-existe")]
    [InlineData("Icone", "mdi-target mdi-spin")]
    public async Task Recusa_cor_fora_do_formato_e_icone_fora_da_lista(string campo, string valor)
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var corpo = new Dictionary<string, object?> { ["Nome"] = Unico("Inválido"), ["Ordem"] = 42, [campo] = valor };
        await EsperarAsync(await admin.PostAsync("/odata/Funis", Json(corpo)), HttpStatusCode.UnprocessableEntity);

        var id = IdDe(await CriarAsync(admin, "/odata/Funis", new { Nome = Unico("Válido"), Ordem = 43 }));
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({id})", new Dictionary<string, object?> { [campo] = valor }), HttpStatusCode.UnprocessableEntity);
    }

    [Theory]
    [InlineData("NomeSingular", 61)]
    [InlineData("NomePlural", 61)]
    [InlineData("TextoGanhar", 31)]
    [InlineData("TextoPerder", 31)]
    public async Task Recusa_texto_acima_do_tamanho_maximo(string campo, int tamanho)
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = IdDe(await CriarAsync(admin, "/odata/Funis", new { Nome = Unico("Tamanho"), Ordem = 44, NomeSingular = "A", NomePlural = "B" }));
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({id})", new Dictionary<string, object?> { [campo] = new string('x', tamanho) }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({id})", new Dictionary<string, object?> { [campo] = new string('x', tamanho - 1) }), HttpStatusCode.OK);
    }
}
