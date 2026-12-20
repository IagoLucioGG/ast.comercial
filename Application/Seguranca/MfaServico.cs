using System.Security.Cryptography;
using System.Text;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Seguranca;

/// <summary>Muitas tentativas de código: o MFA do usuário está bloqueado por um tempo (HTTP 429).</summary>
public class MfaBloqueadoException(DateTime ate)
    : Exception($"Muitas tentativas. Tente novamente em {Math.Max(1, (int)Math.Ceiling((ate - DateTime.UtcNow).TotalMinutes))} min.")
{
    public DateTime Ate { get; } = ate;
}

public sealed record ConfiguracaoMfa(string Chave, string UriOtpAuth);

/// <summary>
/// Verificação em duas etapas por aplicativo autenticador (TOTP). O segredo fica cifrado com o Data Protection do
/// ASP.NET Core; os códigos de recuperação (uso único) ficam só como hash.
/// </summary>
public class MfaServico(AppDbContext db, IDataProtectionProvider protecao)
{
    public const int MaximoTentativas = 5;
    public static readonly TimeSpan DuracaoBloqueio = TimeSpan.FromMinutes(15);
    public const int QuantidadeCodigosRecuperacao = 10;
    public const string Emissor = "AST Comercial";
    private static readonly TimeSpan ValidadeDesafio = TimeSpan.FromMinutes(5);
    private const string AlfabetoRecuperacao = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private readonly IDataProtector _segredo = protecao.CreateProtector("AST.Comercial.Mfa.Segredo.v1");
    private readonly ITimeLimitedDataProtector _desafio =
        protecao.CreateProtector("AST.Comercial.Mfa.Desafio.v1").ToTimeLimitedDataProtector();

    // ------------------------------------------------------------ desafio do login (2ª etapa)

    /// <summary>Token de curta duração entregue depois da senha correta; só serve para enviar o código.</summary>
    public string CriarDesafio(Usuario usuario)
        => _desafio.Protect(usuario.Id.ToString(), ValidadeDesafio);

    public long? LerDesafio(string? desafio)
    {
        if (string.IsNullOrWhiteSpace(desafio)) return null;
        try { return long.TryParse(_desafio.Unprotect(desafio), out var id) ? id : null; }
        catch (CryptographicException) { return null; }
    }

    // ------------------------------------------------------------ ativar / desativar

    /// <summary>Gera um segredo novo (pendente até a confirmação com um código) e devolve a chave e o link otpauth://.</summary>
    public async Task<ConfiguracaoMfa> IniciarAsync(Usuario usuario, CancellationToken ct)
    {
        ExigirUsuarioNormal(usuario);
        if (usuario.MfaAtivo) throw new RegraNegocioException("A verificação em duas etapas já está ativa.");

        var chave = Totp.GerarSegredo();
        usuario.MfaSegredoCifrado = _segredo.Protect(chave);
        usuario.MfaUltimoPasso = null;
        await db.SaveChangesAsync(ct);
        return new ConfiguracaoMfa(chave, Totp.UriOtpAuth(Emissor, usuario.Email, chave));
    }

    /// <summary>Confirma a configuração com um código do aplicativo, ativa o MFA e devolve os códigos de recuperação (só desta vez).</summary>
    public async Task<IReadOnlyList<string>> AtivarAsync(Usuario usuario, string? codigo, CancellationToken ct)
    {
        ExigirUsuarioNormal(usuario);
        if (usuario.MfaAtivo) throw new RegraNegocioException("A verificação em duas etapas já está ativa.");
        if (string.IsNullOrEmpty(usuario.MfaSegredoCifrado))
            throw new RegraNegocioException("Gere uma chave nova antes de confirmar o código.");

        if (!await VerificarAsync(usuario, codigo, ct, aceitaRecuperacao: false))
            throw new RegraNegocioException("Código inválido. Confira o código no aplicativo e o horário do celular.");

        usuario.MfaAtivo = true;
        var codigos = await SubstituirCodigosAsync(usuario, ct);
        await db.SaveChangesAsync(ct);
        return codigos;
    }

    /// <summary>Desativa o MFA. Pede a senha ou um código (TOTP ou de recuperação).</summary>
    public async Task DesativarAsync(Usuario usuario, string? senha, string? codigo, bool empresaExige, CancellationToken ct)
    {
        ExigirUsuarioNormal(usuario);
        if (!usuario.MfaAtivo) throw new RegraNegocioException("A verificação em duas etapas não está ativa.");
        if (empresaExige) throw new RegraNegocioException("Sua empresa exige a verificação em duas etapas. Peça a um administrador para mudar a política.");

        await ConfirmarIdentidadeAsync(usuario, senha, codigo, ct);
        await RedefinirAsync(usuario, ct);
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Gera 10 códigos novos (os anteriores deixam de valer). Pede a senha.</summary>
    public async Task<IReadOnlyList<string>> NovosCodigosAsync(Usuario usuario, string? senha, CancellationToken ct)
    {
        ExigirUsuarioNormal(usuario);
        if (!usuario.MfaAtivo) throw new RegraNegocioException("A verificação em duas etapas não está ativa.");
        await ConfirmarIdentidadeAsync(usuario, senha, null, ct);
        var codigos = await SubstituirCodigosAsync(usuario, ct);
        await db.SaveChangesAsync(ct);
        return codigos;
    }

    /// <summary>Remove segredo, códigos de recuperação e bloqueio (uso do administrador e da desativação). Não grava.</summary>
    public async Task RedefinirAsync(Usuario usuario, CancellationToken ct)
    {
        usuario.MfaAtivo = false;
        usuario.MfaSegredoCifrado = null;
        usuario.MfaUltimoPasso = null;
        usuario.MfaTentativasFalhas = 0;
        usuario.MfaBloqueadoAte = null;
        var codigos = await db.CodigosRecuperacaoMfa.Where(c => c.UsuarioId == usuario.Id).ToListAsync(ct);
        db.CodigosRecuperacaoMfa.RemoveRange(codigos);
    }

    public Task<int> CodigosRestantesAsync(long usuarioId, CancellationToken ct)
        => db.CodigosRecuperacaoMfa.CountAsync(c => c.UsuarioId == usuarioId && c.UsadoEm == null, ct);

    // ------------------------------------------------------------ verificação

    /// <summary>
    /// Confere um código TOTP (ou de recuperação) respeitando o bloqueio por tentativas. Falha incrementa o contador;
    /// no limite o usuário fica bloqueado por <see cref="DuracaoBloqueio"/>. Grava o estado.
    /// </summary>
    /// <exception cref="MfaBloqueadoException">Bloqueio em vigor.</exception>
    public async Task<bool> VerificarAsync(Usuario usuario, string? codigo, CancellationToken ct, bool aceitaRecuperacao = true)
    {
        ExigirDesbloqueado(usuario);
        var agora = DateTime.UtcNow;
        var ok = false;

        var totp = Totp.Normalizar(codigo);
        if (totp is not null)
        {
            var segredo = Decifrar(usuario);
            if (segredo is not null && Totp.Verificar(segredo, totp, agora, usuario.MfaUltimoPasso, out var passo))
            {
                // Atômico: dois pedidos simultâneos com o mesmo código não passam os dois.
                var gravou = await db.Usuarios.IgnoreQueryFilters()
                    .Where(u => u.Id == usuario.Id && (u.MfaUltimoPasso == null || u.MfaUltimoPasso < passo))
                    .ExecuteUpdateAsync(s => s.SetProperty(u => u.MfaUltimoPasso, passo), ct);
                ok = gravou == 1;
            }
        }
        else if (aceitaRecuperacao && NormalizarRecuperacao(codigo) is { } rec)
        {
            var hash = HashRecuperacao(rec);
            var candidatos = await db.CodigosRecuperacaoMfa.AsNoTracking()
                .Where(c => c.UsuarioId == usuario.Id && c.UsadoEm == null && c.Hash == hash)
                .Select(c => c.Id).ToListAsync(ct);
            foreach (var id in candidatos)
            {
                var usado = await db.CodigosRecuperacaoMfa
                    .Where(c => c.Id == id && c.UsadoEm == null)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsadoEm, agora), ct);
                if (usado == 1) { ok = true; break; }
            }
        }

        if (ok)
        {
            usuario.MfaTentativasFalhas = 0;
            usuario.MfaBloqueadoAte = null;
        }
        else
        {
            RegistrarFalha(usuario);
        }
        await db.SaveChangesAsync(ct);
        return ok;
    }

    // ------------------------------------------------------------ internos

    /// <summary>Senha correta ou código válido; falhas contam para o bloqueio.</summary>
    private async Task ConfirmarIdentidadeAsync(Usuario usuario, string? senha, string? codigo, CancellationToken ct)
    {
        ExigirDesbloqueado(usuario);
        if (!string.IsNullOrEmpty(senha))
        {
            if (!string.IsNullOrEmpty(usuario.SenhaHash) && BCrypt.Net.BCrypt.Verify(senha, usuario.SenhaHash)) return;
            RegistrarFalha(usuario);
            await db.SaveChangesAsync(ct);
            throw new RegraNegocioException("Senha incorreta.");
        }
        if (string.IsNullOrWhiteSpace(codigo))
            throw new RegraNegocioException("Informe a senha ou um código de verificação.");
        if (!await VerificarAsync(usuario, codigo, ct))
            throw new RegraNegocioException("Código inválido.");
    }

    private void ExigirDesbloqueado(Usuario usuario)
    {
        if (usuario.MfaBloqueadoAte is { } ate && ate > DateTime.UtcNow) throw new MfaBloqueadoException(ate);
    }

    private static void RegistrarFalha(Usuario usuario)
    {
        usuario.MfaTentativasFalhas++;
        if (usuario.MfaTentativasFalhas >= MaximoTentativas)
        {
            usuario.MfaBloqueadoAte = DateTime.UtcNow.Add(DuracaoBloqueio);
            usuario.MfaTentativasFalhas = 0;
        }
    }

    private static void ExigirUsuarioNormal(Usuario usuario)
    {
        if (usuario.Tipo != TipoUsuario.Normal)
            throw new RegraNegocioException("Usuários de integração não usam verificação em duas etapas.");
    }

    private string? Decifrar(Usuario usuario)
    {
        if (string.IsNullOrEmpty(usuario.MfaSegredoCifrado)) return null;
        try { return _segredo.Unprotect(usuario.MfaSegredoCifrado); }
        catch (CryptographicException) { return null; } // chaves do Data Protection perdidas: o admin precisa redefinir o MFA
    }

    private async Task<IReadOnlyList<string>> SubstituirCodigosAsync(Usuario usuario, CancellationToken ct)
    {
        var antigos = await db.CodigosRecuperacaoMfa.Where(c => c.UsuarioId == usuario.Id).ToListAsync(ct);
        db.CodigosRecuperacaoMfa.RemoveRange(antigos);

        var codigos = new List<string>(QuantidadeCodigosRecuperacao);
        for (var i = 0; i < QuantidadeCodigosRecuperacao; i++)
        {
            var bruto = new string(Enumerable.Range(0, 10).Select(_ => AlfabetoRecuperacao[RandomNumberGenerator.GetInt32(AlfabetoRecuperacao.Length)]).ToArray());
            codigos.Add($"{bruto[..5]}-{bruto[5..]}");
            db.CodigosRecuperacaoMfa.Add(new CodigoRecuperacaoMfa { UsuarioId = usuario.Id, Hash = HashRecuperacao(bruto) });
        }
        return codigos;
    }

    /// <summary>Maiúsculas, sem espaços e hífens; 10 caracteres do alfabeto. Qualquer outra coisa não é código de recuperação.</summary>
    private static string? NormalizarRecuperacao(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo)) return null;
        var limpo = new string(codigo.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray()).ToUpperInvariant();
        return limpo.Length == 10 && limpo.All(c => AlfabetoRecuperacao.Contains(c)) ? limpo : null;
    }

    private static string HashRecuperacao(string normalizado)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalizado))).ToLowerInvariant();
}
