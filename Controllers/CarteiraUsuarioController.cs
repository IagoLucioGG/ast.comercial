using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

/// <summary>
/// Carteira do usuário (o que ele tem em andamento) e transferência para outro usuário, usada ao inativar.
/// As duas rotas exigem Editar em Usuários (MapaPermissaoRotas): administrador ou quem gerencia usuários.
/// </summary>
[ApiController]
[Route("api/usuarios/{id:long}")]
public class CarteiraUsuarioController(ICarteiraUsuarioServico servico) : ControllerBase
{
    [HttpGet("carteira")]
    public async Task<ActionResult<CarteiraUsuarioDto>> Obter(long id, CancellationToken ct)
    {
        var carteira = await servico.ObterAsync(id, ct);
        return carteira is null ? NotFound(new { erro = "Usuário não encontrado.", status = 404 }) : Ok(carteira);
    }

    [HttpPost("transferir-carteira")]
    public async Task<ActionResult<ResultadoTransferenciaDto>> Transferir(long id, [FromBody] TransferirCarteiraRequest pedido, CancellationToken ct)
    {
        var resultado = await servico.TransferirAsync(id, pedido, ct);
        return resultado is null ? NotFound(new { erro = "Usuário não encontrado.", status = 404 }) : Ok(resultado);
    }
}
