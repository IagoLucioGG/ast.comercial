namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Usuário do sistema - vinculado a uma empresa (tenant).
/// Pode ser um usuário normal (login com senha) ou de integração (token fixo).
/// </summary>
public class Usuario : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    /// <summary>
    /// Nunca exposto pela API. IgnoreDataMember cobre o serializador OData;
    /// JsonIgnore cobre rotas que não são OData (ex.: odata/Usuarios@Todos), serializadas pelo System.Text.Json.
    /// </summary>
    [System.Runtime.Serialization.IgnoreDataMember]
    [System.Text.Json.Serialization.JsonIgnore]
    public string? SenhaHash { get; set; }
    public TipoUsuario Tipo { get; set; } = TipoUsuario.Normal;
    /// <summary>Tipo base do perfil (espelha <see cref="PerfilAcesso.Base"/>; quem decide as permissões é o PerfilAcesso).</summary>
    public PerfilUsuario Perfil { get; set; } = PerfilUsuario.Vendedor;

    /// <summary>Perfil de acesso (cadastro). Nulo só em dados antigos: vale o perfil padrão do tipo base.</summary>
    public long? PerfilAcessoId { get; set; }
    public PerfilAcesso? PerfilAcesso { get; set; }

    /// <summary>Quando a senha foi definida pela última vez (nulo: vale a data de criação).</summary>
    [System.Runtime.Serialization.IgnoreDataMember]
    [System.Text.Json.Serialization.JsonIgnore]
    public DateTime? SenhaAlteradaEm { get; set; }

    /// <summary>Verificação em duas etapas (aplicativo autenticador) ativa. Só muda pelos endpoints de MFA.</summary>
    public bool MfaAtivo { get; set; }

    /// <summary>Segredo TOTP cifrado (Data Protection). Antes da confirmação guarda o segredo pendente. Nunca exposto.</summary>
    [System.Runtime.Serialization.IgnoreDataMember]
    [System.Text.Json.Serialization.JsonIgnore]
    public string? MfaSegredoCifrado { get; set; }

    /// <summary>Último intervalo de 30 s aceito: o mesmo código não vale duas vezes.</summary>
    [System.Runtime.Serialization.IgnoreDataMember]
    [System.Text.Json.Serialization.JsonIgnore]
    public long? MfaUltimoPasso { get; set; }

    [System.Runtime.Serialization.IgnoreDataMember]
    [System.Text.Json.Serialization.JsonIgnore]
    public int MfaTentativasFalhas { get; set; }

    [System.Runtime.Serialization.IgnoreDataMember]
    [System.Text.Json.Serialization.JsonIgnore]
    public DateTime? MfaBloqueadoAte { get; set; }

    public bool EmailConfirmado { get; set; }
    public DateTime? UltimoAcesso { get; set; }

    /// <summary>
    /// Token fixo para usuários de integração (API Key).
    /// Gerado uma vez, não expira (pode ser revogado desativando o usuário).
    /// </summary>
    [System.Runtime.Serialization.IgnoreDataMember]
    [System.Text.Json.Serialization.JsonIgnore]
    public string? TokenIntegracao { get; set; }

    /// <summary>
    /// URL da foto do perfil do usuário.
    /// </summary>
    public string? FotoUrl { get; set; }

    /// <summary>
    /// Descrição do propósito da integração (ex: "Integração ERP", "Webhook Bimer")
    /// </summary>
    public string? DescricaoIntegracao { get; set; }
    /// <summary>
    /// Só para usuário de integração: ao criar cliente ou contato, usa o existente com o mesmo CNPJ/CPF ou e-mail
    /// em vez de criar outro. Desligado por padrão.
    /// </summary>
    public bool DeduplicarCriacao { get; set; }

    /// <summary>
    /// Usuário técnico da empresa que assina as alterações das automações dos funis com essa opção. Tipo Integração,
    /// sem senha nem token (não entra), oculto das listas de usuários. Um por empresa.
    /// </summary>
    public bool UsuarioAutomacao { get; set; }
    public long? CargoId { get; set; }
    public Cargo? Cargo { get; set; }

    public long? DepartamentoId { get; set; }
    public Departamento? Departamento { get; set; }

    public Empresa Empresa { get; set; } = null!;

    public ICollection<TokenAcesso> Tokens { get; set; } = [];
    public ICollection<MembroEquipe> Equipes { get; set; } = [];
    public ICollection<ValorCampo> OutrasPropriedades { get; set; } = [];
}

public enum TipoUsuario
{
    Normal = 0,
    Integracao = 1
}

public enum PerfilUsuario
{
    Administrador = 0,
    Gerente = 1,
    Vendedor = 2,
    Visualizador = 3
}

