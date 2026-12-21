using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AST.Comercial.Application.Ast;

namespace AST.Comercial.Infrastructure.Ast;

/// <summary>
/// Cliente para APIs compatíveis com o /chat/completions da OpenAI (com "tools").
/// Montagem do corpo e leitura da resposta são estáticas para poderem ser testadas sem rede.
/// </summary>
public class ClienteLlmOpenAiCompativel(HttpClient http) : IClienteLlm
{
    public async Task<RespostaLlm> ConversarAsync(ConexaoLlm conexao, IReadOnlyList<MensagemLlm> mensagens,
        IReadOnlyList<FerramentaLlm> ferramentas, CancellationToken ct = default)
    {
        var url = conexao.UrlBase.TrimEnd('/') + "/chat/completions";
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(MontarCorpo(conexao, mensagens, ferramentas).ToJsonString(), Encoding.UTF8, "application/json"),
        };
        if (!string.IsNullOrWhiteSpace(conexao.ChaveApi))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", conexao.ChaveApi);

        HttpResponseMessage resp;
        try
        {
            resp = await http.SendAsync(req, ct);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new FalhaLlmException("O provedor de IA demorou demais para responder.");
        }
        catch (HttpRequestException ex)
        {
            throw new FalhaLlmException($"Não foi possível conectar ao provedor de IA ({ex.Message}).");
        }

        using (resp)
        {
            var corpo = await resp.Content.ReadAsStringAsync(ct);
            if (!resp.IsSuccessStatusCode) throw new FalhaLlmException(MensagemDeErro(resp.StatusCode, corpo));
            return LerResposta(corpo);
        }
    }

    public static JsonObject MontarCorpo(ConexaoLlm conexao, IReadOnlyList<MensagemLlm> mensagens, IReadOnlyList<FerramentaLlm> ferramentas)
    {
        var msgs = new JsonArray();
        foreach (var m in mensagens)
        {
            var o = new JsonObject { ["role"] = m.Papel, ["content"] = m.Conteudo };
            if (m.Papel == "tool") o["tool_call_id"] = m.ChamadaId;
            if (m.Chamadas is { Count: > 0 })
            {
                o["tool_calls"] = new JsonArray(m.Chamadas.Select(c => (JsonNode)new JsonObject
                {
                    ["id"] = c.Id,
                    ["type"] = "function",
                    ["function"] = new JsonObject { ["name"] = c.Nome, ["arguments"] = c.ArgumentosJson },
                }).ToArray());
            }
            msgs.Add(o);
        }

        var corpo = new JsonObject
        {
            ["model"] = conexao.Modelo,
            ["messages"] = msgs,
            ["max_tokens"] = conexao.MaxTokens,
            ["temperature"] = 0.2,
        };
        if (ferramentas.Count > 0)
        {
            corpo["tools"] = new JsonArray(ferramentas.Select(f => (JsonNode)new JsonObject
            {
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = f.Nome,
                    ["description"] = f.Descricao,
                    ["parameters"] = f.Parametros.DeepClone(),
                },
            }).ToArray());
            corpo["tool_choice"] = "auto";
        }
        return corpo;
    }

    public static RespostaLlm LerResposta(string json)
    {
        JsonNode? raiz;
        try { raiz = JsonNode.Parse(json); }
        catch (JsonException) { throw new FalhaLlmException("O provedor de IA devolveu uma resposta inválida."); }

        var mensagem = (raiz?["choices"] is JsonArray { Count: > 0 } escolhas ? escolhas[0]?["message"] : null)
            ?? throw new FalhaLlmException("O provedor de IA devolveu uma resposta sem mensagem.");

        var chamadas = new List<ChamadaFerramenta>();
        if (mensagem["tool_calls"] is JsonArray lista)
        {
            foreach (var c in lista)
            {
                var nome = c?["function"]?["name"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(nome)) continue;
                var args = c?["function"]?["arguments"];
                var argsJson = args is JsonValue v && v.TryGetValue<string>(out var s) ? s : args?.ToJsonString() ?? "{}";
                var id = c?["id"]?.GetValue<string>() ?? $"chamada_{chamadas.Count + 1}";
                chamadas.Add(new ChamadaFerramenta(id, nome, string.IsNullOrWhiteSpace(argsJson) ? "{}" : argsJson));
            }
        }

        string? texto = null;
        var conteudo = mensagem["content"];
        if (conteudo is JsonValue cv && cv.TryGetValue<string>(out var t)) texto = t;
        else if (conteudo is JsonArray partes)
            texto = string.Concat(partes.Select(p => p?["text"]?.GetValue<string>() ?? ""));

        int? tokens = raiz?["usage"]?["total_tokens"] is JsonValue u && u.TryGetValue<int>(out var n) ? n : null;
        return new RespostaLlm(texto, chamadas, tokens);
    }

    /// <summary>Mensagem legível para o usuário, sem repetir a chave nem o corpo inteiro.</summary>
    public static string MensagemDeErro(HttpStatusCode status, string corpo)
    {
        string? detalhe = null;
        try { detalhe = JsonNode.Parse(corpo)?["error"]?["message"]?.GetValue<string>(); } catch (JsonException) { }
        if (detalhe is { Length: > 200 }) detalhe = detalhe[..200] + "…";

        var motivo = status switch
        {
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "a chave da API foi recusada",
            HttpStatusCode.NotFound => "a URL ou o modelo não foram encontrados",
            HttpStatusCode.TooManyRequests => "o limite de uso do provedor foi atingido",
            _ => $"o provedor respondeu {(int)status}",
        };
        return detalhe is null ? $"Falha na IA: {motivo}." : $"Falha na IA: {motivo} ({detalhe}).";
    }
}
