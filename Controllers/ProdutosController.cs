using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Produtos;
using AST.Comercial.Domain.Entidades;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.AspNetCore.OData.Query;
using Microsoft.AspNetCore.OData.Routing.Controllers;

namespace AST.Comercial.Controllers;

public class ProdutosController(IProdutoServico servico) : ODataController
{
    [EnableQuery]
    public IQueryable<Produto> Get()
    {
        // Filtros dos campos marcados "Usar como filtro de produto": ?campo=12:5&campo=13:true
        var filtros = Request.Query["campo"].Where(f => !string.IsNullOrWhiteSpace(f)).Select(f => f!).ToList();
        return filtros.Count == 0 ? servico.ObterTodos() : servico.ObterTodos(filtros);
    }

    [EnableQuery]
    public async Task<ActionResult<Produto>> Get(long key)
    {
        var resultado = await servico.ObterPorIdAsync(key);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    public async Task<ActionResult> Post([FromBody] Delta<Produto> delta, CancellationToken ct)
    {
        var resultado = await servico.CriarAsync(delta, ct);
        return Created(resultado);
    }

    public async Task<ActionResult> Patch(long key, [FromBody] Delta<Produto> delta, CancellationToken ct)
    {
        var resultado = await servico.AtualizarAsync(key, delta, ct);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    public async Task<ActionResult> Delete(long key, CancellationToken ct)
    {
        var removido = await servico.RemoverAsync(key, ct);
        return removido ? NoContent() : NotFound();
    }

    [EnableQuery]
    [HttpGet("odata/Produtos@Familias")]
    public IQueryable<FamiliaProduto> ObterFamilias() => servico.ObterFamilias();

    [HttpPost("odata/Produtos@Familias")]
    public async Task<ActionResult> CriarFamilia([FromBody] Delta<FamiliaProduto> delta, CancellationToken ct)
    {
        var resultado = await servico.CriarFamiliaAsync(delta, ct);
        return Created(resultado);
    }

    [HttpPatch("odata/Produtos@Familias({key})")]
    public async Task<ActionResult> AtualizarFamilia(long key, [FromBody] Delta<FamiliaProduto> delta, CancellationToken ct)
    {
        var resultado = await servico.AtualizarFamiliaAsync(key, delta, ct);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    [HttpDelete("odata/Produtos@Familias({key})")]
    public async Task<ActionResult> RemoverFamilia(long key, CancellationToken ct)
    {
        var removido = await servico.RemoverFamiliaAsync(key, ct);
        return removido ? NoContent() : NotFound();
    }

    [EnableQuery]
    [HttpGet("odata/Produtos@Grupos")]
    public IQueryable<GrupoProduto> ObterGrupos() => servico.ObterGrupos();

    [HttpPost("odata/Produtos@Grupos")]
    public async Task<ActionResult> CriarGrupo([FromBody] Delta<GrupoProduto> delta, CancellationToken ct)
    {
        var resultado = await servico.CriarGrupoAsync(delta, ct);
        return Created(resultado);
    }

    [HttpPatch("odata/Produtos@Grupos({key})")]
    public async Task<ActionResult> AtualizarGrupo(long key, [FromBody] Delta<GrupoProduto> delta, CancellationToken ct)
    {
        var resultado = await servico.AtualizarGrupoAsync(key, delta, ct);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    [HttpDelete("odata/Produtos@Grupos({key})")]
    public async Task<ActionResult> RemoverGrupo(long key, CancellationToken ct)
    {
        var removido = await servico.RemoverGrupoAsync(key, ct);
        return removido ? NoContent() : NotFound();
    }

    /// <summary>Estrutura do kit (grupos e partes). PUT substitui tudo; sem ciclos (o servidor recusa).</summary>
    [HttpGet("odata/Produtos@Kit({key})")]
    public async Task<ActionResult> ObterKit(long key, CancellationToken ct) => Ok(await servico.ObterKitAsync(key, ct));

    [HttpPut("odata/Produtos@Kit({key})")]
    public async Task<ActionResult> SalvarKit(long key, [FromBody] KitEntrada? corpo, CancellationToken ct)
    {
        if (corpo is null) return BadRequest(new { erro = "Informe a estrutura do kit.", status = 400 });
        return Ok(await servico.SalvarKitAsync(key, corpo, ct));
    }

    [HttpGet("odata/Produtos@Categorias")]
    public ActionResult ObterCategorias()
    {
        var valores = Enum.GetNames<CategoriaProduto>().Select((nome, i) => new { Id = i, Nome = nome });
        return Ok(valores);
    }
}
