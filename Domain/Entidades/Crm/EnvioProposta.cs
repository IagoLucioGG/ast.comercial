namespace AST.Comercial.Domain.Entidades;

public enum CanalEnvioProposta { Email = 0, WhatsApp = 1, Link = 2 }

public enum SituacaoEnvioProposta { Enviado = 0, Falhou = 1 }

/// <summary>
/// Um envio da proposta ao cliente (e-mail, WhatsApp ou link copiado). Cada envio tem um código próprio no link
/// (<see cref="Token"/>), para saber qual envio o cliente abriu e quando.
/// </summary>
public class EnvioProposta : EntidadeBase
{
    public long PropostaId { get; set; }
    public Proposta Proposta { get; set; } = null!;
    public CanalEnvioProposta Canal { get; set; }
    /// <summary>E-mails (separados por vírgula) ou telefone do WhatsApp.</summary>
    public string? Destinatarios { get; set; }
    public string? Copia { get; set; }
    public string? Assunto { get; set; }
    public string? Mensagem { get; set; }
    public bool ComPdf { get; set; }
    public SituacaoEnvioProposta Situacao { get; set; }
    public string? Erro { get; set; }
    public long? UsuarioId { get; set; }
    public string? UsuarioNome { get; set; }
    /// <summary>Código aleatório do link deste envio (/p/{chave}?e={token}).</summary>
    public string Token { get; set; } = string.Empty;
    public int Aberturas { get; set; }
    public DateTime? PrimeiraAberturaEm { get; set; }
    public DateTime? UltimaAberturaEm { get; set; }
}

/// <summary>Abertura do link público da proposta (com o envio de origem, quando o link veio de um envio).</summary>
public class AberturaProposta : EntidadeBase
{
    public long PropostaId { get; set; }
    public long? EnvioPropostaId { get; set; }
    public DateTime Em { get; set; } = DateTime.UtcNow;
    /// <summary>Navegador e sistema (resumido), para distinguir aberturas.</summary>
    public string? Navegador { get; set; }
    /// <summary>Hash do IP (não guarda o IP em claro).</summary>
    public string? OrigemHash { get; set; }
}
