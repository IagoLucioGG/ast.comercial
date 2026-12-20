using AST.Comercial.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

/// <summary>
/// Listas de opções reutilizáveis (Configurações &gt; Campos &gt; Listas de opções). Leitura aberta (as telas de campos
/// precisam dos nomes); criar, alterar e excluir seguem a permissão de Campos (MapaPermissaoRotas).
/// </summary>
[ApiController]
[Route("api/listas-opcoes")]
public class ListasOpcoesController(IListaOpcoesServico servico) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<ListaOpcoesDto>>> Listar(CancellationToken ct) => Ok(await servico.ListarAsync(ct));

    [HttpGet("{id:long}")]
    public async Task<ActionResult<ListaOpcoesDto>> Obter(long id, CancellationToken ct)
        => await servico.ObterAsync(id, ct) is { } l ? Ok(l) : NotFound(new { erro = "Lista não encontrada.", status = 404 });

    [HttpPost]
    public async Task<ActionResult<ListaOpcoesDto>> Criar([FromBody] ListaOpcoesRequest corpo, CancellationToken ct)
    {
        var lista = await servico.CriarAsync(corpo, ct);
        return Created($"api/listas-opcoes/{lista.Id}", lista);
    }

    [HttpPut("{id:long}")]
    public async Task<ActionResult<ListaOpcoesDto>> Atualizar(long id, [FromBody] ListaOpcoesRequest corpo, CancellationToken ct)
        => await servico.AtualizarAsync(id, corpo, ct) is { } l ? Ok(l) : NotFound(new { erro = "Lista não encontrada.", status = 404 });

    [HttpDelete("{id:long}")]
    public async Task<IActionResult> Remover(long id, CancellationToken ct)
        => await servico.RemoverAsync(id, ct) ? NoContent() : NotFound(new { erro = "Lista não encontrada.", status = 404 });
}
