namespace AST.Comercial.Domain.Entidades;

/// <summary>Hash de uma senha anterior do usuário (para a política "não repetir as últimas N senhas").</summary>
public class HistoricoSenha
{
    public long Id { get; set; }
    public long UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    public string Hash { get; set; } = string.Empty;
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
}

/// <summary>Código de recuperação do MFA, de uso único. Só o hash é guardado.</summary>
public class CodigoRecuperacaoMfa
{
    public long Id { get; set; }
    public long UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    public string Hash { get; set; } = string.Empty;
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
    public DateTime? UsadoEm { get; set; }
}
