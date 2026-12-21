using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Propostas, fase P3: documento gerado do modelo, gravado na proposta e mostrado no link público.</summary>
public class PropostasDocumentoTests(ApiFixture api) : TesteApi(api)
{
    private const string Corpo = """
        <h1><field path="$proposta.Titulo">T</field></h1>
        <p>Cliente: $cliente.Nome — total $proposta.Valor (<field path="$proposta.Valor" format="extenso"></field>)</p>
        <table><tbody><tr data-each="itens"><td>$item.ProdutoNome</td><td>$item.Total</td></tr></tbody></table>
        <p data-if="$proposta.Desconto > 0">Desconto especial</p>
        <p>$proposta.CampoQueNaoExiste</p>
        """;

    private static async Task<long> ModeloAsync(HttpClient admin)
    {
        var modelo = IdDe(await CriarAsync(admin, "/odata/ModelosDocumento", new
        {
            Nome = Unico("Modelo P3"), EntidadeAlvo = "Proposta", CabecalhoHtml = "<p>Proposta $proposta.Codigo</p>", RodapeHtml = "<p>$empresa.Nome</p>",
            MargemSuperior = 20, MargemInferior = 10, MargemLateral = 12,
        }));
        await CriarAsync(admin, "/odata/SecoesModelo", new { ModeloDocumentoId = modelo, Nome = "Proposta", Ordem = 1, ConteudoHtml = Corpo });
        return modelo;
    }

    private async Task<long> PropostaAsync(HttpClient admin, string titulo)
    {
        var negocio = await NovoNegocioAsync(C.AdminA);
        var id = IdDe(await CriarAsync(admin, "/odata/Propostas", new { Titulo = titulo, NegocioId = negocio, ClienteId = C.ClienteA }));
        await CriarAsync(admin, "/odata/Propostas@Produtos", new { PropostaId = id, ProdutoNome = "Licença anual", Quantidade = 2, PrecoUnitario = 600m });
        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({id})/Recalcular", null), HttpStatusCode.OK);
        return id;
    }

    private Task<Proposta> LerAsync(long id)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Propostas.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Id == id));

    private static async Task<JsonElement> DocumentoAsync(HttpClient http, long id, string acao, object corpo, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        var resp = await http.PostAsJsonAsync($"/odata/Propostas({id})/{acao}", corpo);
        await EsperarAsync(resp, esperado);
        return esperado == HttpStatusCode.OK ? await LerJsonAsync(resp) : default;
    }

    private async Task<string> PublicoAsync(string chave)
    {
        using var anonimo = Api.ClienteAnonimo();
        var resp = await anonimo.GetAsync($"/api/publico/propostas/{chave}");
        await EsperarAsync(resp, HttpStatusCode.OK);
        return Prop(await LerJsonAsync(resp), "DocumentoHtml").GetString() ?? "";
    }

    [Fact]
    public async Task Previa_preenche_campos_avisa_e_nao_grava_e_gerar_grava_na_proposta()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var modelo = await ModeloAsync(admin);
        var titulo = Unico("Implantação");
        var id = await PropostaAsync(admin, titulo);
        var clienteNome = await Api.NoBancoAsync(C.EmpresaA, db => db.Clientes.Where(c => c.Id == C.ClienteA).Select(c => c.Nome).SingleAsync());
        var codigo = CodigoProposta.De(await LerAsync(id));

        var previa = await DocumentoAsync(admin, id, "RenderizarDocumento", new { modeloId = modelo });
        var html = Prop(previa, "Html").GetString()!;
        Assert.Contains($"<h1>{titulo}</h1>", html);
        Assert.Contains($"Cliente: {System.Net.WebUtility.HtmlEncode(clienteNome)}", html);
        Assert.Contains("total R$ 1.200,00 (mil e duzentos reais)", html);
        Assert.Contains("<td>Licença anual</td><td>R$ 1.200,00</td>", html);
        Assert.DoesNotContain("Desconto especial", html);
        Assert.DoesNotContain("<script", html);
        Assert.Contains($"Proposta {codigo}", html);
        Assert.Contains("margin: 20mm 12mm 10mm 12mm", html);
        Assert.Contains(Prop(previa, "Avisos").EnumerateArray(), a => a.GetString()!.Contains("CampoQueNaoExiste"));
        Assert.Null((await LerAsync(id)).DocumentoGeradoEm);

        var gerado = await DocumentoAsync(admin, id, "GerarDocumento", new { modeloId = modelo });
        Assert.False(Prop(gerado, "Desatualizado").GetBoolean());
        var p = await LerAsync(id);
        Assert.NotNull(p.DocumentoGeradoEm);
        Assert.Equal(modelo, p.ModeloDocumentoId);
        Assert.Contains("Licença anual", p.CodigoFontePreview);

        // O documento não muda por PATCH.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({id})", new { CodigoFontePreview = "<p>trocado</p>", Observacoes = "ok" }), HttpStatusCode.OK);
        Assert.Contains("Licença anual", (await LerAsync(id)).CodigoFontePreview);
    }

    [Fact]
    public async Task Link_mostra_o_documento_atual_ate_o_cliente_responder()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var modelo = await ModeloAsync(admin);
        var id = await PropostaAsync(admin, Unico("Proposta do link"));
        await DocumentoAsync(admin, id, "GerarDocumento", new { modeloId = modelo });

        // Mudou depois de gerar: aparece como desatualizado; compartilhar gera de novo.
        await CriarAsync(admin, "/odata/Propostas@Produtos", new { PropostaId = id, ProdutoNome = "Treinamento", Quantidade = 1, PrecoUnitario = 300m });
        Assert.True(Prop(await DocumentoAsync(admin, id, "RenderizarDocumento", new { salvo = true }), "Desatualizado").GetBoolean());
        var resp = await admin.PostAsync($"/odata/Propostas({id})/Compartilhar", null);
        await EsperarAsync(resp, HttpStatusCode.OK);
        var chave = Prop(await LerJsonAsync(resp), "Chave").GetString()!;
        var publico = await PublicoAsync(chave);
        Assert.Contains("Treinamento", publico);
        Assert.Contains("Licença anual", publico);
        Assert.False(Prop(await DocumentoAsync(admin, id, "RenderizarDocumento", new { salvo = true }), "Desatualizado").GetBoolean());

        // Depois do aceite o documento aceito fica: não gera de novo nem ao compartilhar.
        using (var anonimo = Api.ClienteAnonimo())
            await EsperarAsync(await anonimo.PostAsJsonAsync($"/api/publico/propostas/{chave}/aceitar", new { nome = "Fulano" }), HttpStatusCode.OK);
        await CriarAsync(admin, "/odata/Propostas@Produtos", new { PropostaId = id, ProdutoNome = "Item depois do aceite", Quantidade = 1, PrecoUnitario = 1m });
        await DocumentoAsync(admin, id, "GerarDocumento", new { modeloId = modelo }, HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({id})/Compartilhar", null), HttpStatusCode.OK);
        Assert.DoesNotContain("Item depois do aceite", await PublicoAsync(chave));
    }

    [Fact]
    public async Task Compartilhar_sem_documento_gera_com_o_modelo_da_proposta()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var modelo = await ModeloAsync(admin);
        var negocio = await NovoNegocioAsync(C.AdminA);
        var id = IdDe(await CriarAsync(admin, "/odata/Propostas", new { Titulo = Unico("Com modelo"), NegocioId = negocio, ClienteId = C.ClienteA, ModeloDocumentoId = modelo }));
        var resp = await admin.PostAsync($"/odata/Propostas({id})/Compartilhar", null);
        await EsperarAsync(resp, HttpStatusCode.OK);
        var publico = await PublicoAsync(Prop(await LerJsonAsync(resp), "Chave").GetString()!);
        Assert.Contains("<h1>Com modelo", publico);
        Assert.NotNull((await LerAsync(id)).DocumentoGeradoEm);
    }

    [Fact]
    public async Task Todo_campo_do_catalogo_do_editor_e_preenchido_pelo_documento()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var campo = IdDe(await CriarAsync(admin, "/odata/Campos", new { Nome = Unico("Garantia estendida"), Tipo = "Texto", EntidadeAlvo = "Proposta" }));
        var catalogo = (await LerJsonAsync(await ana.GetAsync("/api/campos-documento"))).EnumerateArray().ToList();
        var caminhos = catalogo.SelectMany(g => g.GetProperty("campos").EnumerateArray()
            .Select(c => (Repeticao: g.GetProperty("repeticao").GetString(), Caminho: c.GetProperty("caminho").GetString()!))).ToList();
        Assert.Contains(caminhos, c => c.Caminho == "$proposta.Valor");
        var apelido = await Api.NoBancoAsync(C.EmpresaA, db => db.Campos.Where(c => c.Id == campo).Select(c => c.Chave).SingleAsync());
        Assert.Contains(caminhos, c => c.Caminho.StartsWith("$proposta.") && apelido.EndsWith(c.Caminho["$proposta.".Length..]));

        // Um modelo com todos os campos, cada um no lugar certo (itens, blocos e parcelas dentro da repetição).
        var html = new System.Text.StringBuilder();
        foreach (var grupo in caminhos.GroupBy(c => c.Repeticao))
        {
            var campos = string.Concat(grupo.Select(c => $"<span><field path=\"{c.Caminho}\"></field></span>"));
            html.Append(grupo.Key is null ? $"<p>{campos}</p>" : $"<div data-each=\"{grupo.Key}\">{campos}</div>");
        }
        var modelo = IdDe(await CriarAsync(admin, "/odata/ModelosDocumento", new { Nome = Unico("Modelo catálogo"), EntidadeAlvo = "Proposta" }));
        await CriarAsync(admin, "/odata/SecoesModelo", new { ModeloDocumentoId = modelo, Nome = "Tudo", Ordem = 1, ConteudoHtml = html.ToString() });
        var id = await PropostaAsync(admin, Unico("Proposta catálogo"));
        await CriarAsync(admin, "/odata/Propostas@Parcelas", new { PropostaId = id, Numero = 1, Valor = 1200m });

        var previa = await DocumentoAsync(admin, id, "RenderizarDocumento", new { modeloId = modelo });
        Assert.Empty(Prop(previa, "Avisos").EnumerateArray().Select(a => a.GetString()));
    }

    [Fact]
    public async Task Revisao_antiga_nao_gera_documento_mas_mostra_o_salvo()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var modelo = await ModeloAsync(admin);
        var id = await PropostaAsync(admin, Unico("Proposta revisada"));
        await DocumentoAsync(admin, id, "GerarDocumento", new { modeloId = modelo });
        var revisao = await admin.PostAsync($"/odata/Propostas({id})/Revisar", null);
        await EsperarAsync(revisao, HttpStatusCode.Created);

        await DocumentoAsync(admin, id, "GerarDocumento", new { modeloId = modelo }, HttpStatusCode.UnprocessableEntity);
        var salvo = await DocumentoAsync(admin, id, "RenderizarDocumento", new { salvo = true });
        Assert.Contains("Licença anual", Prop(salvo, "Html").GetString());

        // A nova revisão começa com o documento da anterior, marcado como desatualizado (tem outro código).
        var nova = IdDe(await LerJsonAsync(revisao));
        Assert.True(Prop(await DocumentoAsync(admin, nova, "RenderizarDocumento", new { salvo = true }), "Desatualizado").GetBoolean());
    }
}
