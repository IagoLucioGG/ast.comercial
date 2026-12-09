namespace AST.Comercial.Domain.Entidades;

public class Cliente : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;
    public string? RazaoSocial { get; set; }
    public string? Email { get; set; }
    public string? Telefone { get; set; }
    public string? Documento { get; set; } // CNPJ
    public string? Cidade { get; set; }
    public string? Estado { get; set; }
    public string? Endereco { get; set; }
    public string? Cep { get; set; }
    public string? Observacoes { get; set; }
    public string? Site { get; set; }

    // Dados fiscais e de endereço que o ERP exige para cadastrar o cliente.
    public string? InscricaoEstadual { get; set; }
    public string? CodigoCnae { get; set; }
    public string? Bairro { get; set; }
    public string? Complemento { get; set; }
    public string? Pais { get; set; }

    public long? StatusClienteId { get; set; }
    public StatusCliente? StatusCliente { get; set; }

    public long? OrigemId { get; set; }
    public OrigemContato? Origem { get; set; }

    public long? RamoAtividadeId { get; set; }
    public RamoAtividade? RamoAtividade { get; set; }

    public long? PorteEmpresaId { get; set; }
    public PorteEmpresa? PorteEmpresa { get; set; }

    /// <summary>Dono do cliente (carteira). Sem responsável, o cliente é visível a quem pode ver clientes.</summary>
    public long? ResponsavelId { get; set; }
    public Usuario? Responsavel { get; set; }

    public ICollection<PessoaContato> Contatos { get; set; } = [];
    public ICollection<Negocio> Negocios { get; set; } = [];
    public ICollection<Atividade> Atividades { get; set; } = [];
    public ICollection<ValorCampo> OutrasPropriedades { get; set; } = [];

    /// <summary>Colaboradores (fora do OData; gerenciados em api/clientes/{id}/colaboradores).</summary>
    public ICollection<ColaboradorCliente> Colaboradores { get; set; } = [];
}
