using System.Text.Json;
using AST.Comercial.Application;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

public record SalvarValoresCampoRequest(Dictionary<string, JsonElement>? Valores);

/// <summary>
/// Valores dos campos personalizados de um registro.
/// GET  api/valores-campo/{entidade}/{id}  → { "campoId": valor }
/// PUT  api/valores-campo/{entidade}/{id}  → corpo { "valores": { "campoId": valor } }; valor vazio limpa o campo.
/// </summary>
[ApiController]
[Route("api/valores-campo/{entidade}/{registroId:long}")]
public class ValoresCampoRegistroController(IValorCampoRegistroServico servico) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> Obter(string entidade, long registroId, CancellationToken ct)
    {
        var alvo = Entidade(entidade);
        return Ok(await servico.ObterAsync(alvo, registroId, ct));
    }

    [HttpPut]
    public async Task<ActionResult> Salvar(string entidade, long registroId, [FromBody] SalvarValoresCampoRequest corpo, CancellationToken ct)
    {
        var alvo = Entidade(entidade);
        var valores = new Dictionary<long, JsonElement>();
        foreach (var (chave, valor) in corpo.Valores ?? [])
        {
            if (!long.TryParse(chave, out var campoId))
                throw new RegraNegocioException($"Identificador de campo inválido: {chave}.");
            valores[campoId] = valor;
        }
        await servico.SalvarAsync(alvo, registroId, valores, ct);
        return NoContent();
    }

    private static EntidadeAlvo Entidade(string nome)
        => Enum.TryParse<EntidadeAlvo>(nome, ignoreCase: true, out var alvo)
            ? alvo
            : throw new RegraNegocioException($"Entidade desconhecida: {nome}.");
}
