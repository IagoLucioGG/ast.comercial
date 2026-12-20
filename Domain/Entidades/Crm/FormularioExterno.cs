namespace AST.Comercial.Domain.Entidades;

/// <summary>O que fazer quando o cliente ou contato enviado já existe (mesmo CNPJ/CPF ou e-mail).</summary>
public enum DuplicadosFormularioExterno
{
    /// <summary>Reaproveita o cliente/contato existente e cria só o negócio.</summary>
    UsarExistente = 0,
    /// <summary>Cria cliente e contato novos, mesmo que já exista um igual.</summary>
    CriarNovo = 1
}

/// <summary>
/// Formulário público (sem login) que o cliente preenche e que cria cliente, contato e negócio.
/// A empresa é resolvida pelo <see cref="Token"/> (aleatório, não adivinhável), nunca pelo id.
/// </summary>
public class FormularioExterno : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;
    /// <summary>Segredo da URL pública (256 bits em base64url). Gerado pelo servidor.</summary>
    public string Token { get; set; } = string.Empty;
    /// <summary>Desligado: o link público responde 404 (o formulário continua cadastrado).</summary>
    public bool Habilitado { get; set; } = true;
    public string Titulo { get; set; } = string.Empty;
    public string? Introducao { get; set; }
    /// <summary>Texto mostrado depois do envio (quando não há <see cref="UrlRedirecionamento"/>).</summary>
    public string? MensagemAgradecimento { get; set; }
    public string? UrlRedirecionamento { get; set; }
    public long FunilId { get; set; }
    public long EtapaId { get; set; }
    /// <summary>Responsável fixo. Vazio com <see cref="UsuariosRodizio"/> preenchido = rodízio.</summary>
    public long? ResponsavelId { get; set; }
    /// <summary>Usuários do rodízio (um a cada envio, em ordem).</summary>
    public List<long> UsuariosRodizio { get; set; } = [];
    /// <summary>Quantos envios já passaram pelo rodízio (define o próximo usuário).</summary>
    public int ContadorRodizio { get; set; }
    public long? EtiquetaId { get; set; }
    public DuplicadosFormularioExterno Duplicados { get; set; } = DuplicadosFormularioExterno.UsarExistente;
    public ICollection<CampoFormularioExterno> Campos { get; set; } = [];
}

/// <summary>Um campo do formulário externo: campo do sistema (<see cref="NomeCampoFixo"/>) ou personalizado (<see cref="CampoId"/>).</summary>
public class CampoFormularioExterno : EntidadeBase
{
    public long FormularioExternoId { get; set; }
    public FormularioExterno FormularioExterno { get; set; } = null!;
    /// <summary>Cliente, PessoaContato ou Negocio.</summary>
    public EntidadeAlvo Entidade { get; set; }
    /// <summary>Propriedade do cadastro (ex.: Nome, Email, Documento). Vazio quando o campo é personalizado.</summary>
    public string? NomeCampoFixo { get; set; }
    public long? CampoId { get; set; }
    public Campo? Campo { get; set; }
    public string Rotulo { get; set; } = string.Empty;
    public bool Obrigatorio { get; set; }
    public int Ordem { get; set; }
}

/// <summary>Um envio do formulário externo e o que ele criou.</summary>
public class EnvioFormularioExterno : EntidadeBase
{
    public long FormularioExternoId { get; set; }
    public FormularioExterno FormularioExterno { get; set; } = null!;
    public long ClienteId { get; set; }
    public string ClienteNome { get; set; } = string.Empty;
    public bool ClienteNovo { get; set; }
    public long? PessoaContatoId { get; set; }
    public long NegocioId { get; set; }
    public string NegocioTitulo { get; set; } = string.Empty;
}
