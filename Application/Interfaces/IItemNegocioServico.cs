using AST.Comercial.Application.Produtos;
using AST.Comercial.Domain.Entidades;
using Microsoft.AspNetCore.OData.Deltas;

namespace AST.Comercial.Application.Interfaces;

/// <summary>Preço sugerido de um produto: da lista de preço padrão vigente ou, na falta, do cadastro do produto.</summary>
public record PrecoSugeridoDto(decimal Preco, string Origem, long? ListaPrecoId, string? ListaPrecoNome);

/// <summary>Resultado de "atualizar valor do negócio pela soma dos itens".</summary>
public record ValorPelosItensDto(long NegocioId, decimal Valor, long? MoedaId, int QuantidadeItens);

/// <summary>Kit no negócio: <c>Partes</c> são ids de ParteKit escolhidos (vazio = padrão do kit, se não houver escolha a fazer).</summary>
public record NovoItemKit(long NegocioId, long ProdutoId, decimal? Quantidade, decimal? Desconto, decimal? PrecoUnitario, string? Descricao, List<long>? Partes);

public interface IItemNegocioServico
{
    IQueryable<ItemNegocio> ObterTodos();
    Task<ItemNegocio> CriarAsync(Delta<ItemNegocio> delta, CancellationToken ct = default);
    Task<ItemNegocio> CriarKitAsync(NovoItemKit dados, CancellationToken ct = default);
    Task<ItemNegocio?> DefinirPartesAsync(long id, IReadOnlyCollection<long> partes, CancellationToken ct = default);
    Task<List<ParteItemDto>> ObterPartesAsync(long negocioId, CancellationToken ct = default);
    Task<ItemNegocio?> AtualizarAsync(long id, Delta<ItemNegocio> delta, CancellationToken ct = default);
    Task<bool> RemoverAsync(long id, CancellationToken ct = default);
    Task ReordenarAsync(long negocioId, IReadOnlyList<long> ids, CancellationToken ct = default);
    Task<ValorPelosItensDto> AtualizarValorPelosItensAsync(long negocioId, CancellationToken ct = default);
    Task<PrecoSugeridoDto> ObterPrecoSugeridoAsync(long produtoId, long? negocioId, CancellationToken ct = default);
}
