using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Roteiro de aceite (PRO-xx), lacunas de propostas: pedido só de proposta aprovada ou aceita (e nunca de documento),
/// proposta sem negócio, moeda no documento, modelos só para quem administra e limite do corpo do webhook.
/// </summary>
public class AceitePropostasTests(ApiFixture api) : TesteApi(api)
{
    private Task<Proposta> LerAsync(long id)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Propostas.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Id == id));

    private async Task<long> NovaAsync(HttpClient http, object? extra = null)
    {
        var corpo = new Dictionary<string, object?>
        {
            ["Titulo"] = Unico("Proposta aceite"), ["NegocioId"] = await NovoNegocioAsync(C.AdminA), ["ClienteId"] = C.ClienteA,
            ["DataExpiracao"] = DateTime.UtcNow.AddDays(30).ToString("O"),
        };
        if (extra is not null) foreach (var p in extra.GetType().GetProperties()) corpo[p.Name] = p.GetValue(extra);
        var id = IdDe(await CriarAsync(http, "/odata/Propostas", corpo));
        await CriarAsync(http, "/odata/Propostas@Produtos", new { PropostaId = id, ProdutoNome = "Serviço", Quantidade = 2, PrecoUnitario = 250m });
        return id;
    }

    private static Task<HttpResponseMessage> GerarPedidoAsync(HttpClient http, long proposta)
        => http.PostAsJsonAsync("/api/pedidos/de-proposta", new { propostaId = proposta });

    [Fact]
    public async Task Pedido_so_sai_de_proposta_aprovada_ou_aceita_uma_vez_e_nunca_de_documento()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        var aguardando = await NovaAsync(admin);
        var recusado = await EsperarAsync(await GerarPedidoAsync(admin, aguardando), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Só uma proposta aprovada ou aceita pelo cliente", recusado);

        // Aceita pelo cliente no link: libera o pedido, uma vez só.
        var resp = await admin.PostAsync($"/odata/Propostas({aguardando})/Compartilhar", null);
        await EsperarAsync(resp, HttpStatusCode.OK);
        var chave = Prop(await LerJsonAsync(resp), "Chave").GetString()!;
        using var anonimo = Api.ClienteAnonimo();
        await EsperarAsync(await anonimo.PostAsJsonAsync($"/api/publico/propostas/{chave}/aceitar", new { nome = "Cliente Aceite", email = "aceite@cliente.teste" }), HttpStatusCode.OK);
        await EsperarAsync(await GerarPedidoAsync(admin, aguardando), HttpStatusCode.OK);
        var repetido = await EsperarAsync(await GerarPedidoAsync(admin, aguardando), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("já gerou um pedido", repetido);

        // Documento (contrato, termo) não gera pedido, mesmo aprovado.
        var documento = await NovaAsync(admin, new { Tipo = "Documento" });
        await EsperarAsync(await admin.PostAsJsonAsync($"/odata/Propostas({documento})/Aprovar", new { }), HttpStatusCode.NoContent);
        Assert.Equal(StatusAprovacaoProposta.Aprovada, (await LerAsync(documento)).StatusAprovacao);
        var barrado = await EsperarAsync(await GerarPedidoAsync(admin, documento), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("documento não gera pedido", barrado);
    }

    [Fact]
    public async Task Proposta_pode_nascer_sem_negocio_e_ganha_codigo_e_cliente()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var criada = await CriarAsync(admin, "/odata/Propostas", new { Titulo = Unico("Sem negócio"), ClienteId = C.ClienteA });
        var p = await LerAsync(IdDe(criada));
        Assert.Null(p.NegocioId);
        Assert.Equal(C.ClienteA, p.ClienteId);
        Assert.Equal(1, p.Revisao);
        Assert.Matches(@"^PRO-\d+-1$", CodigoProposta.De(p));
        Assert.Equal(TipoProposta.Proposta, p.Tipo);
    }

    [Fact]
    public async Task Documento_gerado_usa_o_simbolo_da_moeda_da_proposta()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var modelo = IdDe(await CriarAsync(admin, "/odata/ModelosDocumento", new { Nome = Unico("Modelo moeda"), EntidadeAlvo = "Proposta" }));
        await CriarAsync(admin, "/odata/SecoesModelo", new { ModeloDocumentoId = modelo, Nome = "Total", Ordem = 1, ConteudoHtml = "<p>Total: $proposta.Valor</p>" });
        var simbolo = await Api.NoBancoAsync(C.EmpresaA, db => db.Moedas.IgnoreQueryFilters().Where(m => m.Id == C.MoedaUsd).Select(m => m.Simbolo).SingleAsync());

        var id = await NovaAsync(admin, new { MoedaId = C.MoedaUsd, ModeloDocumentoId = modelo });
        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({id})/Recalcular", null), HttpStatusCode.OK);
        var resp = await admin.PostAsJsonAsync($"/odata/Propostas({id})/RenderizarDocumento", new { modeloId = modelo });
        await EsperarAsync(resp, HttpStatusCode.OK);
        var html = Prop(await LerJsonAsync(resp), "Html").GetString()!;
        Assert.Contains(simbolo, html);
        Assert.Contains("500,00", html);
    }

    [Fact]
    public async Task Vendedor_nao_cria_modelo_de_documento_nem_muda_a_numeracao()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        var modelo = await ana.PostAsJsonAsync("/api/modelos-documento", new { nome = Unico("Modelo do vendedor"), entidadeAlvo = "Proposta" });
        Assert.Equal(HttpStatusCode.Forbidden, modelo.StatusCode);
        var numeracao = await ana.PutAsJsonAsync("/api/numeracao-propostas", new { });
        Assert.Equal(HttpStatusCode.Forbidden, numeracao.StatusCode);
    }

    [Fact]
    public async Task Webhook_de_assinatura_recusa_corpo_acima_de_256_KB()
    {
        using var anonimo = Api.ClienteAnonimo();
        var grande = new ByteArrayContent(Encoding.UTF8.GetBytes(new string('x', 300 * 1024)));
        grande.Headers.ContentType = new("application/json");
        var resp = await anonimo.PostAsync("/api/publico/assinatura/clicksign", grande);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, resp.StatusCode);
        Assert.Contains("Corpo grande demais", await resp.Content.ReadAsStringAsync());
    }
}
