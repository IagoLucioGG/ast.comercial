using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using AST.Comercial.Infrastructure.Pdf;
using Microsoft.Extensions.Configuration;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Propostas, fase P4: PDF do documento com o Chromium (equipe e link público).</summary>
public partial class PropostasPdfTests(ApiFixture api) : TesteApi(api)
{
    /// <summary>Sem Chrome/Edge/Chromium na máquina o teste não tem como rodar.</summary>
    private static bool TemNavegador => GeradorPdf.AcharChromium(new ConfigurationBuilder().Build()) is not null;

    [GeneratedRegex(@"/Type\s*/Page[^s]")]
    private static partial Regex RegexPagina();

    private static int Paginas(byte[] pdf) => RegexPagina().Matches(Encoding.Latin1.GetString(pdf)).Count;

    private async Task<(long Id, string Codigo)> PropostaComModeloAsync(HttpClient admin)
    {
        var modelo = IdDe(await CriarAsync(admin, "/odata/ModelosDocumento", new
        {
            Nome = Unico("Modelo PDF"), EntidadeAlvo = "Proposta", CabecalhoHtml = "<p>$empresa.Nome</p>", RodapeHtml = "<p>$proposta.Codigo</p>",
            QuebraEntreSecoes = true, NumerarPaginas = true,
        }));
        await CriarAsync(admin, "/odata/SecoesModelo", new { ModeloDocumentoId = modelo, Nome = "Capa", Ordem = 1, ConteudoHtml = "<h1>$proposta.Titulo</h1>" });
        await CriarAsync(admin, "/odata/SecoesModelo", new
        {
            ModeloDocumentoId = modelo, Nome = "Itens", Ordem = 2,
            ConteudoHtml = "<table><tbody><tr data-each=\"itens\"><td>$item.ProdutoNome</td><td>$item.Total</td></tr></tbody></table>",
        });
        var negocio = await NovoNegocioAsync(C.AdminA);
        var id = IdDe(await CriarAsync(admin, "/odata/Propostas", new { Titulo = "Proposta em PDF", NegocioId = negocio, ClienteId = C.ClienteA, ModeloDocumentoId = modelo }));
        await CriarAsync(admin, "/odata/Propostas@Produtos", new { PropostaId = id, ProdutoNome = "Licença", Quantidade = 1, PrecoUnitario = 100m });
        var codigo = Prop(await LerJsonAsync(await admin.GetAsync($"/odata/Propostas({id})?$select=Prefixo,Numero")), "Numero").GetInt32();
        return (id, $"PRO-{codigo}-1");
    }

    [Fact]
    public async Task Equipe_baixa_o_pdf_com_uma_pagina_por_secao_e_nome_do_codigo()
    {
        if (!TemNavegador) return;
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (id, codigo) = await PropostaComModeloAsync(admin);

        var resp = await admin.GetAsync($"/odata/Propostas({id})/Pdf");
        await EsperarAsync(resp, HttpStatusCode.OK);
        Assert.Equal("application/pdf", resp.Content.Headers.ContentType?.MediaType);
        var nome = resp.Content.Headers.ContentDisposition?.FileNameStar ?? resp.Content.Headers.ContentDisposition?.FileName;
        Assert.Equal($"{codigo} - Proposta em PDF.pdf", nome?.Trim('"'));
        var pdf = await resp.Content.ReadAsByteArrayAsync();
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.Equal(2, Paginas(pdf)); // capa e itens em páginas separadas

        // O segundo download vem do cache (mesmo conteúdo, sem gerar de novo).
        var deNovo = await (await admin.GetAsync($"/odata/Propostas({id})/Pdf")).Content.ReadAsByteArrayAsync();
        Assert.Equal(pdf, deNovo);
    }

    [Fact]
    public async Task Pdf_de_teste_usa_o_modelo_escolhido_sem_gravar()
    {
        if (!TemNavegador) return;
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (id, _) = await PropostaComModeloAsync(admin);
        var outro = IdDe(await CriarAsync(admin, "/odata/ModelosDocumento", new { Nome = Unico("Modelo de uma página"), EntidadeAlvo = "Proposta" }));
        await CriarAsync(admin, "/odata/SecoesModelo", new { ModeloDocumentoId = outro, Nome = "Única", Ordem = 1, ConteudoHtml = "<h1>$proposta.Titulo</h1>" });

        var resp = await admin.GetAsync($"/odata/Propostas({id})/Pdf?modeloId={outro}");
        await EsperarAsync(resp, HttpStatusCode.OK);
        Assert.Equal(1, Paginas(await resp.Content.ReadAsByteArrayAsync())); // o modelo da proposta tem 2 seções
        var p = await LerJsonAsync(await admin.GetAsync($"/odata/Propostas({id})?$select=DocumentoGeradoEm,ModeloDocumentoId"));
        Assert.Equal(System.Text.Json.JsonValueKind.Null, Prop(p, "DocumentoGeradoEm").ValueKind);
        Assert.NotEqual(outro, Prop(p, "ModeloDocumentoId").GetInt64());
        await EsperarAsync(await admin.GetAsync($"/odata/Propostas({id})/Pdf?modeloId=999999"), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Cliente_baixa_o_pdf_pelo_link_e_chave_errada_da_404()
    {
        if (!TemNavegador) return;
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (id, _) = await PropostaComModeloAsync(admin);
        var resp = await admin.PostAsync($"/odata/Propostas({id})/Compartilhar", null);
        await EsperarAsync(resp, HttpStatusCode.OK);
        var chave = Prop(await LerJsonAsync(resp), "Chave").GetString();

        using var anonimo = Api.ClienteAnonimo();
        var pdf = await anonimo.GetAsync($"/api/publico/propostas/{chave}/pdf");
        await EsperarAsync(pdf, HttpStatusCode.OK);
        Assert.StartsWith("%PDF", Encoding.ASCII.GetString(await pdf.Content.ReadAsByteArrayAsync(), 0, 4));
        Assert.Contains("no-store", pdf.Headers.CacheControl?.ToString());
        await EsperarAsync(await anonimo.GetAsync("/api/publico/propostas/chave-que-nao-existe-0000000000000000000000/pdf"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Proposta_sem_modelo_nem_documento_explica_o_motivo()
    {
        // Empresa B não tem modelos de documento: o PDF pede para criar um.
        using var adminB = await ComoAsync(Cenario.EmailAdminB);
        var id = IdDe(await CriarAsync(adminB, "/odata/Propostas", new { Titulo = "Sem modelo", NegocioId = C.NegocioEmpresaB, ClienteId = C.ClienteB }));
        var resp = await adminB.GetAsync($"/odata/Propostas({id})/Pdf");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, resp.StatusCode);
        Assert.Contains("modelo", await resp.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.20.0.1", false)]
    [InlineData("192.168.0.10", false)]
    [InlineData("169.254.169.254", false)] // metadados de nuvem
    [InlineData("100.64.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("::ffff:127.0.0.1", false)]
    [InlineData("8.8.8.8", true)]
    [InlineData("2606:4700:4700::1111", true)]
    public void Pdf_so_busca_imagens_em_endereco_publico(string ip, bool publico)
        => Assert.Equal(publico, GeradorPdf.EnderecoPublico(IPAddress.Parse(ip)));
}
