using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.AspNetCore.OData.Query;
using Microsoft.AspNetCore.OData.Results;
using Microsoft.AspNetCore.OData.Routing.Controllers;

namespace AST.Comercial.Controllers;

/// <summary>Corpo opcional da ação Perder.</summary>
public record PerderNegocioRequest(long? MotivoPerdaId);

public class NegociosController(INegocioServico servico, IFluxoAprovacaoServico fluxos) : ODataController
{
    private static readonly System.Text.Json.JsonSerializerOptions OpcoesApi = new(System.Text.Json.JsonSerializerDefaults.Web);

    /// <summary>Pede a aprovação do negócio pela regra que se aplica (vale para ganhar). 422 se nenhuma se aplicar.</summary>
    [HttpPost("odata/Negocios({key})/SolicitarAprovacao")]
    public async Task<ActionResult> SolicitarAprovacao(long key, [FromBody] Application.Dtos.SolicitarAprovacaoRequest? corpo, CancellationToken ct)
    {
        try { return new JsonResult(await fluxos.SolicitarAprovacaoNegocioAsync(key, corpo?.Observacao, ct), OpcoesApi); }
        catch (KeyNotFoundException) { return NotFound(); }
    }

    [EnableQuery]
    public IQueryable<Negocio> Get() => servico.ObterTodos();

    [EnableQuery]
    // SingleResult (e não a entidade já materializada) para o [EnableQuery] aplicar $expand/$select no registro único.
    public SingleResult<Negocio> Get(long key) => SingleResult.Create(servico.ObterTodos().Where(n => n.Id == key));

    public async Task<ActionResult> Post([FromBody] Delta<Negocio> delta)
    {
        var resultado = await servico.CriarAsync(delta);
        return Created(resultado);
    }

    public async Task<ActionResult> Patch(long key, [FromBody] Delta<Negocio> delta)
    {
        var resultado = await servico.AtualizarAsync(key, delta);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    public async Task<ActionResult> Delete(long key)
    {
        var removido = await servico.RemoverAsync(key);
        return removido ? NoContent() : NotFound();
    }

    [HttpPost("odata/Negocios({key})/Ganhar")]
    public async Task<ActionResult> Ganhar(long key, CancellationToken cancellationToken)
    {
        try
        {
            await servico.GanharAsync(key, cancellationToken);
            return NoContent();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    /// <summary>Lista o que falta para ganhar o negócio (regras do funil). Usada pela confirmação da tela.</summary>
    [HttpGet("odata/Negocios({key})/PendenciasGanho")]
    public async Task<ActionResult> PendenciasGanho(long key, CancellationToken cancellationToken)
    {
        try
        {
            var pendencias = await servico.ObterPendenciasGanhoAsync(key, cancellationToken);
            var aprovacao = await fluxos.PendenciaAprovacaoNegocioAsync(key, cancellationToken);
            return Ok(new { pendencias, podeSolicitarAprovacao = aprovacao?.PodeSolicitar == true });
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost("odata/Negocios({key})/Perder")]
    public async Task<ActionResult> Perder(long key, [FromBody] PerderNegocioRequest? corpo, CancellationToken cancellationToken)
    {
        try
        {
            await servico.PerderAsync(key, corpo?.MotivoPerdaId, cancellationToken);
            return NoContent();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    [HttpPost("odata/Negocios({key})/Reabrir")]
    public async Task<ActionResult> Reabrir(long key, CancellationToken cancellationToken)
    {
        try
        {
            await servico.ReabrirAsync(key, cancellationToken);
            return NoContent();
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
    }

    [EnableQuery]
    [HttpGet("odata/Negocios@Status")]
    public IQueryable<StatusNegocio> ObterStatus() => servico.ObterStatus();

    [HttpPost("odata/Negocios@Status")]
    public async Task<ActionResult> CriarStatus([FromBody] Delta<StatusNegocio> delta, CancellationToken ct)
    {
        var resultado = await servico.CriarStatusAsync(delta, ct);
        return Created(resultado);
    }

    [HttpPatch("odata/Negocios@Status({key})")]
    public async Task<ActionResult> AtualizarStatus(long key, [FromBody] Delta<StatusNegocio> delta, CancellationToken ct)
    {
        var resultado = await servico.AtualizarStatusAsync(key, delta, ct);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    [HttpDelete("odata/Negocios@Status({key})")]
    public async Task<ActionResult> RemoverStatus(long key, CancellationToken ct)
    {
        var removido = await servico.RemoverStatusAsync(key, ct);
        return removido ? NoContent() : NotFound();
    }

    [EnableQuery]
    [HttpGet("odata/Negocios@MotivosPerda")]
    public IQueryable<MotivoPerda> ObterMotivosPerda() => servico.ObterMotivosPerda();

    [HttpPost("odata/Negocios@MotivosPerda")]
    public async Task<ActionResult> CriarMotivoPerda([FromBody] Delta<MotivoPerda> delta, CancellationToken ct)
    {
        var resultado = await servico.CriarMotivoPerdaAsync(delta, ct);
        return Created(resultado);
    }

    [HttpPatch("odata/Negocios@MotivosPerda({key})")]
    public async Task<ActionResult> AtualizarMotivoPerda(long key, [FromBody] Delta<MotivoPerda> delta, CancellationToken ct)
    {
        var resultado = await servico.AtualizarMotivoPerdaAsync(key, delta, ct);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    [HttpDelete("odata/Negocios@MotivosPerda({key})")]
    public async Task<ActionResult> RemoverMotivoPerda(long key, CancellationToken ct)
    {
        var removido = await servico.RemoverMotivoPerdaAsync(key, ct);
        return removido ? NoContent() : NotFound();
    }

    [EnableQuery]
    [HttpGet("odata/Negocios@Funis")]
    public IQueryable<Funil> ObterFunis() => servico.ObterFunis();

    [EnableQuery]
    [HttpGet("odata/Negocios@Etapas")]
    public IQueryable<EtapaFunil> ObterEtapas() => servico.ObterEtapas();
}
