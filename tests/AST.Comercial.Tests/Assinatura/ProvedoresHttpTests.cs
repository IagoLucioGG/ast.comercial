using System.Net;
using System.Text;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Assinatura;
namespace AST.Comercial.Tests.Assinatura;

/// <summary>Adaptadores Clicksign e D4Sign contra um HttpMessageHandler falso: a requisição sai montada certo e a resposta é lida certo.</summary>
public class ProvedoresHttpTests
{
    private sealed record Chamada(HttpMethod Metodo, Uri Uri, Dictionary<string, string> Cabecalhos, string? TipoConteudo, string Corpo, byte[] Bytes);

    private sealed class ManipuladorFalso(Func<Chamada, HttpResponseMessage> responder) : HttpMessageHandler
    {
        public List<Chamada> Chamadas { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            var bytes = r.Content is null ? [] : await r.Content.ReadAsByteArrayAsync(ct);
            var c = new Chamada(r.Method, r.RequestUri!, r.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase),
                r.Content?.Headers.ContentType?.ToString(), Encoding.UTF8.GetString(bytes), bytes);
            lock (Chamadas) Chamadas.Add(c);
            return responder(c);
        }
    }

    private static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK)
        => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4 conteudo de teste");
    private static PedidoEnvelope Pedido(string? webhook = null) => new("PRO-1-1 - Proposta", "PRO-1-1.pdf", Pdf,
        [new SignatarioPedido("Maria", "maria@cliente.teste"), new SignatarioPedido("Chefe", "chefe@empresa.teste")], null, "Favor assinar.", webhook);

    // ------------------------------------------------------------------ Clicksign

    private static (ProvedorClicksign P, ManipuladorFalso M) Clicksign(Func<Chamada, HttpResponseMessage> responder)
    {
        var m = new ManipuladorFalso(responder);
        return (new ProvedorClicksign(new HttpClient(m)), m);
    }

    [Theory]
    [InlineData(false, "sandbox.clicksign.com")]
    [InlineData(true, "app.clicksign.com")]
    public async Task Clicksign_cria_envelope_documento_signatarios_requisitos_e_ativa_no_host_do_ambiente(bool producao, string host)
    {
        var n = 0;
        var (p, m) = Clicksign(c => c.Uri.AbsolutePath switch
        {
            "/api/v3/envelopes" when c.Metodo == HttpMethod.Post => Json("""{"data":{"id":"env-1","type":"envelopes"}}""", HttpStatusCode.Created),
            "/api/v3/envelopes/env-1/documents" => Json("""{"data":{"id":"doc-1","type":"documents"}}""", HttpStatusCode.Created),
            "/api/v3/envelopes/env-1/signers" => Json("""{"data":{"id":"sig-N","type":"signers"}}""".Replace("N", (++n).ToString()), HttpStatusCode.Created),
            _ => Json("{}"),
        });
        var criado = await p.CriarEnvelopeAsync(new CredenciaisAssinatura(producao, "tok-secreto", null, null, null), Pedido());

        Assert.Equal("env-1", criado.EnvelopeId);
        Assert.Equal("sig-1", criado.SignatariosPorEmail["maria@cliente.teste"]);
        Assert.Equal("sig-2", criado.SignatariosPorEmail["chefe@empresa.teste"]);
        Assert.All(m.Chamadas, c =>
        {
            Assert.Equal("https", c.Uri.Scheme);
            Assert.Equal(host, c.Uri.Host);
            Assert.Equal("tok-secreto", c.Cabecalhos["Authorization"]); // sem "Bearer"
            Assert.DoesNotContain("tok-secreto", c.Uri.ToString());
        });
        // criar envelope, anexar PDF, 2 × (signatário + 2 requisitos), ativar
        Assert.Equal(["POST /api/v3/envelopes", "POST /api/v3/envelopes/env-1/documents", "POST /api/v3/envelopes/env-1/signers",
            "POST /api/v3/envelopes/env-1/requirements", "POST /api/v3/envelopes/env-1/requirements",
            "POST /api/v3/envelopes/env-1/signers", "POST /api/v3/envelopes/env-1/requirements", "POST /api/v3/envelopes/env-1/requirements",
            "PATCH /api/v3/envelopes/env-1"], m.Chamadas.Select(c => $"{c.Metodo} {c.Uri.AbsolutePath}"));
        Assert.StartsWith("application/vnd.api+json", m.Chamadas[0].TipoConteudo);

        using var envelope = JsonDocument.Parse(m.Chamadas[0].Corpo);
        var attrs = envelope.RootElement.GetProperty("data").GetProperty("attributes");
        Assert.Equal("PRO-1-1 - Proposta", attrs.GetProperty("name").GetString());
        Assert.Equal("pt-BR", attrs.GetProperty("locale").GetString());
        using var doc = JsonDocument.Parse(m.Chamadas[1].Corpo);
        var conteudo = doc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("content_base64").GetString()!;
        Assert.Equal("data:application/pdf;base64," + Convert.ToBase64String(Pdf), conteudo);
        Assert.Equal("PRO-1-1.pdf", doc.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("filename").GetString());
        using var sig = JsonDocument.Parse(m.Chamadas[2].Corpo);
        Assert.Equal("maria@cliente.teste", sig.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("email").GetString());
        using var req = JsonDocument.Parse(m.Chamadas[3].Corpo);
        var rd = req.RootElement.GetProperty("data");
        Assert.Equal("agree", rd.GetProperty("attributes").GetProperty("action").GetString());
        Assert.Equal("doc-1", rd.GetProperty("relationships").GetProperty("document").GetProperty("data").GetProperty("id").GetString());
        Assert.Equal("sig-1", rd.GetProperty("relationships").GetProperty("signer").GetProperty("data").GetProperty("id").GetString());
        using var req2 = JsonDocument.Parse(m.Chamadas[4].Corpo);
        Assert.Equal("provide_evidence", req2.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("action").GetString());
        using var ativar = JsonDocument.Parse(m.Chamadas[^1].Corpo);
        Assert.Equal("running", ativar.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("status").GetString());
        Assert.Equal("env-1", ativar.RootElement.GetProperty("data").GetProperty("id").GetString());
    }

    [Fact]
    public async Task Clicksign_interpreta_o_status_do_envelope_e_os_eventos_por_signatario()
    {
        string envelope = "running";
        var (p, _) = Clicksign(c => c.Uri.AbsolutePath.EndsWith("/events")
            ? Json("""
                {"data":[
                  {"type":"events","attributes":{"name":"sign","created":"2026-03-02T10:00:00Z","data":{"signer":{"email":"Maria@Cliente.teste"}}}},
                  {"type":"events","attributes":{"name":"refusal","created":"2026-03-02T11:00:00Z","data":{"signer":{"email":"chefe@empresa.teste"},"reason":"Preço alto"}}}
                ]}
                """)
            : Json("""{"data":{"id":"env-1","attributes":{"status":"STATUS"}}}""".Replace("STATUS", envelope)));
        var cred = new CredenciaisAssinatura(false, "t", null, null, null);

        var recusado = await p.ConsultarAsync(cred, "env-1");
        Assert.Equal(StatusEnvelopeAssinatura.Recusado, recusado.Status);
        Assert.Equal("Preço alto", recusado.MotivoRecusa);
        Assert.Contains(recusado.Signatarios, s => s.Email == "Maria@Cliente.teste" && s.Status == StatusSignatario.Assinado && s.Em == new DateTime(2026, 3, 2, 10, 0, 0, DateTimeKind.Utc));
        Assert.Contains(recusado.Signatarios, s => s.Email == "chefe@empresa.teste" && s.Status == StatusSignatario.Recusado);

        envelope = "closed";
        Assert.Equal(StatusEnvelopeAssinatura.Concluido, (await p.ConsultarAsync(cred, "env-1")).Status);
        envelope = "canceled";
        Assert.Equal(StatusEnvelopeAssinatura.Recusado, (await p.ConsultarAsync(cred, "env-1")).Status); // a recusa registrada vence o cancelamento
    }

    [Fact]
    public async Task Clicksign_envelope_em_andamento_sem_eventos_fica_aguardando_e_cancelado_sem_recusa_e_cancelado()
    {
        var status = "running";
        var (p, m) = Clicksign(c => c.Uri.AbsolutePath.EndsWith("/events") ? Json("""{"data":[]}""") : Json("""{"data":{"attributes":{"status":"STATUS"}}}""".Replace("STATUS", status)));
        var cred = new CredenciaisAssinatura(false, "t", null, null, null);
        Assert.Equal(StatusEnvelopeAssinatura.Aguardando, (await p.ConsultarAsync(cred, "e1")).Status);
        status = "canceled";
        Assert.Equal(StatusEnvelopeAssinatura.Cancelado, (await p.ConsultarAsync(cred, "e1")).Status);
        await p.CancelarAsync(cred, "e1");
        using var corpo = JsonDocument.Parse(m.Chamadas[^1].Corpo);
        Assert.Equal(HttpMethod.Patch, m.Chamadas[^1].Metodo);
        Assert.Equal("canceled", corpo.RootElement.GetProperty("data").GetProperty("attributes").GetProperty("status").GetString());
    }

    [Fact]
    public async Task Clicksign_baixa_o_pdf_assinado_pelo_link_sem_mandar_o_token_e_recusa_link_inseguro_ou_arquivo_que_nao_e_pdf()
    {
        var link = "https://arquivos.exemplo.test/assinado.pdf";
        var (p, m) = Clicksign(c => c.Uri.Host == "arquivos.exemplo.test"
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Pdf) }
            : Json("""{"data":[{"id":"d1","links":{"files":{"original":"https://x.test/o.pdf","signed":"LINK"}}}]}""".Replace("LINK", link)));
        var cred = new CredenciaisAssinatura(false, "tok-secreto", null, null, null);
        Assert.Equal(Pdf, await p.BaixarAssinadoAsync(cred, "env-1"));
        Assert.False(m.Chamadas[^1].Cabecalhos.ContainsKey("Authorization"));
        Assert.Equal(link, m.Chamadas[^1].Uri.ToString());

        var (inseguro, _) = Clicksign(_ => Json("""{"data":[{"links":{"files":{"signed":"http://arquivos.exemplo.test/a.pdf"}}}]}"""));
        await Assert.ThrowsAsync<ProvedorAssinaturaException>(() => inseguro.BaixarAssinadoAsync(cred, "env-1"));
        var (semLink, _) = Clicksign(_ => Json("""{"data":[{"links":{"files":{"original":"https://x.test/o.pdf"}}}]}"""));
        await Assert.ThrowsAsync<ProvedorAssinaturaException>(() => semLink.BaixarAssinadoAsync(cred, "env-1"));
        var (html, _) = Clicksign(c => c.Uri.Host == "arquivos.exemplo.test"
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>erro</html>") }
            : Json("""{"data":[{"links":{"files":{"signed":"LINK"}}}]}""".Replace("LINK", link)));
        await Assert.ThrowsAsync<ProvedorAssinaturaException>(() => html.BaixarAssinadoAsync(cred, "env-1"));
    }

    [Fact]
    public async Task Clicksign_testa_a_conexao_e_erros_viram_mensagem_segura_sem_o_token()
    {
        var (p, m) = Clicksign(_ => Json("""{"errors":[{"title":"Unauthorized","detail":"Access token inválido"}]}""", HttpStatusCode.Unauthorized));
        var cred = new CredenciaisAssinatura(false, "tok-secreto", null, null, null);
        var e = await Assert.ThrowsAsync<ProvedorAssinaturaException>(() => p.TestarConexaoAsync(cred));
        Assert.Contains("401", e.Message);
        Assert.Contains("Access token inválido", e.Message);
        Assert.DoesNotContain("tok-secreto", e.Message);
        Assert.Equal("/api/v3/envelopes", m.Chamadas[0].Uri.AbsolutePath);
        Assert.Equal(HttpMethod.Get, m.Chamadas[0].Metodo);

        // Tempo esgotado e rede fora do ar também viram falha do provedor.
        var lento = new ProvedorClicksign(new HttpClient(new ManipuladorFalso(_ => throw new TaskCanceledException("timeout"))));
        Assert.Contains("demorou demais", (await Assert.ThrowsAsync<ProvedorAssinaturaException>(() => lento.TestarConexaoAsync(cred))).Message);
        var fora = new ProvedorClicksign(new HttpClient(new ManipuladorFalso(_ => throw new HttpRequestException("sem rede"))));
        await Assert.ThrowsAsync<ProvedorAssinaturaException>(() => fora.TestarConexaoAsync(cred));
    }

    [Fact]
    public void Clicksign_le_o_envelope_do_aviso_e_confere_o_hmac_do_cabecalho()
    {
        var p = new ProvedorClicksign(new HttpClient());
        var corpo = Encoding.UTF8.GetBytes("""{"event":{"name":"close","data":{"envelope":{"key":"env-9"}},"occurred_at":"2026-03-02T10:00:00Z"}}""");
        var evento = p.LerWebhook(corpo, "application/json")!;
        Assert.Equal(("env-9", "close"), (evento.EnvelopeId, evento.Tipo));
        Assert.Null(p.LerWebhook(Encoding.UTF8.GetBytes("""{"event":{"name":"close"}}"""), null));
        Assert.Null(p.LerWebhook(Encoding.UTF8.GetBytes("não é json"), null));

        var cred = new CredenciaisAssinatura(false, "t", null, null, "segredo");
        IReadOnlyDictionary<string, string> Cab(string v) => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["content-hmac"] = v };
        var certo = "sha256=" + HmacAssinatura.Hex("segredo", corpo);
        Assert.True(p.ValidarWebhook(cred, Cab(certo), corpo, evento));
        Assert.True(p.ValidarWebhook(cred, Cab(certo.ToUpperInvariant().Replace("SHA256=", "sha256=")), corpo, evento));
        Assert.False(p.ValidarWebhook(cred, Cab("sha256=" + HmacAssinatura.Hex("outro", corpo)), corpo, evento));
        Assert.False(p.ValidarWebhook(cred, Cab(certo), Encoding.UTF8.GetBytes("""{"adulterado":true}"""), evento));
        Assert.False(p.ValidarWebhook(cred, new Dictionary<string, string>(), corpo, evento));
        Assert.False(p.ValidarWebhook(cred with { SegredoWebhook = null }, Cab(certo), corpo, evento)); // sem segredo configurado, nunca vale
        Assert.False(p.ValidarWebhook(cred with { SegredoWebhook = "" }, Cab("sha256="), corpo, evento));
    }

    // ------------------------------------------------------------------ D4Sign

    private static (ProvedorD4Sign P, ManipuladorFalso M) D4Sign(Func<Chamada, HttpResponseMessage> responder)
    {
        var m = new ManipuladorFalso(responder);
        return (new ProvedorD4Sign(new HttpClient(m)), m);
    }

    [Theory]
    [InlineData(false, "sandbox.d4sign.com.br")]
    [InlineData(true, "secure.d4sign.com.br")]
    public async Task D4Sign_sobe_o_pdf_no_cofre_cadastra_signatarios_registra_o_webhook_e_envia(bool producao, string host)
    {
        var (p, m) = D4Sign(c => c.Uri.AbsolutePath switch
        {
            "/api/v1/safes" => Json("""[{"uuid_safe":"cofre-1","name_safe":"Principal"}]"""),
            "/api/v1/documents/cofre-1/upload" => Json("""{"message":"success","uuid":"doc-1"}"""),
            "/api/v1/documents/doc-1/createlist" => Json("""{"message":[{"email":"maria@cliente.teste","key_signer":"ks-1"},{"email":"chefe@empresa.teste","key_signer":"ks-2"}]}"""),
            _ => Json("""{"message":"success"}"""),
        });
        var cred = new CredenciaisAssinatura(producao, "tok&1", "crypt key", null, null);
        var criado = await p.CriarEnvelopeAsync(cred, Pedido("https://crm.exemplo.test/api/publico/assinatura/d4sign"));

        Assert.Equal("doc-1", criado.EnvelopeId);
        Assert.Equal("ks-1", criado.SignatariosPorEmail["maria@cliente.teste"]);
        Assert.All(m.Chamadas, c =>
        {
            Assert.Equal((host, "https"), (c.Uri.Host, c.Uri.Scheme));
            Assert.Contains("tokenAPI=tok%261", c.Uri.Query); // valores escapados na query
            Assert.Contains("cryptKey=crypt%20key", c.Uri.Query);
        });
        Assert.Equal(["GET /api/v1/safes", "POST /api/v1/documents/cofre-1/upload", "POST /api/v1/documents/doc-1/createlist",
            "POST /api/v1/documents/doc-1/webhooks", "POST /api/v1/documents/doc-1/sendtosigner"], m.Chamadas.Select(c => $"{c.Metodo} {c.Uri.AbsolutePath}"));
        var upload = m.Chamadas[1];
        Assert.StartsWith("multipart/form-data", upload.TipoConteudo);
        Assert.Contains("name=file", upload.Corpo.Replace("\"", ""));
        Assert.Contains("PRO-1-1.pdf", upload.Corpo);
        Assert.Contains("%PDF-1.4 conteudo de teste", upload.Corpo);
        using var lista = JsonDocument.Parse(m.Chamadas[2].Corpo);
        var sigs = lista.RootElement.GetProperty("signers").EnumerateArray().ToList();
        Assert.Equal(["maria@cliente.teste", "chefe@empresa.teste"], sigs.Select(s => s.GetProperty("email").GetString()));
        Assert.All(sigs, s => Assert.Equal("1", s.GetProperty("act").GetString()));
        using var hook = JsonDocument.Parse(m.Chamadas[3].Corpo);
        Assert.Equal("https://crm.exemplo.test/api/publico/assinatura/d4sign", hook.RootElement.GetProperty("url").GetString());
        using var envio = JsonDocument.Parse(m.Chamadas[4].Corpo);
        Assert.Equal("Favor assinar.", envio.RootElement.GetProperty("message").GetString());
    }

    [Fact]
    public async Task D4Sign_usa_o_cofre_configurado_e_so_registra_webhook_com_endereco_publico()
    {
        var (p, m) = D4Sign(c => c.Uri.AbsolutePath.EndsWith("/upload") ? Json("""{"uuid":"doc-2"}""") : Json("{}"));
        await p.CriarEnvelopeAsync(new CredenciaisAssinatura(false, "t", "k", "meu-cofre", null), Pedido(webhook: null));
        Assert.DoesNotContain(m.Chamadas, c => c.Uri.AbsolutePath.EndsWith("/safes"));
        Assert.DoesNotContain(m.Chamadas, c => c.Uri.AbsolutePath.EndsWith("/webhooks"));
        Assert.Contains(m.Chamadas, c => c.Uri.AbsolutePath == "/api/v1/documents/meu-cofre/upload");
        // Sem a cryptKey nada é enviado.
        await Assert.ThrowsAsync<ProvedorAssinaturaException>(() => p.CriarEnvelopeAsync(new CredenciaisAssinatura(false, "t", null, "c", null), Pedido()));
    }

    [Fact]
    public async Task D4Sign_interpreta_o_status_do_documento_e_quem_assinou()
    {
        var statusId = "3";
        var (p, _) = D4Sign(c => c.Uri.AbsolutePath.EndsWith("/list")
            ? Json("""{"uuid":"doc-1","list":[{"email":"maria@cliente.teste","signed":"1","signed_at":"2026-03-02 10:00:00"},{"email":"chefe@empresa.teste","signed":"0"}]}""")
            : Json("""[{"uuidDoc":"doc-1","statusId":"STATUS","statusName":"x"}]""".Replace("STATUS", statusId)));
        var cred = new CredenciaisAssinatura(false, "t", "k", null, null);
        var andamento = await p.ConsultarAsync(cred, "doc-1");
        Assert.Equal(StatusEnvelopeAssinatura.Aguardando, andamento.Status);
        Assert.Equal([StatusSignatario.Assinado, StatusSignatario.Aguardando], andamento.Signatarios.Select(s => s.Status));
        statusId = "4";
        Assert.Equal(StatusEnvelopeAssinatura.Concluido, (await p.ConsultarAsync(cred, "doc-1")).Status);
        statusId = "6";
        Assert.Equal(StatusEnvelopeAssinatura.Cancelado, (await p.ConsultarAsync(cred, "doc-1")).Status);
    }

    [Fact]
    public async Task D4Sign_baixa_o_pdf_pelo_link_temporario_cancela_e_testa_a_conexao()
    {
        var (p, m) = D4Sign(c => c.Uri.Host == "arquivos.exemplo.test" ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(Pdf) }
            : c.Uri.AbsolutePath.EndsWith("/download") ? Json("""{"url":"https://arquivos.exemplo.test/final.pdf","name":"x.pdf"}""") : Json("""{"message":"ok"}"""));
        var cred = new CredenciaisAssinatura(false, "t", "k", null, null);
        Assert.Equal(Pdf, await p.BaixarAssinadoAsync(cred, "doc-1"));
        using var corpo = JsonDocument.Parse(m.Chamadas[0].Corpo);
        Assert.Equal("PDF", corpo.RootElement.GetProperty("type").GetString());
        Assert.Equal("", m.Chamadas[^1].Uri.Query); // o link temporário não leva as credenciais
        await p.CancelarAsync(cred, "doc-1");
        Assert.Equal("/api/v1/documents/doc-1/cancel", m.Chamadas[^1].Uri.AbsolutePath);
        await p.TestarConexaoAsync(cred);
        Assert.Equal("/api/v1/safes", m.Chamadas[^1].Uri.AbsolutePath);

        var (erro, _) = D4Sign(_ => Json("""{"message":"tokenAPI invalido","message_pt":"Token inválido"}""", HttpStatusCode.Unauthorized));
        var e = await Assert.ThrowsAsync<ProvedorAssinaturaException>(() => erro.TestarConexaoAsync(cred));
        Assert.Contains("Token inválido", e.Message);
        Assert.DoesNotContain("tokenAPI=", e.Message);
    }

    [Fact]
    public void D4Sign_le_o_aviso_em_formulario_ou_json_e_confere_o_hmac_do_uuid()
    {
        var p = new ProvedorD4Sign(new HttpClient());
        var form = Encoding.UTF8.GetBytes("uuid=doc-7&type_post=1&message=Documento+finalizado");
        var evento = p.LerWebhook(form, "application/x-www-form-urlencoded")!;
        Assert.Equal(("doc-7", "1", "Documento finalizado"), (evento.EnvelopeId, evento.Tipo, evento.Motivo));
        Assert.Equal("doc-8", p.LerWebhook(Encoding.UTF8.GetBytes("""{"uuid":"doc-8","type_post":"4"}"""), "application/json")!.EnvelopeId);
        Assert.Null(p.LerWebhook(Encoding.UTF8.GetBytes("type_post=1"), null));
        Assert.Null(p.LerWebhook([], null));

        IReadOnlyDictionary<string, string> Cab(string v) => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Content-Hmac"] = v };
        var uuid = Encoding.UTF8.GetBytes("doc-7");
        // Sem segredo de webhook próprio, vale a cryptKey; com ele, só o segredo.
        var cred = new CredenciaisAssinatura(false, "t", "crypt", null, null);
        Assert.True(p.ValidarWebhook(cred, Cab("sha256=" + HmacAssinatura.Hex("crypt", uuid)), form, evento));
        Assert.False(p.ValidarWebhook(cred, Cab("sha256=" + HmacAssinatura.Hex("errada", uuid)), form, evento));
        Assert.False(p.ValidarWebhook(cred, new Dictionary<string, string>(), form, evento));
        var comSegredo = cred with { SegredoWebhook = "meu-segredo" };
        Assert.True(p.ValidarWebhook(comSegredo, Cab(HmacAssinatura.Hex("meu-segredo", uuid)), form, evento));
        Assert.False(p.ValidarWebhook(comSegredo, Cab("sha256=" + HmacAssinatura.Hex("crypt", uuid)), form, evento));
        Assert.False(p.ValidarWebhook(new CredenciaisAssinatura(false, "t", null, null, null), Cab("sha256=" + HmacAssinatura.Hex("", uuid)), form, evento));
    }

    [Fact]
    public void Resolvedor_acha_o_provedor_sem_diferenciar_caixa()
    {
        var r = new ProvedoresAssinatura([new ProvedorClicksign(new HttpClient()), new ProvedorD4Sign(new HttpClient())]);
        Assert.Equal(["Clicksign", "D4Sign"], r.Nomes);
        Assert.IsType<ProvedorD4Sign>(r.Obter("d4sign"));
        Assert.IsType<ProvedorClicksign>(r.Obter(" CLICKSIGN "));
        Assert.Null(r.Obter("docusign"));
        Assert.Null(r.Obter(null));
    }
}
