using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Aceite do cliente (COM-REL): painéis e gráficos de relatório. Privado por padrão, compartilhado só para consulta,
/// regras de nome e de gráfico, ordem dos gráficos e dados que respeitam o que o usuário pode ver.
/// Gil (gestor) cria painéis; Ana (vendedora) só consulta.
/// </summary>
public class AceiteRelatoriosTests(ApiFixture api) : TesteApi(api)
{
    private static async Task<long> CriarPainelAsync(HttpClient http, string nome, bool compartilhado = false)
    {
        var resp = await http.PostAsJsonAsync("/api/relatorios/paineis", new { nome, descricao = "Painel de aceite", compartilhado });
        await EsperarAsync(resp, HttpStatusCode.OK);
        return Prop(await LerJsonAsync(resp), "id").GetInt64();
    }

    private static object Grafico(string titulo, int largura = 2, string tipo = "Barras")
        => new { titulo, tipo, largura, entidade = "Negocio", agregacao = "Contagem", campoAgrupamento = "Etapa" };

    private static async Task<List<long>> IdsDosPaineisAsync(HttpClient http)
    {
        var resp = await http.GetAsync("/api/relatorios/paineis");
        await EsperarAsync(resp, HttpStatusCode.OK);
        return [.. (await LerJsonAsync(resp)).EnumerateArray().Select(p => Prop(p, "id").GetInt64())];
    }

    [Fact]
    public async Task Painel_nasce_privado_e_so_o_criador_e_o_administrador_enxergam()
    {
        using var gil = await ComoAsync(Cenario.EmailGil);
        var id = await CriarPainelAsync(gil, Unico("Painel privado"));

        using var ana = await ComoAsync(Cenario.EmailAna);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        Assert.Contains(id, await IdsDosPaineisAsync(gil));
        Assert.Contains(id, await IdsDosPaineisAsync(admin));
        Assert.DoesNotContain(id, await IdsDosPaineisAsync(ana));
        await EsperarAsync(await ana.GetAsync($"/api/relatorios/paineis/{id}"), HttpStatusCode.NotFound);
        await EsperarAsync(await admin.GetAsync($"/api/relatorios/paineis/{id}"), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Painel_compartilhado_aparece_para_todos_so_para_consulta()
    {
        using var gil = await ComoAsync(Cenario.EmailGil);
        var id = await CriarPainelAsync(gil, Unico("Painel da equipe"));
        var grafico = await gil.PostAsJsonAsync($"/api/relatorios/paineis/{id}/graficos", Grafico("Negócios por etapa"));
        await EsperarAsync(grafico, HttpStatusCode.OK);
        await EsperarAsync(await gil.PutAsJsonAsync($"/api/relatorios/paineis/{id}", new { compartilhado = true }), HttpStatusCode.OK);

        using var ana = await ComoAsync(Cenario.EmailAna);
        Assert.Contains(id, await IdsDosPaineisAsync(ana));
        var painel = await LerJsonAsync(await ana.GetAsync($"/api/relatorios/paineis/{id}"));
        Assert.False(Prop(painel, "podeEditar").GetBoolean());
        Assert.Equal(1, Prop(painel, "graficos").GetArrayLength());

        // Consulta sim; alterar, excluir ou criar gráfico não.
        await EsperarAsync(await ana.PutAsJsonAsync($"/api/relatorios/paineis/{id}", new { nome = "Renomeado pela Ana" }), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.DeleteAsync($"/api/relatorios/paineis/{id}"), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.PostAsJsonAsync($"/api/relatorios/paineis/{id}/graficos", Grafico("Da Ana")), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.PostAsJsonAsync("/api/relatorios/paineis", new { nome = Unico("Painel da Ana") }), HttpStatusCode.Forbidden);

        // O administrador altera o painel de outro usuário.
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var comoAdmin = await LerJsonAsync(await admin.GetAsync($"/api/relatorios/paineis/{id}"));
        Assert.True(Prop(comoAdmin, "podeEditar").GetBoolean());
        await EsperarAsync(await admin.PutAsJsonAsync($"/api/relatorios/paineis/{id}", new { nome = Unico("Renomeado pelo admin") }), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Voltar_a_privado_tira_o_painel_da_vendedora()
    {
        using var gil = await ComoAsync(Cenario.EmailGil);
        var id = await CriarPainelAsync(gil, Unico("Painel que volta"), compartilhado: true);
        using var ana = await ComoAsync(Cenario.EmailAna);
        Assert.Contains(id, await IdsDosPaineisAsync(ana));

        await EsperarAsync(await gil.PutAsJsonAsync($"/api/relatorios/paineis/{id}", new { compartilhado = false }), HttpStatusCode.OK);

        Assert.DoesNotContain(id, await IdsDosPaineisAsync(ana));
    }

    [Fact]
    public async Task Painel_e_grafico_recusam_dados_invalidos()
    {
        using var gil = await ComoAsync(Cenario.EmailGil);
        Assert.Contains("nome do painel", await EsperarAsync(await gil.PostAsJsonAsync("/api/relatorios/paineis", new { nome = "  " }), HttpStatusCode.UnprocessableEntity));
        Assert.Contains("200 caracteres", await EsperarAsync(await gil.PostAsJsonAsync("/api/relatorios/paineis", new { nome = new string('x', 201) }), HttpStatusCode.UnprocessableEntity));

        var id = await CriarPainelAsync(gil, Unico("Painel de regras"));
        Assert.Contains("título do gráfico", await EsperarAsync(await gil.PostAsJsonAsync($"/api/relatorios/paineis/{id}/graficos", Grafico("")), HttpStatusCode.UnprocessableEntity));
        Assert.Contains("largura", await EsperarAsync(await gil.PostAsJsonAsync($"/api/relatorios/paineis/{id}/graficos", Grafico("Largo", largura: 5)), HttpStatusCode.UnprocessableEntity));
        Assert.Contains("inválido", await EsperarAsync(await gil.PostAsJsonAsync($"/api/relatorios/paineis/{id}/graficos", Grafico("Tipo ruim", tipo: "Radar3D")), HttpStatusCode.UnprocessableEntity));
        await EsperarAsync(await gil.PostAsJsonAsync("/api/relatorios/paineis/999999999/graficos", Grafico("Sem painel")), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Reordenar_troca_a_ordem_e_excluir_o_painel_leva_os_graficos()
    {
        using var gil = await ComoAsync(Cenario.EmailGil);
        var id = await CriarPainelAsync(gil, Unico("Painel de ordem"));
        long g1 = Prop(await LerJsonAsync(await gil.PostAsJsonAsync($"/api/relatorios/paineis/{id}/graficos", Grafico("Primeiro"))), "id").GetInt64();
        long g2 = Prop(await LerJsonAsync(await gil.PostAsJsonAsync($"/api/relatorios/paineis/{id}/graficos", Grafico("Segundo"))), "id").GetInt64();

        await EsperarAsync(await gil.PostAsJsonAsync($"/api/relatorios/paineis/{id}/graficos/reordenar", new { ids = new[] { g2, g1 } }), HttpStatusCode.NoContent);

        var painel = await LerJsonAsync(await gil.GetAsync($"/api/relatorios/paineis/{id}"));
        Assert.Equal([g2, g1], Prop(painel, "graficos").EnumerateArray().Select(g => Prop(g, "id").GetInt64()).ToArray());

        await EsperarAsync(await gil.DeleteAsync($"/api/relatorios/graficos/{g1}"), HttpStatusCode.NoContent);
        await EsperarAsync(await gil.DeleteAsync($"/api/relatorios/paineis/{id}"), HttpStatusCode.NoContent);
        await EsperarAsync(await gil.GetAsync($"/api/relatorios/paineis/{id}"), HttpStatusCode.NotFound);
        // A exclusão é lógica: os gráficos continuam no banco, inativos, e saem de todas as consultas.
        var ativos = await Api.NoBancoAsync(C.EmpresaA, db => db.GraficosRelatorio.CountAsync(g => g.PainelRelatorioId == id));
        var guardados = await Api.NoBancoAsync(C.EmpresaA, db => db.GraficosRelatorio.IgnoreQueryFilters().CountAsync(g => g.PainelRelatorioId == id && !g.Ativo));
        Assert.Equal(0, ativos);
        Assert.Equal(2, guardados);
    }

    [Fact]
    public async Task Dados_do_grafico_batem_com_os_negocios_e_respeitam_o_que_cada_usuario_ve()
    {
        var (funil, etapa) = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var f = new Funil { EmpresaId = C.EmpresaA, Nome = Unico("Funil relatório"), Ordem = 81 };
            db.Funis.Add(f);
            await db.SaveChangesAsync();
            var e = new EtapaFunil { EmpresaId = C.EmpresaA, FunilId = f.Id, Nome = "Etapa do relatório", Ordem = 1 };
            db.EtapasFunil.Add(e);
            await db.SaveChangesAsync();
            return (f.Id, e.Id);
        });
        await NovoNegocioAsync(C.Ana, 100m, funilId: funil, ajuste: n => n.EtapaId = etapa);
        await NovoNegocioAsync(C.Caio, 200m, funilId: funil, ajuste: n => n.EtapaId = etapa);
        await NovoNegocioAsync(C.Caio, 300m, funilId: funil, ajuste: n => n.EtapaId = etapa);

        var consulta = new
        {
            entidade = "Negocio", agregacao = "Contagem", campoAgrupamento = "Etapa",
            filtros = new[] { new { campo = "Funil", operador = "eq", valor = funil.ToString() } },
        };
        async Task<decimal> TotalAsync(HttpClient http)
        {
            var resp = await http.PostAsJsonAsync("/api/relatorios/dados", consulta);
            await EsperarAsync(resp, HttpStatusCode.OK);
            var ponto = Assert.Single(Prop((await LerJsonAsync(resp)).GetProperty("series")[0], "pontos").EnumerateArray());
            Assert.EndsWith("Etapa do relatório", Prop(ponto, "rotulo").GetString());   // o rótulo traz "Funil › Etapa"
            return Prop(ponto, "valor").GetDecimal();
        }

        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        Assert.Equal(3m, await TotalAsync(admin));   // o administrador vê os três
        Assert.Equal(1m, await TotalAsync(ana));     // a vendedora vê só o dela
    }
}
