using AST.Comercial.Application;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

/// <summary>
/// Mesclagem de duplicados: api/mesclagem/{clientes|contatos|negocios}. A matriz de permissões trata todas as rotas
/// como a ação "Mesclar" da entidade (MapaPermissaoRotas); o serviço confere de novo.
/// </summary>
[ApiController]
[Route("api/mesclagem")]
public class MesclagemController(IMesclagemServico servico) : ControllerBase
{
    private static EntidadeAlvo Tipo(string recurso) => recurso.ToLowerInvariant() switch
    {
        "clientes" => EntidadeAlvo.Cliente,
        "contatos" => EntidadeAlvo.PessoaContato,
        "negocios" => EntidadeAlvo.Negocio,
        _ => throw new KeyNotFoundException("Recurso de mesclagem não encontrado."),
    };

    /// <summary>Campos lado a lado e vínculos que seriam movidos. Não grava nada.</summary>
    [HttpGet("{recurso}/comparar")]
    public async Task<ActionResult<ComparacaoMesclagemDto>> Comparar(string recurso, [FromQuery] long mantemId, [FromQuery] long removeId, CancellationToken ct)
        => Ok(await servico.CompararAsync(Tipo(recurso), mantemId, removeId, ct));

    [HttpPost("{recurso}")]
    public async Task<ActionResult<ResultadoMesclagemDto>> Mesclar(string recurso, [FromBody] MesclarRequest? corpo, CancellationToken ct)
    {
        if (corpo is null || corpo.MantemId <= 0 || corpo.RemoveId <= 0)
            throw new RegraNegocioException("Informe o registro que fica e o que sai.");
        return Ok(await servico.MesclarAsync(Tipo(recurso), corpo, ct));
    }

    /// <summary>Grupos de possíveis duplicados (clientes e contatos), paginados.</summary>
    [HttpGet("{recurso}/duplicados")]
    public async Task<ActionResult<PaginaDuplicadosDto>> Duplicados(string recurso, [FromQuery] string? criterio, [FromQuery] int pagina = 1, [FromQuery] int tamanho = 20, CancellationToken ct = default)
        => Ok(await servico.ListarDuplicadosAsync(Tipo(recurso), criterio, pagina, tamanho, ct));
}
