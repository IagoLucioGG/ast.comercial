using AST.Comercial.Application.Interfaces;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Produtos;

/// <summary>Preço de um produto: o da lista de preço padrão vigente (na moeda pedida) ou, na falta, o do cadastro.</summary>
public static class PrecosProduto
{
    public static async Task<PrecoSugeridoDto> ObterAsync(AppDbContext db, long produtoId, long? moedaId, CancellationToken ct)
    {
        var produto = await db.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == produtoId, ct)
            ?? throw new RegraNegocioException("O produto informado não existe.");
        var agora = DateTime.UtcNow;
        var candidatos = await db.ItensListaPreco.AsNoTracking()
            .Where(i => i.ProdutoId == produtoId && i.ListaPreco.Padrao && i.ListaPreco.Ativo
                && (i.ListaPreco.VigenciaInicio == null || i.ListaPreco.VigenciaInicio <= agora)
                && (i.ListaPreco.VigenciaFim == null || i.ListaPreco.VigenciaFim >= agora))
            .Select(i => new { i.Preco, i.ListaPrecoId, i.ListaPreco.Nome, i.ListaPreco.MoedaId })
            .ToListAsync(ct);
        // Lista em outra moeda que a do registro não serve (o preço estaria na moeda errada)
        var escolhido = candidatos
            .Where(c => c.MoedaId is null || moedaId is null || c.MoedaId == moedaId)
            .OrderByDescending(c => moedaId is not null && c.MoedaId == moedaId)
            .ThenBy(c => c.ListaPrecoId)
            .FirstOrDefault();
        return escolhido is null
            ? new PrecoSugeridoDto(produto.Preco, "Produto", null, null)
            : new PrecoSugeridoDto(escolhido.Preco, "ListaPreco", escolhido.ListaPrecoId, escolhido.Nome);
    }
}
