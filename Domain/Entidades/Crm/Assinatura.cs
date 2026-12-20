using System.Runtime.Serialization;
using System.Text.Json.Serialization;
namespace AST.Comercial.Domain.Entidades;

public enum StatusEnvelopeAssinatura { Aguardando = 0, Concluido = 1, Recusado = 2, Cancelado = 3, Expirado = 4 }

public enum StatusSignatario { Aguardando = 0, Assinado = 1, Recusado = 2, Expirado = 3, Cancelado = 4 }

public enum PapelSignatario { Contato = 0, Responsavel = 1, Outro = 2 }

/// <summary>
/// Assinatura eletrônica da empresa (Configurações > Integrações): um registro por empresa. As credenciais ficam cifradas
/// com o Data Protection e nunca saem pela API (a tela só sabe se estão configuradas). Não é exposta pelo OData.
/// </summary>
public class ConfiguracaoAssinatura : EntidadeBase
{
    public bool Habilitado { get; set; }
    /// <summary>Clicksign ou D4Sign.</summary>
    public string Provedor { get; set; } = "Clicksign";
    /// <summary>false = ambiente de teste (sandbox) do provedor.</summary>
    public bool Producao { get; set; }
    /// <summary>D4Sign: UUID do cofre onde os documentos são criados (vazio = o primeiro cofre da conta).</summary>
    public string? Cofre { get; set; }
    /// <summary>Token de acesso (Clicksign) ou tokenAPI (D4Sign), cifrado.</summary>
    [IgnoreDataMember, JsonIgnore]
    public string? TokenCifrado { get; set; }
    /// <summary>cryptKey do D4Sign, cifrada.</summary>
    [IgnoreDataMember, JsonIgnore]
    public string? ChaveSecretaCifrada { get; set; }
    /// <summary>Segredo com que o provedor assina os avisos (webhook), cifrado.</summary>
    [IgnoreDataMember, JsonIgnore]
    public string? SegredoWebhookCifrado { get; set; }
}

/// <summary>Um envio da proposta para assinatura no provedor (envelope/documento) e o que veio de volta.</summary>
public class EnvelopeAssinatura : EntidadeBase
{
    public long PropostaId { get; set; }
    public Proposta Proposta { get; set; } = null!;
    public string Provedor { get; set; } = string.Empty;
    /// <summary>Identificador do envelope (Clicksign) ou do documento (D4Sign) no provedor.</summary>
    public string EnvelopeIdExterno { get; set; } = string.Empty;
    public StatusEnvelopeAssinatura Status { get; set; } = StatusEnvelopeAssinatura.Aguardando;
    /// <summary>SHA-256 do PDF enviado para assinar.</summary>
    public string? DocumentoHash { get; set; }
    public long? UsuarioId { get; set; }
    public string? UsuarioNome { get; set; }
    public DateTime? ConcluidoEm { get; set; }
    public string? MotivoRecusa { get; set; }
    /// <summary>Chave (IArmazenamentoArquivos) do PDF assinado, guardado quando todos assinaram.</summary>
    public string? PdfAssinadoChave { get; set; }
    public string? PdfAssinadoNome { get; set; }
    public DateTime? UltimaConsultaEm { get; set; }
    public ICollection<SignatarioAssinatura> Signatarios { get; set; } = [];
}

public class SignatarioAssinatura : EntidadeBase
{
    public long EnvelopeAssinaturaId { get; set; }
    public EnvelopeAssinatura Envelope { get; set; } = null!;
    public string Nome { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public PapelSignatario Papel { get; set; } = PapelSignatario.Outro;
    public StatusSignatario Status { get; set; } = StatusSignatario.Aguardando;
    public DateTime? AssinadoEm { get; set; }
    /// <summary>Identificador do signatário no provedor.</summary>
    public string? IdExterno { get; set; }
}
