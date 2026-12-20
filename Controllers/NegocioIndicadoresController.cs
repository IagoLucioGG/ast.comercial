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

    /// <summary>GET api/negocios/campos-card?ids=1,2&amp;campos=10,11: valores dos campos personalizados do card (até 500 negócios e 6 campos).</summary>
    [HttpGet("campos-card")]
    public async Task<ActionResult<IReadOnlyDictionary<long, IReadOnlyDictionary<long, string>>>> CamposCard([FromQuery] string? ids, [FromQuery] string? campos, CancellationToken ct)
    {
        static List<long> Ler(string? s) => (s ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => long.TryParse(x, out var n) ? n : 0).Where(n => n > 0).Distinct().ToList();
        var negocios = Ler(ids);
        var colunas = Ler(campos);
        if (negocios.Count > 500) throw new RegraNegocioException("Informe no máximo 500 negócios por consulta.");
        if (colunas.Count > Domain.Entidades.CamposCardFunil.Maximo) throw new RegraNegocioException($"Informe no máximo {Domain.Entidades.CamposCardFunil.Maximo} campos.");
        return Ok(await servico.CamposCardAsync(negocios, colunas, ct));
    }
    /// <summary>PUT api/negocios/{id}/etiquetas: substitui as etiquetas do negócio.</summary>
    [HttpPut("{id:long}/etiquetas")]
    public async Task<ActionResult<IReadOnlyList<EtiquetaResumoDto>>> DefinirEtiquetas(long id, [FromBody] DefinirEtiquetasRequest corpo, CancellationToken ct)
        => Ok(await servico.DefinirEtiquetasAsync(id, corpo.EtiquetaIds ?? [], ct));
}
