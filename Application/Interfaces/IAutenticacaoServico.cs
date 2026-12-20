namespace AST.Comercial.Application.Interfaces;

public interface IAutenticacaoServico
{
    /// <summary>
    /// Valida a senha. Com MFA ativo não emite token: devolve <c>MfaNecessario</c> e um <c>Desafio</c> para a 2ª etapa.
    /// Nulo = credenciais inválidas.
    /// </summary>
    Task<RespostaLoginDto?> LoginAsync(string email, string senha, string? origem = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 2ª etapa do login: código do aplicativo (ou de recuperação) + desafio. Nulo = código incorreto.
    /// Lança UnauthorizedAccessException quando o desafio expirou ou é inválido.
    /// </summary>
    Task<RespostaLoginDto?> LoginMfaAsync(string desafio, string codigo, string? origem = null, CancellationToken cancellationToken = default);

    Task<RespostaLoginDto?> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default);
    /// <summary>Revoga só a sessão atual do usuário (pelo refresh token e/ou JWT informado).</summary>
    Task RevogarTokenAsync(long usuarioId, string? refreshToken, string? jwt, CancellationToken cancellationToken = default);

    /// <summary>Situação de segurança do usuário logado (restrição de sessão, aviso de senha, MFA).</summary>
    Task<SessaoSegurancaDto?> SessaoAsync(long usuarioId, CancellationToken cancellationToken = default);
}

public record RespostaLoginDto
{
    public string Token { get; init; } = string.Empty;
    public string RefreshToken { get; init; } = string.Empty;
    public DateTime ExpiraEm { get; init; }
    public long UsuarioId { get; init; }
    public long EmpresaId { get; init; }
    public string Nome { get; init; } = string.Empty;
    public string Perfil { get; init; } = string.Empty;

    /// <summary>A senha está certa, mas falta o código do autenticador (nenhum token foi emitido).</summary>
    public bool MfaNecessario { get; init; }
    public string? Desafio { get; init; }

    /// <summary>
    /// "senha_expirada" ou "mfa_obrigatorio": o token só serve para resolver a pendência;
    /// o servidor recusa as demais chamadas (403) até lá.
    /// </summary>
    public string? Restricao { get; init; }

    /// <summary>Dias até a senha vencer, quando está dentro da janela de aviso da empresa.</summary>
    public int? SenhaExpiraEmDias { get; init; }
}

public record SessaoSegurancaDto
{
    public string? Restricao { get; init; }
    public bool MfaAtivo { get; init; }
    public bool MfaObrigatorio { get; init; }
    public int? SenhaExpiraEmDias { get; init; }
    public DateTime? SenhaVenceEm { get; init; }
    /// <summary>Regras da senha da empresa (a tela de troca mostra o que é exigido).</summary>
    public AST.Comercial.Application.Seguranca.PoliticaSenha Politica { get; init; } = new();
}
