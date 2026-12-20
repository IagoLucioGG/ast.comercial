using AST.Comercial.Application.Documentos;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Controllers;

/// <summary>Modelos de documento que o usuário pode usar (pelas equipes dele e pelo funil do negócio), com o padrão marcado.</summary>
[ApiController]
[Authorize]
[Route("api/modelos-documento")]
public class ModelosDisponiveisController(AppDbContext db) : ControllerBase
{
    /// <summary>Por negócio (proposta nova) ou por proposta (o funil vem do negócio dela).</summary>
    [HttpGet("disponiveis")]
    public async Task<ActionResult<List<ModeloDisponivelDto>>> Disponiveis([FromQuery] long? negocioId, [FromQuery] long? propostaId, [FromQuery] string? tipo, CancellationToken ct)
    {
        var tipoProposta = TipoProposta.Proposta;
        if (!string.IsNullOrWhiteSpace(tipo) && !(Enum.TryParse(tipo, true, out tipoProposta) && Enum.IsDefined(tipoProposta)))
            return BadRequest(new { erro = "Tipo inválido: use Proposta ou Documento." });
        if (propostaId is { } pid)
        {
            var p = await db.Propostas.AsNoTracking().Where(x => x.Id == pid).Select(x => new { x.NegocioId, x.Tipo }).FirstOrDefaultAsync(ct);
            if (p is null) return NotFound();
            negocioId = p.NegocioId;
            tipoProposta = p.Tipo;
        }
        return await DisponibilidadeModelos.ListarAsync(db, await DisponibilidadeModelos.FunilDoNegocioAsync(db, negocioId, ct), tipoProposta, ct);
    }
}
