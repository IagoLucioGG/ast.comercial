using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AST.Comercial.Application.Dtos;

namespace AST.Comercial.Application.IntegracoesProntas;

/// <summary>Um lead do JSON de conversão do RD Station, com os campos que o sistema usa diretamente.</summary>
public sealed record LeadRd(JsonElement Dados, string? IdLead, string? Email, string? Nome, string? IdentificadorConversao, string? ConversaoEm, string? OrigemConversao);

/// <summary>
/// Leitura do JSON de conversão do RD Station Marketing. TODO o conhecimento do formato fica aqui, para conferir
/// com um payload real sem mexer no resto. Formato assumido (webhook "Conversão" do RD):
/// <code>{ "leads": [ { "id", "uuid", "email", "name", "company", "job_title", "personal_phone", "mobile_phone",
///   "city", "state", "website", "tags": [], "custom_fields": { "nome": "valor" },
///   "first_conversion": { "content": { "identifier": "...", ... }, "created_at": "...", "source": "..." },
///   "last_conversion":  { "content": { "identifier": "...", ... }, "created_at": "...", "source": "..." } } ] }</code>
/// Também aceita um lead solto ou uma lista na raiz.
/// </summary>
public static class RdStationPayload
{
    public const int MaxLeadsPorEnvio = 50;
    public const int MaxTamanhoCampo = 2000;

    /// <summary>Campos do lead que o admin pode escolher como origem do mapeamento (caminhos do JSON do RD).</summary>
    public static readonly IReadOnlyList<OpcaoRdDto> Origens =
    [
        new("name", "Nome"), new("email", "E-mail"), new("personal_phone", "Telefone pessoal"), new("mobile_phone", "Celular"),
        new("company", "Empresa"), new("job_title", "Cargo"), new("city", "Cidade"), new("state", "Estado"),
        new("website", "Site"), new("bio", "Bio"), new("tags", "Tags"), new("lead_stage", "Estágio do lead"),
        new("last_conversion.content.identifier", "Identificador da última conversão"),
        new("last_conversion.source", "Origem da última conversão"),
        new("first_conversion.content.identifier", "Identificador da primeira conversão"),
        new("first_conversion.source", "Origem da primeira conversão"),
        new("public_url", "Link do lead no RD"),
    ];

    /// <summary>Mapeamento usado quando o admin não configura nenhum.</summary>
    public static readonly IReadOnlyList<MapeamentoRdDto> Padrao =
    [
        new("name", "PessoaContato.Nome"), new("email", "PessoaContato.Email"), new("personal_phone", "PessoaContato.Telefone"),
        new("job_title", "PessoaContato.Cargo"), new("company", "Cliente.Nome"), new("city", "Cliente.Cidade"),
        new("state", "Cliente.Estado"), new("website", "Cliente.Site"),
    ];

    /// <summary>Leads do corpo, ou erro quando o formato não é reconhecido.</summary>
    public static List<LeadRd>? Ler(JsonElement raiz, out string? erro)
    {
        erro = null;
        IEnumerable<JsonElement> itens;
        if (raiz.ValueKind == JsonValueKind.Object && raiz.TryGetProperty("leads", out var leads) && leads.ValueKind == JsonValueKind.Array)
            itens = leads.EnumerateArray();
        else if (raiz.ValueKind == JsonValueKind.Array)
            itens = raiz.EnumerateArray();
        else if (raiz.ValueKind == JsonValueKind.Object && (raiz.TryGetProperty("email", out _) || raiz.TryGetProperty("uuid", out _)))
            itens = [raiz];
        else { erro = "Formato não reconhecido: esperado { \"leads\": [...] }."; return null; }

        var lista = new List<LeadRd>();
        foreach (var l in itens)
        {
            if (l.ValueKind != JsonValueKind.Object) continue;
            if (lista.Count >= MaxLeadsPorEnvio) { erro = $"No máximo {MaxLeadsPorEnvio} leads por envio."; return null; }
            lista.Add(new LeadRd(
                l.Clone(),
                Texto(l, "uuid") ?? Texto(l, "id"),
                Texto(l, "email")?.Trim(),
                Texto(l, "name")?.Trim(),
                Texto(l, "last_conversion.content.identifier") ?? Texto(l, "last_conversion.content.conversion_identifier"),
                Texto(l, "last_conversion.created_at"),
                Texto(l, "last_conversion.source")));
        }
        if (lista.Count == 0) { erro = "Nenhum lead no envio."; return null; }
        return lista;
    }

    /// <summary>Chave de idempotência: lead (uuid ou id) + conversão. Sem id, usa o e-mail; sem nada, o hash do JSON.</summary>
    public static string ChaveIdempotencia(LeadRd lead)
    {
        var quem = lead.IdLead ?? lead.Email?.ToLowerInvariant();
        var conversao = $"{lead.IdentificadorConversao}@{lead.ConversaoEm}";
        var chave = quem is null
            ? "h:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(lead.Dados.GetRawText())))[..32]
            : $"{quem}|{conversao}";
        return chave.Length > 300 ? chave[..300] : chave;
    }

    /// <summary>Valor no caminho "a.b.c" do lead. Lista vira texto separado por vírgula; objeto não vale.</summary>
    public static JsonElement? Obter(JsonElement lead, string caminho)
    {
        var atual = lead;
        foreach (var parte in caminho.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (atual.ValueKind != JsonValueKind.Object || !atual.TryGetProperty(parte, out var prox)) return null;
            atual = prox;
        }
        switch (atual.ValueKind)
        {
            case JsonValueKind.Null or JsonValueKind.Undefined or JsonValueKind.Object:
                return null;
            case JsonValueKind.Array:
                var partes = atual.EnumerateArray().Where(e => e.ValueKind is JsonValueKind.String or JsonValueKind.Number)
                    .Select(e => e.ValueKind == JsonValueKind.String ? e.GetString() : e.GetRawText()).Where(s => !string.IsNullOrWhiteSpace(s));
                var junto = string.Join(", ", partes);
                return junto.Length == 0 ? null : JsonSerializer.SerializeToElement(junto);
            case JsonValueKind.String:
                return string.IsNullOrWhiteSpace(atual.GetString()) ? null : atual;
            default:
                return atual;
        }
    }

    public static string? Texto(JsonElement lead, string caminho)
    {
        if (Obter(lead, caminho) is not { } v) return null;
        var t = v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText();
        t = t?.Trim();
        if (string.IsNullOrEmpty(t)) return null;
        return t.Length > MaxTamanhoCampo ? t[..MaxTamanhoCampo] : t;
    }

    /// <summary>Caminho de origem aceito no mapeamento (sem colchetes, curingas ou textos enormes).</summary>
    public static bool OrigemValida(string? origem)
        => !string.IsNullOrWhiteSpace(origem) && origem.Length <= 100 && origem.All(c => char.IsLetterOrDigit(c) || c is '_' or '.' or '-' or ' ')
           && !origem.StartsWith('.') && !origem.EndsWith('.') && !origem.Contains("..");
}
