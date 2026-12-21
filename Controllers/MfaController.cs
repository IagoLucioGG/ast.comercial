using AST.Comercial.Application.Seguranca;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using AST.Comercial.Infrastructure.Middleware;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Controllers;

/// <summary>Verificação em duas etapas (TOTP) do próprio usuário logado. Rotas livres: cada um cuida só do seu MFA.</summary>
[ApiController]
[Route("api/mfa")]
public class MfaController(AppDbContext db, MfaServico mfa) : ControllerBase
{
    [HttpGet("status")]
    public async Task<ActionResult> Status(CancellationToken ct)
    {
        var usuario = await UsuarioAtualAsync(ct);
        if (usuario is null) return Unauthorized();
        var empresa = await db.Empresas.AsNoTracking().FirstAsync(e => e.Id == usuario.EmpresaId, ct);
        return Ok(new
        {
            ativo = usuario.MfaAtivo,
            obrigatorioNaEmpresa = empresa.MfaObrigatorio,
            codigosRecuperacaoRestantes = usuario.MfaAtivo ? await mfa.CodigosRestantesAsync(usuario.Id, ct) : 0,
        });
    }

    /// <summary>Gera um segredo novo (pendente) e devolve a chave para digitar e o link otpauth:// para o QR code.</summary>
    [HttpPost("configurar")]
    public Task<ActionResult> Configurar(CancellationToken ct)
        => ExecutarAsync(async usuario =>
        {
            var c = await mfa.IniciarAsync(usuario, ct);
            // O QR é gerado na hora, só para o próprio usuário, e não é guardado.
            return Ok(new { chave = c.Chave, uriOtpAuth = c.UriOtpAuth, qrCode = QrCodeSvg(c.UriOtpAuth) });
        }, ct);

    /// <summary>Confirma com um código do aplicativo, ativa o MFA e devolve os códigos de recuperação (só agora).</summary>
    [HttpPost("ativar")]
    public Task<ActionResult> Ativar([FromBody] CodigoMfaRequest request, CancellationToken ct)
        => ExecutarAsync(async usuario =>
        {
            var codigos = await mfa.AtivarAsync(usuario, request.Codigo, ct);
            return Ok(new { codigosRecuperacao = codigos });
        }, ct);

    /// <summary>Desativa o MFA. Pede a senha ou um código (do aplicativo ou de recuperação).</summary>
    [HttpPost("desativar")]
    public Task<ActionResult> Desativar([FromBody] DesativarMfaRequest request, CancellationToken ct)
        => ExecutarAsync(async usuario =>
        {
            var empresa = await db.Empresas.AsNoTracking().FirstAsync(e => e.Id == usuario.EmpresaId, ct);
            await mfa.DesativarAsync(usuario, request.Senha, request.Codigo, empresa.MfaObrigatorio, ct);
            return NoContent();
        }, ct);

    /// <summary>Gera 10 códigos de recuperação novos (os anteriores deixam de valer). Pede a senha.</summary>
    [HttpPost("codigos-recuperacao")]
    public Task<ActionResult> NovosCodigos([FromBody] SenhaMfaRequest request, CancellationToken ct)
        => ExecutarAsync(async usuario =>
        {
            var codigos = await mfa.NovosCodigosAsync(usuario, request.Senha, ct);
            return Ok(new { codigosRecuperacao = codigos });
        }, ct);

    /// <summary>SVG do QR code do link otpauth:// como data URI (pronto para um &lt;img src&gt;).</summary>
    private static string QrCodeSvg(string conteudo)
    {
        using var gerador = new QRCoder.QRCodeGenerator();
        using var dados = gerador.CreateQrCode(conteudo, QRCoder.QRCodeGenerator.ECCLevel.M);
        var svg = new QRCoder.SvgQRCode(dados).GetGraphic(4);
        return "data:image/svg+xml;base64," + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(svg));
    }

    private async Task<Usuario?> UsuarioAtualAsync(CancellationToken ct)
    {
        if (User.IdUsuario() is not { } id) return null;
        return await db.Usuarios.FirstOrDefaultAsync(u => u.Id == id && u.Tipo == TipoUsuario.Normal, ct);
    }

    private async Task<ActionResult> ExecutarAsync(Func<Usuario, Task<ActionResult>> acao, CancellationToken ct)
    {
        var usuario = await UsuarioAtualAsync(ct);
        if (usuario is null) return Unauthorized();
        try { return await acao(usuario); }
        catch (MfaBloqueadoException ex) { return StatusCode(StatusCodes.Status429TooManyRequests, new { erro = ex.Message }); }
    }
}

public record CodigoMfaRequest(string? Codigo);
public record DesativarMfaRequest(string? Senha, string? Codigo);
public record SenhaMfaRequest(string? Senha);
