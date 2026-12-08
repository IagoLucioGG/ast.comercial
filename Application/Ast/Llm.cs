using System.Text.Json.Nodes;

namespace AST.Comercial.Application.Ast;

/// <summary>Dados de conexão com o provedor do modelo (vêm da ConfiguracaoIa da empresa).</summary>
public record ConexaoLlm(string UrlBase, string Modelo, string ChaveApi, int MaxTokens);

/// <summary>Pedido de execução de ferramenta feito pelo modelo.</summary>
public record ChamadaFerramenta(string Id, string Nome, string ArgumentosJson);

/// <summary>
/// Mensagem da conversa. Papel: system, user, assistant ou tool.
/// Mensagens "assistant" podem trazer chamadas de ferramenta; mensagens "tool" respondem a uma chamada (ChamadaId).
/// </summary>
public record MensagemLlm(string Papel, string? Conteudo, IReadOnlyList<ChamadaFerramenta>? Chamadas = null, string? ChamadaId = null)
{
    public static MensagemLlm Sistema(string texto) => new("system", texto);
    public static MensagemLlm Usuario(string texto) => new("user", texto);
    public static MensagemLlm Assistente(string? texto, IReadOnlyList<ChamadaFerramenta>? chamadas = null) => new("assistant", texto, chamadas);
    public static MensagemLlm Ferramenta(string chamadaId, string resultadoJson) => new("tool", resultadoJson, null, chamadaId);
}

/// <summary>Ferramenta oferecida ao modelo. Parametros é um JSON Schema (type: object).</summary>
public record FerramentaLlm(string Nome, string Descricao, JsonObject Parametros);

/// <summary>Resposta do modelo: texto final, ou chamadas de ferramenta a executar.</summary>
public record RespostaLlm(string? Texto, IReadOnlyList<ChamadaFerramenta> Chamadas, int? TokensUsados = null);

/// <summary>Cliente de um modelo de linguagem com suporte a ferramentas (function calling).</summary>
public interface IClienteLlm
{
    Task<RespostaLlm> ConversarAsync(ConexaoLlm conexao, IReadOnlyList<MensagemLlm> mensagens,
        IReadOnlyList<FerramentaLlm> ferramentas, CancellationToken ct = default);
}

/// <summary>Falha ao falar com o provedor do modelo (rede, chave inválida, limite de uso...).</summary>
public class FalhaLlmException(string mensagem) : Exception(mensagem);
