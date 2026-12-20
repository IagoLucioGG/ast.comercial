namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Etiqueta/Tag para classificação livre
/// </summary>
public class Etiqueta : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;
    public string? Cor { get; set; }
    public string? Descricao { get; set; }
    /// <summary>Entidades (nomes de <see cref="EntidadeAlvo"/>) em que a etiqueta pode ser aplicada. Vazio = todas.</summary>
    public List<string> ValePara { get; set; } = [];

    /// <summary>Entidades que aceitam etiqueta: as opções de "Vale para" e os alvos do gatilho "Etiqueta adicionada".</summary>
    public static readonly EntidadeAlvo[] EntidadesPermitidas =
        [EntidadeAlvo.Cliente, EntidadeAlvo.PessoaContato, EntidadeAlvo.Negocio, EntidadeAlvo.Proposta, EntidadeAlvo.Atividade];

    public bool ValeParaEntidade(EntidadeAlvo entidade)
        => ValePara.Count == 0 || ValePara.Contains(entidade.ToString(), StringComparer.OrdinalIgnoreCase);
}
