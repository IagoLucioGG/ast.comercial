using AST.Comercial.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

/// <summary>Negócios com atualização não lida (funis com "Destacar negócios com atualização não lida").</summary>
[ApiController]
[Route("api/negocios")]
public class NegocioLeituraController(INegocioLeituraServico servico) : ControllerBase
{
    /// <summary>GET api/negocios/nao-lidos?funilId=1: ids dos negócios com novidades para o usuário logado.</summary>
    [HttpGet("nao-lidos")]
    public async Task<ActionResult<IReadOnlyList<long>>> NaoLidos([FromQuery] long? funilId, CancellationToken ct)
        => Ok(await servico.NaoLidosAsync(funilId, ct));

    /// <summary>POST api/negocios/{id}/lido: o usuário abriu o negócio (detalhe ou painel lateral).</summary>
    [HttpPost("{id:long}/lido")]
    public async Task<IActionResult> MarcarLido(long id, CancellationToken ct)
    {
        await servico.MarcarLidoAsync(id, ct);
        return NoContent();
    }
}