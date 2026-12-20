namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Produto/Serviço que pode ser vinculado a negócios
/// </summary>
public class Produto : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;
    public string? Descricao { get; set; }
    public string? Codigo { get; set; }
    public decimal Preco { get; set; }
    public decimal? PrecoCusto { get; set; }
    public string? Unidade { get; set; }
    public CategoriaProduto Categoria { get; set; }
    public bool Disponivel { get; set; } = true;

    public long? FamiliaProdutoId { get; set; }
    public FamiliaProduto? FamiliaProduto { get; set; }

    public long? GrupoProdutoId { get; set; }
    public GrupoProduto? GrupoProduto { get; set; }

    public long? MoedaId { get; set; }
    /// <summary>Kit: o produto é composto por partes (ver <see cref="ParteKit"/>).</summary>
    public bool EhKit { get; set; }
    /// <summary>Kit: o preço do item é a soma das partes escolhidas (com lista de preço). Desligado = preço do próprio kit.</summary>
    public bool PrecoPelasPartes { get; set; }

    public ICollection<ValorCampo> OutrasPropriedades { get; set; } = [];
    public ICollection<ItemListaPreco> ItensListaPreco { get; set; } = [];
}

public enum CategoriaProduto
{
    Produto = 0,
    Servico = 1,
    Assinatura = 2
}




