using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Seguranca;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace AST.Comercial.Application.Servicos;

public class AutenticacaoServico(AppDbContext db, IConfiguration config, MfaServico mfa) : IAutenticacaoServico
{
    private const int TokenExpiracaoMinutos = 60;
    private const int RefreshExpiracaoDias = 7;

    public async Task<RespostaLoginDto?> LoginAsync(string email, string senha, string? origem = null, CancellationToken cancellationToken = default)
    {
        var usuario = await db.Usuarios
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Email == email && u.Ativo && u.Tipo == TipoUsuario.Normal, cancellationToken);

        if (usuario is null || !VerificarSenha(senha, usuario.SenhaHash!))
            return null;

        // Senha certa e MFA ativo: sem token até o código. O desafio só serve para a 2ª etapa e vale 5 minutos.
        if (usuario.MfaAtivo)
        {
            if (usuario.MfaBloqueadoAte is { } ate && ate > DateTime.UtcNow) throw new MfaBloqueadoException(ate);
            return new RespostaLoginDto { MfaNecessario = true, Desafio = mfa.CriarDesafio(usuario) };
        }

        return await ConcluirLoginAsync(usuario, origem, cancellationToken);
    }

    public async Task<RespostaLoginDto?> LoginMfaAsync(string desafio, string codigo, string? origem = null, CancellationToken cancellationToken = default)
    {
        var id = mfa.LerDesafio(desafio)
            ?? throw new UnauthorizedAccessException("A etapa de login expirou. Entre novamente.");
        var usuario = await db.Usuarios.IgnoreQueryFilters()
            .FirstOrDefaultAsync(u => u.Id == id && u.Ativo && u.Tipo == TipoUsuario.Normal && u.MfaAtivo, cancellationToken)
            ?? throw new UnauthorizedAccessException("A etapa de login expirou. Entre novamente.");

        if (!await mfa.VerificarAsync(usuario, codigo, cancellationToken))
            return null;

        return await ConcluirLoginAsync(usuario, origem, cancellationToken);
    }

    private async Task<RespostaLoginDto> ConcluirLoginAsync(Usuario usuario, string? origem, CancellationToken ct)
    {
        usuario.UltimoAcesso = DateTime.UtcNow;
        var resposta = await GerarTokensAsync(usuario, origem, ct);
        await db.SaveChangesAsync(ct);
        return resposta;
    }

    public async Task<RespostaLoginDto?> RefreshAsync(string refreshToken, CancellationToken cancellationToken = default)
    {
        // Sem filtros globais: a renovação é anônima (não há empresa na requisição). Usuário inativo não renova.
        var tokenExistente = await db.TokensAcesso
            .IgnoreQueryFilters()
            .Include(t => t.Usuario)
            .FirstOrDefaultAsync(t => t.RefreshToken == refreshToken && !t.Revogado && t.Usuario.Ativo, cancellationToken);

        if (tokenExistente is null || tokenExistente.RefreshExpiraEm < DateTime.UtcNow)
            return null;

        tokenExistente.Revogado = true;
        tokenExistente.RevogadoEm = DateTime.UtcNow;

        // Reavalia as pendências (senha vencida, MFA exigido): é assim que a restrição some depois de resolvida.
        var resposta = await GerarTokensAsync(tokenExistente.Usuario, tokenExistente.Origem, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);

        return resposta;
    }

    public async Task RevogarTokenAsync(long usuarioId, string? refreshToken, string? jwt, CancellationToken cancellationToken = default)
    {
        // Só a sessão atual (pelo refresh token enviado ou pelo JWT da requisição); as outras sessões do usuário seguem valendo.
        if (string.IsNullOrEmpty(refreshToken) && string.IsNullOrEmpty(jwt)) return;
        await db.TokensAcesso
            .Where(t => t.UsuarioId == usuarioId && !t.Revogado
                && ((refreshToken != null && t.RefreshToken == refreshToken) || (jwt != null && t.Token == jwt)))
            .ExecuteUpdateAsync(t => t
                .SetProperty(x => x.Revogado, true)
                .SetProperty(x => x.RevogadoEm, DateTime.UtcNow), cancellationToken);
    }

    public async Task<SessaoSegurancaDto?> SessaoAsync(long usuarioId, CancellationToken cancellationToken = default)
    {
        var usuario = await db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == usuarioId, cancellationToken);
        if (usuario is null) return null;
        var empresa = await db.Empresas.AsNoTracking().FirstAsync(e => e.Id == usuario.EmpresaId, cancellationToken);
        var politica = PoliticaSenha.De(empresa);
        var agora = DateTime.UtcNow;
        return new SessaoSegurancaDto
        {
            Restricao = Restricao(usuario, empresa, politica, agora),
            MfaAtivo = usuario.MfaAtivo,
            MfaObrigatorio = empresa.MfaObrigatorio,
            SenhaExpiraEmDias = politica.DiasParaAviso(usuario.SenhaAlteradaEm, usuario.CriadoEm, agora),
            SenhaVenceEm = politica.VenceEm(usuario.SenhaAlteradaEm, usuario.CriadoEm),
            Politica = politica,
        };
    }

    /// <summary>Pendência que limita a sessão: senha vencida, ou MFA exigido pela empresa e ainda não configurado.</summary>
    private static string? Restricao(Usuario usuario, Empresa empresa, PoliticaSenha politica, DateTime agora)
    {
        if (usuario.Tipo != TipoUsuario.Normal) return null;
        if (politica.Vencida(usuario.SenhaAlteradaEm, usuario.CriadoEm, agora)) return "senha_expirada";
        if (empresa.MfaObrigatorio && !usuario.MfaAtivo) return "mfa_obrigatorio";
        return null;
    }

    private async Task<RespostaLoginDto> GerarTokensAsync(Usuario usuario, string? origem, CancellationToken ct)
    {
        var empresa = await db.Empresas.AsNoTracking().FirstAsync(e => e.Id == usuario.EmpresaId, ct);
        var politica = PoliticaSenha.De(empresa);
        var agora = DateTime.UtcNow;
        var restricao = Restricao(usuario, empresa, politica, agora);

        var expiraEm = agora.AddMinutes(TokenExpiracaoMinutos);
        var jwt = GerarJwt(usuario, expiraEm, restricao);
        var refresh = GerarRefreshToken();

        db.TokensAcesso.Add(new TokenAcesso
        {
            UsuarioId = usuario.Id,
            Token = jwt,
            RefreshToken = refresh,
            ExpiraEm = expiraEm,
            RefreshExpiraEm = agora.AddDays(RefreshExpiracaoDias),
            Origem = origem
        });

        return new RespostaLoginDto
        {
            Token = jwt,
            RefreshToken = refresh,
            ExpiraEm = expiraEm,
            UsuarioId = usuario.Id,
            EmpresaId = usuario.EmpresaId,
            Nome = usuario.Nome,
            Perfil = usuario.Perfil.ToString(),
            Restricao = restricao,
            SenhaExpiraEmDias = politica.DiasParaAviso(usuario.SenhaAlteradaEm, usuario.CriadoEm, agora)
        };
    }

    private string GerarJwt(Usuario usuario, DateTime expiraEm, string? restricao)
    {
        var chave = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:Chave"]!));
        var credenciais = new SigningCredentials(chave, SecurityAlgorithms.HmacSha256);

        var claims = new List<Claim>
        {
            new("sub", usuario.Id.ToString()),
            new("jti", Guid.NewGuid().ToString("N")), // cada sessão tem o seu JWT (o logout identifica a sessão por ele)
            new("empresa_id", usuario.EmpresaId.ToString()),
            new("nome", usuario.Nome),
            new("email", usuario.Email),
            new("perfil", usuario.Perfil.ToString()),
            new("tipo", usuario.Tipo.ToString())
        };
        // Sessão restrita: o RestricaoSessaoMiddleware só deixa passar o que resolve a pendência.
        if (restricao is not null) claims.Add(new Claim("restricao", restricao));

        var token = new JwtSecurityToken(
            issuer: config["Jwt:Emissor"],
            audience: config["Jwt:Audiencia"],
            claims: claims,
            expires: expiraEm,
            signingCredentials: credenciais);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string GerarRefreshToken()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(64));

    private static bool VerificarSenha(string senha, string hash)
        => BCrypt.Net.BCrypt.Verify(senha, hash);
}
