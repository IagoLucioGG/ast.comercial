using AST.Comercial.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

public record DefinirColaboradoresRequest(List<long>? UsuarioIds);

/// <summary>
/// Colaboradores de negócios e clientes. A matriz de permissões trata GET como Ver e PUT como Editar
/// da entidade (subrecurso do registro em MapaPermissaoRotas).
/// </summary>
[ApiController]
[Route("api")]
public class ColaboradoresController(IColaboradorServico servico) : ControllerBase
{
    [HttpGet("negocios/{id:long}/colaboradores")]
    public async Task<ActionResult<IReadOnlyList<ColaboradorDto>>> DoNegocio(long id, CancellationToken ct)
        => Ok(await servico.ListarDoNegocioAsync(id, ct));

    [HttpPut("negocios/{id:long}/colaboradores")]
    public async Task<ActionResult<IReadOnlyList<ColaboradorDto>>> DefinirDoNegocio(long id, [FromBody] DefinirColaboradoresRequest corpo, CancellationToken ct)
        => Ok(await servico.DefinirDoNegocioAsync(id, corpo.UsuarioIds ?? [], ct));

    [HttpGet("clientes/{id:long}/colaboradores")]
    public async Task<ActionResult<IReadOnlyList<ColaboradorDto>>> DoCliente(long id, CancellationToken ct)
        => Ok(await servico.ListarDoClienteAsync(id, ct));

    [HttpPut("clientes/{id:long}/colaboradores")]
    public async Task<ActionResult<IReadOnlyList<ColaboradorDto>>> DefinirDoCliente(long id, [FromBody] DefinirColaboradoresRequest corpo, CancellationToken ct)
        => Ok(await servico.DefinirDoClienteAsync(id, corpo.UsuarioIds ?? [], ct));
}
