using AST.Comercial.Application.Documentos;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

/// <summary>Campos que os modelos de documento podem usar (editor de modelos).</summary>
[ApiController]
[Authorize]
[Route("api/campos-documento")]
public class CamposDocumentoController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<GrupoCatalogoDto>>> Listar(CancellationToken ct)
        => await CatalogoCamposDocumento.ListarAsync(db, ct);
}
