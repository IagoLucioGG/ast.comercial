using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

/// <summary>
/// Prefixo e próximo número das propostas e documentos (Configurações → Propostas e vendas).
/// Consulta: quem está logado; alteração: só o administrador (MapaPermissaoRotas).
/// </summary>
[ApiController]
[Route("api/numeracao-propostas")]
public class NumeracaoPropostasController(IPropostaServico servico) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> Listar(CancellationToken ct) => Ok(await servico.ListarNumeracaoAsync(ct));

    [HttpPut]
    public async Task<ActionResult> Definir([FromBody] NumeracaoPropostaDto? corpo, CancellationToken ct)
        => corpo is null
            ? BadRequest(new { erro = "Corpo da requisição inválido.", status = 400 })
            : Ok(await servico.DefinirNumeracaoAsync(corpo, ct));
}
