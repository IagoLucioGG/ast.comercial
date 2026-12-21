namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Grupo de partes de um kit (ex.: "Cor"). Em grupo "escolha apenas um" o vendedor escolhe exatamente uma das partes.
/// </summary>
public class GrupoParteKit : EntidadeBase
{
    /// <summary>Produto que é o kit.</summary>
    public long ProdutoId { get; set; }
    public string Nome { get; set; } = string.Empty;
    public bool ApenasUm { get; set; }
    public int Ordem { get; set; }
}

/// <summary>
/// Parte de um kit: outro produto, com quantidade por unidade do kit. Sem grupo (ou em grupo comum) a parte entra
/// sempre, a menos que seja <see cref="Opcional"/> (o vendedor escolhe se inclui). Em grupo "apenas um" vale a escolha do grupo.
/// </summary>
public class ParteKit : EntidadeBase
{
    /// <summary>Produto que é o kit.</summary>
    public long ProdutoId { get; set; }
    public long? GrupoParteKitId { get; set; }
    /// <summary>Produto que é a parte.</summary>
    public long ProdutoParteId { get; set; }
    public decimal Quantidade { get; set; } = 1;
    public bool Opcional { get; set; }
    public int Ordem { get; set; }
}

/// <summary>
/// Parte escolhida de um item de negócio ou de proposta (cópia do que valia na escolha: nome, grupo, quantidade e preço).
/// Exatamente um dos dois vínculos é preenchido.
/// </summary>
public class ParteItem : EntidadeBase
{
    public long? ItemNegocioId { get; set; }
    public long? ItemPropostaId { get; set; }
    /// <summary>Parte do kit de origem (pode ser nula se a estrutura do kit mudou depois).</summary>
    public long? ParteKitId { get; set; }
    public long? ProdutoId { get; set; }
    public string Nome { get; set; } = string.Empty;
    public string? Codigo { get; set; }
    public string? Grupo { get; set; }
    /// <summary>Quantidade por unidade do kit.</summary>
    public decimal Quantidade { get; set; } = 1;
    /// <summary>Preço da parte (lista de preço vigente ou preço do produto) quando foi escolhida.</summary>
    public decimal PrecoUnitario { get; set; }
    public int Ordem { get; set; }
}
