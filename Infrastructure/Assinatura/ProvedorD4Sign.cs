using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AST.Comercial.Domain.Entidades;
namespace AST.Comercial.Infrastructure.Assinatura;

/// <summary>
/// D4Sign, API v1. Host fixo por ambiente; tokenAPI e cryptKey vão na query de cada chamada. Fluxo de envio: sobe o PDF
/// no cofre, cadastra os signatários (createlist), registra o webhook do documento (se houver endereço público) e envia
/// aos signatários (sendtosigner). O identificador do envelope é o UUID do documento.
/// Pontos a conferir numa conta real estão marcados com CONFERIR.
/// </summary>
public sealed class ProvedorD4Sign(HttpClient http) : IProvedorAssinatura
{
    public const string HostProducao = "https://secure.d4sign.com.br";
    public const string HostSandbox = "https://sandbox.d4sign.com.br";

    public string Nome => "D4Sign";

    private static string Url(CredenciaisAssinatura c, string caminho)
    {
        if (string.IsNullOrWhiteSpace(c.ChaveSecreta)) throw new ProvedorAssinaturaException("A cryptKey da D4Sign não está configurada.");
        return $"{(c.Producao ? HostProducao : HostSandbox)}/api/v1{caminho}?tokenAPI={Uri.EscapeDataString(c.Token)}&cryptKey={Uri.EscapeDataString(c.ChaveSecreta)}";
    }

    private static HttpRequestMessage Json(CredenciaisAssinatura c, HttpMethod metodo, string caminho, JsonNode? corpo = null)
    {
        var r = new HttpRequestMessage(metodo, Url(c, caminho));
        r.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        if (corpo is not null) r.Content = new StringContent(corpo.ToJsonString(), Encoding.UTF8, "application/json");
        return r;
    }

    private Task<JsonElement> EnviarAsync(HttpRequestMessage r, CancellationToken ct) => HttpProvedor.EnviarJsonAsync(http, r, Nome, ct);

    /// <summary>A D4Sign devolve às vezes um objeto, às vezes uma lista com um objeto.</summary>
    private static JsonElement Objeto(JsonElement e) => e.ValueKind == JsonValueKind.Array && e.GetArrayLength() > 0 ? e[0] : e;

    private async Task<string> CofreAsync(CredenciaisAssinatura c, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(c.Cofre)) return c.Cofre.Trim();
        // CONFERIR: GET /safes devolve uma lista com uuid_safe e name_safe.
        var r = await EnviarAsync(Json(c, HttpMethod.Get, "/safes"), ct);
        var lista = r.ValueKind == JsonValueKind.Array ? r : (r.TryGetProperty("data", out var d) ? d : r);
        if (lista.ValueKind == JsonValueKind.Array)
            foreach (var cofre in lista.EnumerateArray())
                if (HttpProvedor.Texto(cofre, "uuid_safe") is { Length: > 0 } uuid) return uuid;
        throw new ProvedorAssinaturaException("A conta da D4Sign não tem nenhum cofre. Crie um cofre ou informe o UUID dele na configuração.");
    }

    public async Task<EnvelopeCriado> CriarEnvelopeAsync(CredenciaisAssinatura c, PedidoEnvelope pedido, CancellationToken ct = default)
    {
        var cofre = Uri.EscapeDataString(await CofreAsync(c, ct));
        var upload = new HttpRequestMessage(HttpMethod.Post, Url(c, $"/documents/{cofre}/upload"));
        var arquivo = new ByteArrayContent(pedido.Pdf);
        arquivo.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        upload.Content = new MultipartFormDataContent { { arquivo, "file", pedido.NomeArquivo } };
        var enviado = await EnviarAsync(upload, ct);
        var uuid = HttpProvedor.Texto(Objeto(enviado), "uuid") ?? throw new ProvedorAssinaturaException("A D4Sign não devolveu o documento enviado.");
        var doc = Uri.EscapeDataString(uuid);

        // act "1" = assina; embed_methodauth "email" = autenticação pelo e-mail (CONFERIR os nomes dos campos).
        var signatarios = new JsonArray();
        foreach (var s in pedido.Signatarios)
            signatarios.Add(new JsonObject
            {
                ["email"] = s.Email, ["act"] = "1", ["foreign"] = "0", ["certificadoicp"] = "0", ["assinatura_presencial"] = "0",
                ["docauth"] = "0", ["docauthandselfie"] = "0", ["embed_methodauth"] = "email", ["embed_smsnumber"] = "",
            });
        var lista = await EnviarAsync(Json(c, HttpMethod.Post, $"/documents/{doc}/createlist", new JsonObject { ["signers"] = signatarios }), ct);

        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // CONFERIR: a resposta traz message[] com email e key_signer de cada signatário.
        if (lista.TryGetProperty("message", out var mensagens) && mensagens.ValueKind == JsonValueKind.Array)
            foreach (var m in mensagens.EnumerateArray())
                if (HttpProvedor.Texto(m, "email") is { Length: > 0 } email && HttpProvedor.Texto(m, "key_signer") is { Length: > 0 } chave)
                    ids[email.ToLowerInvariant()] = chave;

        if (!string.IsNullOrWhiteSpace(pedido.UrlWebhook))
            await EnviarAsync(Json(c, HttpMethod.Post, $"/documents/{doc}/webhooks", new JsonObject { ["url"] = pedido.UrlWebhook }), ct);

        await EnviarAsync(Json(c, HttpMethod.Post, $"/documents/{doc}/sendtosigner",
            new JsonObject { ["message"] = pedido.Mensagem ?? "", ["skip_email"] = "0", ["workflow"] = "0" }), ct);
        return new EnvelopeCriado(uuid, ids);
    }

    public async Task<SituacaoEnvelope> ConsultarAsync(CredenciaisAssinatura c, string envelopeId, CancellationToken ct = default)
    {
        var doc = Uri.EscapeDataString(envelopeId);
        var d = Objeto(await EnviarAsync(Json(c, HttpMethod.Get, $"/documents/{doc}"), ct));
        // statusId: 1 processando, 2 aguardando signatários, 3 aguardando assinaturas, 4 finalizado, 5 arquivado, 6 cancelado.
        var status = HttpProvedor.Texto(d, "statusId");
        var geral = status switch
        {
            "4" or "5" => StatusEnvelopeAssinatura.Concluido,
            "6" => StatusEnvelopeAssinatura.Cancelado,
            _ => StatusEnvelopeAssinatura.Aguardando,
        };

        var signatarios = new List<SituacaoSignatario>();
        try
        {
            // CONFERIR: GET /documents/{uuid}/list traz list[] com email, signed ("1" assinou) e a data da assinatura.
            var r = await EnviarAsync(Json(c, HttpMethod.Get, $"/documents/{doc}/list"), ct);
            if (r.TryGetProperty("list", out var lista) && lista.ValueKind == JsonValueKind.Array)
                foreach (var s in lista.EnumerateArray())
                    if (HttpProvedor.Texto(s, "email") is { Length: > 0 } email)
                    {
                        var assinou = HttpProvedor.Texto(s, "signed") == "1";
                        signatarios.Add(new SituacaoSignatario(email, assinou ? StatusSignatario.Assinado : StatusSignatario.Aguardando,
                            assinou ? HttpProvedor.Data(HttpProvedor.Texto(s, "signed_at") ?? HttpProvedor.Texto(s, "date_signed")) : null, null));
                    }
        }
        catch (ProvedorAssinaturaException) when (geral != StatusEnvelopeAssinatura.Aguardando) { /* o estado final basta */ }
        return new SituacaoEnvelope(geral, signatarios, null);
    }

    public async Task<byte[]> BaixarAssinadoAsync(CredenciaisAssinatura c, string envelopeId, CancellationToken ct = default)
    {
        // CONFERIR: POST /documents/{uuid}/download devolve { url, name } com um link temporário do PDF final.
        var r = Objeto(await EnviarAsync(Json(c, HttpMethod.Post, $"/documents/{Uri.EscapeDataString(envelopeId)}/download",
            new JsonObject { ["type"] = "PDF", ["language"] = "pt" }), ct));
        var url = HttpProvedor.Texto(r, "url") ?? throw new ProvedorAssinaturaException("A D4Sign ainda não disponibilizou o PDF assinado.");
        return await HttpProvedor.BaixarAsync(http, url, Nome, ct);
    }

    public async Task CancelarAsync(CredenciaisAssinatura c, string envelopeId, CancellationToken ct = default)
        => await EnviarAsync(Json(c, HttpMethod.Post, $"/documents/{Uri.EscapeDataString(envelopeId)}/cancel", new JsonObject()), ct);

    public async Task TestarConexaoAsync(CredenciaisAssinatura c, CancellationToken ct = default)
        => await EnviarAsync(Json(c, HttpMethod.Get, "/safes"), ct);

    /// <summary>Aviso da D4Sign: formulário (uuid, type_post, message) ou JSON com os mesmos campos.</summary>
    public EventoWebhookAssinatura? LerWebhook(byte[] corpo, string? contentType)
    {
        var texto = Encoding.UTF8.GetString(corpo);
        if (string.IsNullOrWhiteSpace(texto)) return null;
        try
        {
            if (texto.TrimStart().StartsWith('{'))
            {
                using var doc = JsonDocument.Parse(texto);
                var uuid = HttpProvedor.Achar(doc.RootElement, "uuid");
                return string.IsNullOrWhiteSpace(uuid) ? null : new EventoWebhookAssinatura(uuid, HttpProvedor.Achar(doc.RootElement, "type_post"), HttpProvedor.Achar(doc.RootElement, "message"));
            }
            var campos = System.Web.HttpUtility.ParseQueryString(texto);
            var id = campos["uuid"];
            return string.IsNullOrWhiteSpace(id) ? null : new EventoWebhookAssinatura(id, campos["type_post"], campos["message"]);
        }
        catch (JsonException) { return null; }
    }

    /// <summary>
    /// CONFERIR: a D4Sign envia o cabeçalho Content-Hmac ("sha256=" + hex) com o HMAC-SHA256 do UUID do documento,
    /// usando a cryptKey como chave. Se a conta tiver um segredo de webhook próprio, ele tem prioridade.
    /// </summary>
    public bool ValidarWebhook(CredenciaisAssinatura c, IReadOnlyDictionary<string, string> cabecalhos, byte[] corpo, EventoWebhookAssinatura evento)
    {
        var segredo = !string.IsNullOrWhiteSpace(c.SegredoWebhook) ? c.SegredoWebhook : c.ChaveSecreta;
        return !string.IsNullOrWhiteSpace(segredo)
            && cabecalhos.TryGetValue("Content-Hmac", out var assinatura)
            && HmacAssinatura.Confere(segredo, Encoding.UTF8.GetBytes(evento.EnvelopeId), assinatura);
    }
}
