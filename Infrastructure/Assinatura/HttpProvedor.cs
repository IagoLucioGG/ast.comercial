using System.Globalization;
using System.Text.Json;
namespace AST.Comercial.Infrastructure.Assinatura;

/// <summary>Apoio dos adaptadores: envio com tratamento de erro padronizado e leitura tolerante de JSON.</summary>
internal static class HttpProvedor
{
    private const int LimitePdf = 50 * 1024 * 1024;

    /// <summary>Envia e devolve o JSON da resposta (objeto vazio se não houver corpo). Qualquer falha vira <see cref="ProvedorAssinaturaException"/>.</summary>
    public static async Task<JsonElement> EnviarJsonAsync(HttpClient http, HttpRequestMessage r, string provedor, CancellationToken ct)
    {
        string corpo;
        System.Net.HttpStatusCode status;
        try
        {
            using var resp = await http.SendAsync(r, ct);
            status = resp.StatusCode;
            corpo = await resp.Content.ReadAsStringAsync(ct);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ProvedorAssinaturaException($"A {provedor} demorou demais para responder. Tente de novo.");
        }
        catch (HttpRequestException e)
        {
            throw new ProvedorAssinaturaException($"Não foi possível falar com a {provedor}.", e);
        }
        if ((int)status is < 200 or >= 300)
            throw new ProvedorAssinaturaException($"A {provedor} recusou a requisição ({(int)status}){Detalhe(corpo)}.");
        if (string.IsNullOrWhiteSpace(corpo)) return JsonDocument.Parse("{}").RootElement.Clone();
        try { return JsonDocument.Parse(corpo).RootElement.Clone(); }
        catch (JsonException e) { throw new ProvedorAssinaturaException($"A {provedor} devolveu uma resposta que não é JSON.", e); }
    }

    /// <summary>Baixa um PDF de uma URL devolvida pelo provedor: só HTTPS, sem credenciais, no máximo 50 MB e precisa ser PDF.</summary>
    public static async Task<byte[]> BaixarAsync(HttpClient http, string url, string provedor, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            throw new ProvedorAssinaturaException($"A {provedor} devolveu um endereço de download inválido.");
        try
        {
            using var resp = await http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode) throw new ProvedorAssinaturaException($"O download do PDF assinado falhou ({(int)resp.StatusCode}).");
            if (resp.Content.Headers.ContentLength is > LimitePdf) throw new ProvedorAssinaturaException("O PDF assinado é maior que o limite aceito.");
            await using var s = await resp.Content.ReadAsStreamAsync(ct);
            using var ms = new MemoryStream();
            var buffer = new byte[81920];
            int n;
            while ((n = await s.ReadAsync(buffer, ct)) > 0)
            {
                ms.Write(buffer, 0, n);
                if (ms.Length > LimitePdf) throw new ProvedorAssinaturaException("O PDF assinado é maior que o limite aceito.");
            }
            var bytes = ms.ToArray();
            if (bytes.Length < 5 || bytes[0] != '%' || bytes[1] != 'P' || bytes[2] != 'D' || bytes[3] != 'F')
                throw new ProvedorAssinaturaException($"O arquivo baixado da {provedor} não é um PDF.");
            return bytes;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ProvedorAssinaturaException($"A {provedor} demorou demais para entregar o PDF assinado.");
        }
        catch (HttpRequestException e)
        {
            throw new ProvedorAssinaturaException($"Não foi possível baixar o PDF assinado da {provedor}.", e);
        }
    }

    /// <summary>Motivo curto da recusa, tirado de errors[].detail (JSON:API), message ou message_pt; nunca devolve o corpo inteiro.</summary>
    private static string Detalhe(string corpo)
    {
        try
        {
            using var doc = JsonDocument.Parse(corpo);
            var r = doc.RootElement;
            string? texto = null;
            if (r.ValueKind == JsonValueKind.Object)
            {
                if (r.TryGetProperty("errors", out var erros) && erros.ValueKind == JsonValueKind.Array && erros.GetArrayLength() > 0)
                    texto = Texto(erros[0], "detail") ?? Texto(erros[0], "title");
                texto ??= Texto(r, "message_pt") ?? Texto(r, "message") ?? Texto(r, "error");
            }
            return string.IsNullOrWhiteSpace(texto) ? "" : ": " + Cortar(texto!, 200);
        }
        catch (JsonException) { return ""; }
    }

    private static string Cortar(string s, int max) => s.Length <= max ? s : s[..max];

    /// <summary>Texto (ou número) no caminho indicado; null se faltar.</summary>
    public static string? Texto(JsonElement e, params string[] caminho)
    {
        foreach (var p in caminho)
        {
            if (e.ValueKind != JsonValueKind.Object || !e.TryGetProperty(p, out e)) return null;
        }
        return e.ValueKind switch
        {
            JsonValueKind.String => e.GetString(),
            JsonValueKind.Number => e.GetRawText(),
            _ => null,
        };
    }

    /// <summary>Primeiro valor de texto de uma propriedade com esse nome, em qualquer nível.</summary>
    public static string? Achar(JsonElement e, string nome)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var p in e.EnumerateObject())
                {
                    if (string.Equals(p.Name, nome, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(p.Value.GetString()))
                        return p.Value.GetString();
                    var r = Achar(p.Value, nome);
                    if (r is not null) return r;
                }
                break;
            case JsonValueKind.Array:
                foreach (var i in e.EnumerateArray())
                {
                    var r = Achar(i, nome);
                    if (r is not null) return r;
                }
                break;
        }
        return null;
    }

    public static string? AcharTexto(JsonElement e, string nome) => Achar(e, nome);

    /// <summary>Primeiro objeto com esse nome, em qualquer nível.</summary>
    public static JsonElement? AcharObjeto(JsonElement e, string nome)
    {
        switch (e.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var p in e.EnumerateObject())
                {
                    if (string.Equals(p.Name, nome, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Object) return p.Value;
                    var r = AcharObjeto(p.Value, nome);
                    if (r is not null) return r;
                }
                break;
            case JsonValueKind.Array:
                foreach (var i in e.EnumerateArray())
                {
                    var r = AcharObjeto(i, nome);
                    if (r is not null) return r;
                }
                break;
        }
        return null;
    }

    public static DateTime? Data(string? texto)
        => DateTimeOffset.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d.UtcDateTime : null;
}
