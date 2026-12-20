using System.Text.Json;
using System.Text.Json.Nodes;

namespace AST.Comercial.Application.Campos;

/// <summary>
/// Troca, no JSON da auditoria (<c>RegistroAlteracao.DadosAntes/DadosDepois</c>), os valores dos campos marcados como dado pessoal.
/// Formatos que o auditor grava: objeto simples (valores do registro), <c>{ "Entidade": {...}, "Relacionados": [ValorCampo...] }</c>
/// ou lista de <c>ValorCampo</c> (alteração só em campos personalizados). Valor de campo personalizado é uma linha com <c>CampoChave</c>.
/// Função pura, usada na anonimização (definitiva) e testada à parte.
/// </summary>
public static class MascaraAuditoria
{
    public const string Marcador = "[ANONIMIZADO]";

    private static readonly string[] ColunasTexto =
    [
        "ValorTexto", "ValorTextoGrande", "OpcaoValorNome", "UsuarioValorNome", "UsuarioValorAvatarUrl", "ProdutoValorNome",
        "ClienteValorNome", "ClienteValorDocumento", "AnexoValorNome",
    ];

    private static readonly string[] ColunasOutras =
    [
        "ValorInteiro", "ValorDecimal", "ValorDataHora", "ValorBooleano", "OpcaoValorId", "ReferenciaValorId", "UsuarioValorId",
        "ProdutoValorId", "ClienteValorId", "MoedaValorId", "AnexoValorId",
    ];

    /// <summary>Devolve o JSON com os campos marcados trocados pelo marcador (texto) ou vazios (demais tipos). JSON inválido volta como veio.</summary>
    public static string? Anonimizar(string? json, IReadOnlySet<string> propriedades, IReadOnlySet<string> chavesPersonalizadas)
    {
        if (string.IsNullOrWhiteSpace(json)) return json;
        JsonNode? raiz;
        try { raiz = JsonNode.Parse(json); }
        catch (JsonException) { return json; }
        switch (raiz)
        {
            case JsonObject o when o["Entidade"] is JsonObject entidade && o["Relacionados"] is JsonArray relacionados:
                Propriedades(entidade, propriedades);
                foreach (var item in relacionados) Relacionado(item, chavesPersonalizadas);
                break;
            case JsonObject o when o.ContainsKey("CampoChave"):
                Relacionado(o, chavesPersonalizadas);
                break;
            case JsonObject o:
                Propriedades(o, propriedades);
                break;
            case JsonArray lista:
                foreach (var item in lista) Relacionado(item, chavesPersonalizadas);
                break;
        }
        return raiz!.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
    }

    private static void Propriedades(JsonObject o, IReadOnlySet<string> propriedades)
    {
        foreach (var nome in propriedades)
            if (o.ContainsKey(nome)) o[nome] = Substituto(o[nome]);
    }

    private static JsonNode? Substituto(JsonNode? atual)
        => atual is JsonValue v && v.TryGetValue<string>(out _) ? JsonValue.Create(Marcador) : null;

    private static void Relacionado(JsonNode? item, IReadOnlySet<string> chaves)
    {
        if (item is not JsonObject o || o["CampoChave"] is not JsonValue chave || !chave.TryGetValue<string>(out var c) || !chaves.Contains(c)) return;
        foreach (var coluna in ColunasTexto)
            if (o.ContainsKey(coluna)) o[coluna] = Substituto(o[coluna]);
        foreach (var coluna in ColunasOutras)
            if (o.ContainsKey(coluna)) o[coluna] = null;
        if (o.ContainsKey("OpcoesValorIds")) o["OpcoesValorIds"] = new JsonArray();
    }
}
