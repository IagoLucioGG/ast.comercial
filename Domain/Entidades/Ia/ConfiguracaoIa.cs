using System.Runtime.Serialization;
using System.Text.Json.Serialization;

namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Configuração do Ast (assistente de IA) da empresa: um registro por empresa.
/// O provedor precisa ter API compatível com a da OpenAI (/chat/completions com "tools"):
/// OpenAI, Azure OpenAI, Google Gemini (endpoint OpenAI), Groq, OpenRouter, Ollama local etc.
/// Não é exposta pelo OData; só pelo AstController (somente administrador).
/// </summary>
public class ConfiguracaoIa : EntidadeBase
{
    public bool Habilitado { get; set; }

    /// <summary>URL base da API, ex.: https://api.openai.com/v1 (sem /chat/completions no fim).</summary>
    public string UrlBase { get; set; } = "https://api.openai.com/v1";

    /// <summary>Nome do modelo no provedor, ex.: gpt-4o-mini.</summary>
    public string Modelo { get; set; } = "gpt-4o-mini";

    /// <summary>Chave da API. Nunca sai pela API nem vai para a auditoria.</summary>
    [IgnoreDataMember]
    [JsonIgnore]
    public string? ChaveApi { get; set; }

    /// <summary>Limite de tokens de cada resposta do modelo.</summary>
    public int MaxTokensResposta { get; set; } = 800;
}
