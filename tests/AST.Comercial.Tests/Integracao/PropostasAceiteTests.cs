using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Propostas;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Pdf;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Propostas, fase P5b: aceite com assinatura desenhada, comprovante no PDF e avisos de vencimento.</summary>
public partial class PropostasAceiteTests(ApiFixture api) : TesteApi(api)
{
    /// <summary>PNG 1×1 válido.</summary>
    private const string Assinatura = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    private async Task<(long Id, string Chave)> CompartilhadaAsync(HttpClient admin, long? modelo = null)
    {
        var negocio = await NovoNegocioAsync(C.AdminA);
        var id = IdDe(await CriarAsync(admin, "/odata/Propostas", new
        {
            Titulo = Unico("Proposta para aceite"), NegocioId = negocio, ClienteId = C.ClienteA, ModeloDocumentoId = modelo,
            DataExpiracao = DateTime.UtcNow.AddDays(20).ToString("O"),
        }));
        var resp = await admin.PostAsync($"/odata/Propostas({id})/Compartilhar", null);
        await EsperarAsync(resp, HttpStatusCode.OK);
        return (id, Prop(await LerJsonAsync(resp), "Chave").GetString()!);
    }

    private Task<Proposta> LerAsync(long id)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Propostas.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Id == id));

    [Fact]
    public async Task Aceite_guarda_assinatura_navegador_e_hash_do_documento_visto()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var modelo = IdDe(await CriarAsync(admin, "/odata/ModelosDocumento", new { Nome = Unico("Modelo aceite"), EntidadeAlvo = "Proposta" }));
        await CriarAsync(admin, "/odata/SecoesModelo", new { ModeloDocumentoId = modelo, Nome = "Corpo", Ordem = 1, ConteudoHtml = "<h1>$proposta.Titulo</h1>" });
        var (id, chave) = await CompartilhadaAsync(admin, modelo);

        using var anonimo = Api.ClienteAnonimo();
        anonimo.DefaultRequestHeaders.UserAgent.ParseAdd("NavegadorDoCliente/9.0");
        var visto = Prop(await LerJsonAsync(await anonimo.GetAsync($"/api/publico/propostas/{chave}")), "DocumentoHtml").GetString() ?? "";

        // Assinatura que não é PNG é recusada (nada é gravado).
        var ruim = await anonimo.PostAsJsonAsync($"/api/publico/propostas/{chave}/aceitar", new { nome = "Fulano", assinatura = "data:image/png;base64,QUJDREVGR0g=" });
        Assert.False(ruim.IsSuccessStatusCode);
        Assert.Equal(StatusRespostaProposta.Aguardando, (await LerAsync(id)).StatusResposta);

        await EsperarAsync(await anonimo.PostAsJsonAsync($"/api/publico/propostas/{chave}/aceitar",
            new { nome = "Fulano Comprador", email = "fulano@cliente.teste", assinatura = Assinatura }), HttpStatusCode.OK);
        var p = await LerAsync(id);
        Assert.Equal(Assinatura, p.AssinaturaAceite);
        Assert.Equal("NavegadorDoCliente/9.0", p.AceiteNavegador);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(visto))).ToLowerInvariant(), p.AceiteDocumentoHash);

        var publica = await LerJsonAsync(await anonimo.GetAsync($"/api/publico/propostas/{chave}"));
        Assert.Equal("Fulano Comprador", Prop(publica, "AceitaPor").GetString());
        Assert.Equal(Assinatura, Prop(publica, "Assinatura").GetString());

        // A prova do aceite não muda por PATCH.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({id})", new { AssinaturaAceite = (string?)null, AceiteDocumentoHash = "x" }), HttpStatusCode.OK);
        var depois = await LerAsync(id);
        Assert.Equal((Assinatura, p.AceiteDocumentoHash), (depois.AssinaturaAceite, depois.AceiteDocumentoHash));
    }

    [GeneratedRegex(@"/Type\s*/Page[^s]")]
    private static partial Regex RegexPagina();

    [Fact]
    public async Task Pdf_da_proposta_aceita_tem_o_comprovante_no_fim()
    {
        if (GeradorPdf.AcharChromium(new ConfigurationBuilder().Build()) is null) return;
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var modelo = IdDe(await CriarAsync(admin, "/odata/ModelosDocumento", new { Nome = Unico("Modelo comprovante"), EntidadeAlvo = "Proposta" }));
        await CriarAsync(admin, "/odata/SecoesModelo", new { ModeloDocumentoId = modelo, Nome = "Corpo", Ordem = 1, ConteudoHtml = "<h1>$proposta.Titulo</h1>" });
        var (id, chave) = await CompartilhadaAsync(admin, modelo);
        int Paginas(byte[] pdf) => RegexPagina().Matches(Encoding.Latin1.GetString(pdf)).Count;

        var antes = await (await admin.GetAsync($"/odata/Propostas({id})/Pdf")).Content.ReadAsByteArrayAsync();
        using var anonimo = Api.ClienteAnonimo();
        await EsperarAsync(await anonimo.PostAsJsonAsync($"/api/publico/propostas/{chave}/aceitar", new { nome = "Fulano", assinatura = Assinatura }), HttpStatusCode.OK);
        var depois = await (await anonimo.GetAsync($"/api/publico/propostas/{chave}/pdf")).Content.ReadAsByteArrayAsync();
        Assert.Equal(Paginas(antes) + 1, Paginas(depois));
    }

    private sealed class PublicadorTeste : IFilaAutomacaoPublicador
    {
        public ConcurrentBag<(long Id, string Gatilho)> Eventos { get; } = [];
        public Task PublicarEventoAsync(EventoAutomacao evento, CancellationToken cancellationToken = default)
        {
            Eventos.Add((evento.RegistroId, evento.Gatilho));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Vencendo_e_expirada_saem_uma_vez_e_voltam_se_a_validade_mudar()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        async Task<long> NovaAsync(double dias)
        {
            var negocio = await NovoNegocioAsync(C.AdminA);
            return IdDe(await CriarAsync(admin, "/odata/Propostas", new
            {
                Titulo = Unico("Vencimento"), NegocioId = negocio, ClienteId = C.ClienteA, DataExpiracao = DateTime.UtcNow.AddDays(dias).ToString("O"),
            }));
        }
        var (vencendo, expirada, longe) = (await NovaAsync(2), await NovaAsync(-1), await NovaAsync(10));
        var (_, chave) = await CompartilhadaAsync(admin);
        var respondida = (await Api.NoBancoAsync(C.EmpresaA, db => db.Propostas.IgnoreQueryFilters().Where(p => p.Chave == chave).Select(p => p.Id).SingleAsync()));
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var p = await db.Propostas.IgnoreQueryFilters().SingleAsync(x => x.Id == respondida);
            (p.StatusResposta, p.DataExpiracao) = (StatusRespostaProposta.Aceita, DateTime.UtcNow.AddDays(-2));
            await db.SaveChangesAsync();
            return true;
        });

        var nossas = new HashSet<long> { vencendo, expirada, longe, respondida };
        async Task<List<(long, string)>> RodarAsync()
        {
            var pub = new PublicadorTeste();
            await Api.NoBancoAsync(C.EmpresaA, db => VencimentoPropostas.ExecutarAsync(db, pub, DateTime.UtcNow, CancellationToken.None));
            return pub.Eventos.Where(e => nossas.Contains(e.Id)).OrderBy(e => e.Id).ToList();
        }

        Assert.Equal([(vencendo, "PropostaVencendo"), (expirada, "PropostaExpirada")], (await RodarAsync()).OrderBy(e => e.Item1));
        Assert.Empty(await RodarAsync()); // não repete

        // Validade nova: o aviso volta a valer.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({vencendo})", new { DataExpiracao = DateTime.UtcNow.AddDays(1).ToString("O") }), HttpStatusCode.OK);
        Assert.Equal([(vencendo, "PropostaVencendo")], await RodarAsync());
    }
}
