using AST.Comercial.Application.Campos;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

/// <summary>Idioma da conta (pt-BR, en-US ou es) para a tela escolher o título dos campos. Ver <see cref="IdiomaConta"/>.</summary>
[ApiController]
[Authorize]
[Route("api/idioma-conta")]
public class IdiomaContaController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> Obter(CancellationToken ct)
        => Ok(new { idioma = await IdiomaConta.ObterAsync(db, db.EmpresaIdAtual, ct) });
}
