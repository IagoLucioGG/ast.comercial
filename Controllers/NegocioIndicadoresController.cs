using AST.Comercial.Application;
using AST.Comercial.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

public record DefinirEtiquetasRequest(List<long>? EtiquetaIds);

/// <summary>Indicadores dos cards do funil (saúde, próxima atividade, etiquetas) e etiquetas do negócio.</summary>
[ApiController]
[Route("api/negocios")]
public class NegocioIndicadoresController(IIndicadoresNegocioServico servico) : ControllerBase
{
    /// <summary>GET api/negocios/indicadores?ids=1,2,3 (até 500 ids).</summary>
    [HttpGet("indicadores")]
    public async Task<ActionResult<IReadOnlyList<IndicadorNegocioDto>>> Indicadores([FromQuery] string? ids, CancellationToken ct)
    {
        var lista = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => long.TryParse(s, out var n) ? n : 0).Where(n => n > 0).Distinct().ToList();
        if (lista.Count > 500) throw new RegraNegocioException("Informe no máximo 500 negócios por consulta.");
        return Ok(await servico.ObterAsync(lista, ct));
    }

    /// <summary>PUT api/negocios/{id}/etiquetas: substitui as etiquetas do negócio.</summary>
    [HttpPut("{id:long}/etiquetas")]
    public async Task<ActionResult<IReadOnlyList<EtiquetaResumoDto>>> DefinirEtiquetas(long id, [FromBody] DefinirEtiquetasRequest corpo, CancellationToken ct)
        => Ok(await servico.DefinirEtiquetasAsync(id, corpo.EtiquetaIds ?? [], ct));
}
