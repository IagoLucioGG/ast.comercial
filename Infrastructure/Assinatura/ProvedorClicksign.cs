using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AST.Comercial.Domain.Entidades;
namespace AST.Comercial.Infrastructure.Assinatura;

/// <summary>
/// Clicksign, API v3 (envelopes, JSON:API). Host fixo por ambiente; o token vai no cabeçalho Authorization (sem "Bearer").
/// Fluxo de envio: cria o envelope, anexa o PDF, cadastra cada signatário, define os requisitos (assinar com o e-mail como
/// autenticação) e ativa o envelope (status "running"), quando a Clicksign avisa os signatários.
/// O estado vem de GET /envelopes/{id} e dos eventos do envelope. Pontos a conferir numa conta real estão marcados com CONFERIR.
/// </summary>
public sealed class ProvedorClicksign(HttpClient http) : IProvedorAssinatura
{
    public const string HostProducao = "https://app.clicksign.com";
    public const string HostSandbox = "https://sandbox.clicksign.com";
    private const string TipoJsonApi = "application/vnd.api+json";

    public string Nome => "Clicksign";

    private static string Base(CredenciaisAssinatura c) => (c.Producao ? HostProducao : HostSandbox) + "/api/v3";

    private HttpRequestMessage Pedido(CredenciaisAssinatura c, HttpMethod metodo, string caminho, JsonNode? corpo = null)
    {
        var r = new HttpRequestMessage(metodo, Base(c) + caminho);
        r.Headers.TryAddWithoutValidation("Authorization", c.Token);
        r.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(TipoJsonApi));
        if (corpo is not null) r.Content = new StringContent(corpo.ToJsonString(), Encoding.UTF8, new MediaTypeHeaderValue(TipoJsonApi));
        return r;
    }

    private Task<JsonElement> EnviarAsync(HttpRequestMessage r, CancellationToken ct)
        => HttpProvedor.EnviarJsonAsync(http, r, Nome, ct);

    private static JsonObject Recurso(string tipo, JsonObject atributos, string? id = null, JsonObject? relacoes = null)
    {
        var data = new JsonObject { ["type"] = tipo };
        if (id is not null) data["id"] = id;
        data["attributes"] = atributos;
        if (relacoes is not null) data["relationships"] = relacoes;
        return new JsonObject { ["data"] = data };
    }

    private static JsonObject Relacao(string tipo, string id) => new() { ["data"] = new JsonObject { ["type"] = tipo, ["id"] = id } };

    public async Task<EnvelopeCriado> CriarEnvelopeAsync(CredenciaisAssinatura c, PedidoEnvelope pedido, CancellationToken ct = default)
    {
        var atributos = new JsonObject { ["name"] = pedido.Nome, ["locale"] = "pt-BR", ["auto_close"] = true, ["remind_interval"] = 3, ["block_after_refusal"] = true };
        if (pedido.PrazoUtc is { } prazo && prazo > DateTime.UtcNow.AddHours(1))
            atributos["deadline_at"] = DateTime.SpecifyKind(prazo, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'");
        var envelope = await EnviarAsync(Pedido(c, HttpMethod.Post, "/envelopes", Recurso("envelopes", atributos)), ct);
        var envelopeId = HttpProvedor.Texto(envelope, "data", "id") ?? throw new ProvedorAssinaturaException("A Clicksign não devolveu o envelope criado.");

        var conteudo = "data:application/pdf;base64," + Convert.ToBase64String(pedido.Pdf);
        var doc = await EnviarAsync(Pedido(c, HttpMethod.Post, $"/envelopes/{envelopeId}/documents",
            Recurso("documents", new JsonObject { ["filename"] = pedido.NomeArquivo, ["content_base64"] = conteudo })), ct);
        var documentoId = HttpProvedor.Texto(doc, "data", "id") ?? throw new ProvedorAssinaturaException("A Clicksign não devolveu o documento anexado.");

        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in pedido.Signatarios)
        {
            var comunicar = new JsonObject { ["signature_request"] = "email", ["signature_reminder"] = "email", ["document_signed"] = "email" };
            var r = await EnviarAsync(Pedido(c, HttpMethod.Post, $"/envelopes/{envelopeId}/signers",
                Recurso("signers", new JsonObject { ["name"] = s.Nome, ["email"] = s.Email, ["communicate_events"] = comunicar })), ct);
            var signatarioId = HttpProvedor.Texto(r, "data", "id") ?? throw new ProvedorAssinaturaException("A Clicksign não devolveu o signatário cadastrado.");
            ids[s.Email.ToLowerInvariant()] = signatarioId;
            // Requisitos (CONFERIR): "agree/sign" = assinar o documento; "provide_evidence/email" = autenticar pelo e-mail.
            var relacoes = () => new JsonObject { ["document"] = Relacao("documents", documentoId), ["signer"] = Relacao("signers", signatarioId) };
            await EnviarAsync(Pedido(c, HttpMethod.Post, $"/envelopes/{envelopeId}/requirements",
                Recurso("requirements", new JsonObject { ["action"] = "agree", ["role"] = "sign" }, relacoes: relacoes())), ct);
            await EnviarAsync(Pedido(c, HttpMethod.Post, $"/envelopes/{envelopeId}/requirements",
                Recurso("requirements", new JsonObject { ["action"] = "provide_evidence", ["auth"] = "email" }, relacoes: relacoes())), ct);
        }

        await EnviarAsync(Pedido(c, HttpMethod.Patch, $"/envelopes/{envelopeId}",
            Recurso("envelopes", new JsonObject { ["status"] = "running" }, envelopeId)), ct);
        return new EnvelopeCriado(envelopeId, ids);
    }

    public async Task<SituacaoEnvelope> ConsultarAsync(CredenciaisAssinatura c, string envelopeId, CancellationToken ct = default)
    {
        var id = Uri.EscapeDataString(envelopeId);
        var envelope = await EnviarAsync(Pedido(c, HttpMethod.Get, $"/envelopes/{id}"), ct);
        var status = HttpProvedor.Texto(envelope, "data", "attributes", "status");

        // Eventos do envelope (CONFERIR o formato): "sign" e "refusal", cada um com o signatário em attributes.data.signer.
        var assinados = new Dictionary<string, DateTime?>(StringComparer.OrdinalIgnoreCase);
        var recusas = new List<(string? Email, string? Motivo)>();
        try
        {
            var eventos = await EnviarAsync(Pedido(c, HttpMethod.Get, $"/envelopes/{id}/events"), ct);
            if (eventos.TryGetProperty("data", out var lista) && lista.ValueKind == JsonValueKind.Array)
                foreach (var e in lista.EnumerateArray())
                {
                    var nome = HttpProvedor.Texto(e, "attributes", "name");
                    var email = HttpProvedor.Achar(e, "email");
                    var quando = HttpProvedor.Data(HttpProvedor.Texto(e, "attributes", "created") ?? HttpProvedor.Texto(e, "attributes", "occurred_at"));
                    if (nome == "sign" && email is not null) assinados[email] = quando;
                    else if (nome == "refusal") recusas.Add((email, HttpProvedor.Achar(e, "reason") ?? HttpProvedor.Achar(e, "refusal_reason")));
                }
        }
        catch (ProvedorAssinaturaException) when (status is "closed" or "canceled") { /* o estado final basta sem os eventos */ }

        var fechado = status == "closed";
        var signatarios = new List<SituacaoSignatario>();
        foreach (var (email, quando) in assinados) signatarios.Add(new SituacaoSignatario(email, StatusSignatario.Assinado, quando, null));
        foreach (var (email, motivo) in recusas.Where(r => r.Email is not null)) signatarios.Add(new SituacaoSignatario(email!, StatusSignatario.Recusado, null, motivo));

        var geral = fechado ? StatusEnvelopeAssinatura.Concluido
            : recusas.Count > 0 ? StatusEnvelopeAssinatura.Recusado
            : status == "canceled" ? StatusEnvelopeAssinatura.Cancelado
            : StatusEnvelopeAssinatura.Aguardando;
        return new SituacaoEnvelope(geral, signatarios, recusas.Select(r => r.Motivo).FirstOrDefault(m => !string.IsNullOrWhiteSpace(m)));
    }

    public async Task<byte[]> BaixarAssinadoAsync(CredenciaisAssinatura c, string envelopeId, CancellationToken ct = default)
    {
        var docs = await EnviarAsync(Pedido(c, HttpMethod.Get, $"/envelopes/{Uri.EscapeDataString(envelopeId)}/documents"), ct);
        // CONFERIR: o link do arquivo assinado fica em data[].links.files.signed.
        string? url = null;
        if (docs.TryGetProperty("data", out var lista) && lista.ValueKind == JsonValueKind.Array)
            url = lista.EnumerateArray().Select(d => HttpProvedor.Texto(d, "links", "files", "signed")).FirstOrDefault(u => !string.IsNullOrWhiteSpace(u));
        if (url is null) throw new ProvedorAssinaturaException("A Clicksign ainda não disponibilizou o PDF assinado.");
        // O link é de armazenamento da própria Clicksign (pré-assinado): sem o token, só por HTTPS.
        return await HttpProvedor.BaixarAsync(http, url, Nome, ct);
    }

    public async Task CancelarAsync(CredenciaisAssinatura c, string envelopeId, CancellationToken ct = default)
        => await EnviarAsync(Pedido(c, HttpMethod.Patch, $"/envelopes/{Uri.EscapeDataString(envelopeId)}",
            Recurso("envelopes", new JsonObject { ["status"] = "canceled" }, envelopeId)), ct);

    public async Task TestarConexaoAsync(CredenciaisAssinatura c, CancellationToken ct = default)
        => await EnviarAsync(Pedido(c, HttpMethod.Get, "/envelopes?page[size]=1"), ct);

    public EventoWebhookAssinatura? LerWebhook(byte[] corpo, string? contentType)
    {
        try
        {
            using var doc = JsonDocument.Parse(corpo);
            var raiz = doc.RootElement;
            // CONFERIR o formato dos avisos da v3: o envelope costuma vir em event.data.envelope (key ou id).
            var envelope = HttpProvedor.AcharObjeto(raiz, "envelope");
            var id = envelope is { } e ? HttpProvedor.Texto(e, "key") ?? HttpProvedor.Texto(e, "id") : HttpProvedor.AcharTexto(raiz, "envelope");
            if (string.IsNullOrWhiteSpace(id)) return null;
            var tipo = HttpProvedor.Texto(raiz, "event", "name");
            return new EventoWebhookAssinatura(id, tipo, HttpProvedor.Achar(raiz, "reason"));
        }
        catch (JsonException) { return null; }
    }

    /// <summary>Cabeçalho Content-Hmac: "sha256=" + HMAC-SHA256 (hex) do corpo, com o segredo cadastrado no webhook da Clicksign.</summary>
    public bool ValidarWebhook(CredenciaisAssinatura c, IReadOnlyDictionary<string, string> cabecalhos, byte[] corpo, EventoWebhookAssinatura evento)
        => !string.IsNullOrWhiteSpace(c.SegredoWebhook)
            && cabecalhos.TryGetValue("Content-Hmac", out var assinatura)
            && HmacAssinatura.Confere(c.SegredoWebhook, corpo, assinatura);
}
