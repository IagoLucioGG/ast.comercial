using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Seguranca;
using AST.Comercial.Infrastructure.Middleware;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AutenticacaoController(IAutenticacaoServico servico) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("login")]
    public async Task<ActionResult<RespostaLoginDto>> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Senha))
            return BadRequest(new { erro = "Email e senha são obrigatórios." });

        var origem = $"{HttpContext.Connection.RemoteIpAddress} | {Request.Headers.UserAgent}";
        RespostaLoginDto? resultado;
        try { resultado = await servico.LoginAsync(request.Email, request.Senha, origem, cancellationToken); }
        catch (MfaBloqueadoException ex) { return StatusCode(StatusCodes.Status429TooManyRequests, new { erro = ex.Message }); }

        if (resultado is null)
        {
            // Delay intencional para dificultar brute force
            await Task.Delay(Random.Shared.Next(200, 500), cancellationToken);
            return Unauthorized(new { erro = "Credenciais inválidas." });
        }

        // Com MFA ativo a resposta traz mfaNecessario + desafio e nenhum token.
        return Ok(resultado);
    }

    /// <summary>2ª etapa do login: código do aplicativo autenticador (ou de recuperação) e o desafio recebido após a senha.</summary>
    [AllowAnonymous]
    [HttpPost("login/mfa")]
    public async Task<ActionResult<RespostaLoginDto>> LoginMfa([FromBody] LoginMfaRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Desafio) || string.IsNullOrWhiteSpace(request.Codigo))
            return BadRequest(new { erro = "Informe o código de verificação." });

        var origem = $"{HttpContext.Connection.RemoteIpAddress} | {Request.Headers.UserAgent}";
        try
        {
            var resultado = await servico.LoginMfaAsync(request.Desafio, request.Codigo, origem, cancellationToken);
            if (resultado is null)
            {
                await Task.Delay(Random.Shared.Next(200, 500), cancellationToken);
                return Unauthorized(new { erro = "Código inválido." });
            }
            return Ok(resultado);
        }
        catch (MfaBloqueadoException ex) { return StatusCode(StatusCodes.Status429TooManyRequests, new { erro = ex.Message }); }
        catch (UnauthorizedAccessException ex) { return Unauthorized(new { erro = ex.Message, codigo = "desafio_expirado" }); }
    }

    [AllowAnonymous]
    [HttpPost("refresh")]
    public async Task<ActionResult<RespostaLoginDto>> Refresh([FromBody] RefreshRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return BadRequest(new { erro = "Refresh token é obrigatório." });

        var resultado = await servico.RefreshAsync(request.RefreshToken, cancellationToken);

        if (resultado is null)
            return Unauthorized(new { erro = "Token inválido ou expirado." });

        return Ok(resultado);
    }

    /// <summary>Restrição de sessão, aviso de vencimento da senha e situação do MFA do usuário logado.</summary>
    [HttpGet("sessao")]
    public async Task<ActionResult<SessaoSegurancaDto>> Sessao(CancellationToken cancellationToken)
    {
        if (User.IdUsuario() is not { } usuarioId) return Unauthorized();
        var sessao = await servico.SessaoAsync(usuarioId, cancellationToken);
        return sessao is null ? Unauthorized() : Ok(sessao);
    }

    [HttpPost("logout")]
    public async Task<ActionResult> Logout([FromBody] LogoutRequest? request, CancellationToken cancellationToken)
    {
        if (User.IdUsuario() is { } usuarioId)
        {
            var auth = Request.Headers.Authorization.ToString();
            var jwt = auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? auth[7..].Trim() : null;
            await servico.RevogarTokenAsync(usuarioId, request?.RefreshToken, jwt, cancellationToken);
        }

        return NoContent();
    }
}

public record LoginRequest(string Email, string Senha);
public record LoginMfaRequest(string Desafio, string Codigo);
public record RefreshRequest(string RefreshToken);
public record LogoutRequest(string? RefreshToken);
