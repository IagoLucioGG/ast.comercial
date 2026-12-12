namespace AST.Comercial.Domain.Entidades;

public class Atividade : EntidadeBase
{
    public string Titulo { get; set; } = string.Empty;
    public string? Descricao { get; set; }

    /// <summary>Tipo configurável da empresa. Vazio ao criar = tipo padrão.</summary>
    public long? TipoAtividadeId { get; set; }
    public TipoAtividade? TipoAtividade { get; set; }

    public DateTime? DataVencimento { get; set; }
    public DateTime? ConcluidaEm { get; set; }
    public bool Concluida { get; set; }

    public long? ClienteId { get; set; }
    public Cliente? Cliente { get; set; }

    public long? PessoaContatoId { get; set; }
    public PessoaContato? PessoaContato { get; set; }

    public long? NegocioId { get; set; }
    public Negocio? Negocio { get; set; }

    /// <summary>Usuário responsável pela atividade (preenchido com o usuário do token ao criar, se não informado).</summary>
    public long? ResponsavelId { get; set; }
    public Usuario? Responsavel { get; set; }

    public ICollection<ValorCampo> OutrasPropriedades { get; set; } = [];
}
