using AST.Comercial.Application;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using AST.Comercial.Infrastructure.Email;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Controllers;

public sealed record CopiaOcultaEntradaDto(string? Email);

/// <summary>
/// E-mails enviados pelo sistema (só metadados) e a cópia oculta da empresa. Só Administrador.
/// GET api/emails-enviados?busca=&amp;origem=&amp;situacao=&amp;top= · GET|PUT api/emails-enviados/configuracao
/// </summary>
[ApiController]
[Route("api/emails-enviados")]
public class EmailsEnviadosController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> Listar([FromQuery] string? busca, [FromQuery] string? origem, [FromQuery] string? situacao, [FromQuery] int top = 100, CancellationToken ct = default)
    {
        top = Math.Clamp(top, 1, 300);
        var q = db.RegistrosEmail.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(origem)) q = q.Where(r => r.Origem == origem);
        if (Enum.TryParse<SituacaoRegistroEmail>(situacao, true, out var s) && Enum.IsDefined(s)) q = q.Where(r => r.Situacao == s);
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var termo = busca.Trim().ToLower();
            q = q.Where(r => r.Para.ToLower().Contains(termo) || r.Assunto.ToLower().Contains(termo));
        }
        var itens = await q.OrderByDescending(r => r.Id).Take(top)
            .Select(r => new { r.Id, r.Para, r.Copia, r.CopiaOculta, r.Assunto, r.Origem, situacao = r.Situacao.ToString(), r.Erro, enviadoEm = r.CriadoEm })
            .ToListAsync(ct);
        return Ok(itens);
    }

    [HttpGet("configuracao")]
    public async Task<ActionResult> Configuracao(CancellationToken ct)
        => Ok(new { emailCopiaOculta = await db.Empresas.AsNoTracking().Where(e => e.Id == db.EmpresaIdAtual).Select(e => e.EmailCopiaOculta).FirstOrDefaultAsync(ct) });

    [HttpPut("configuracao")]
    public async Task<ActionResult> SalvarConfiguracao([FromBody] CopiaOcultaEntradaDto? corpo, CancellationToken ct)
    {
        var email = (corpo?.Email ?? "").Trim().ToLowerInvariant();
        if (email.Length > 0 && !EnvioEmailSmtp.EnderecoValido(email)) throw new RegraNegocioException("E-mail da cópia oculta inválido.");
        var empresa = await db.Empresas.FirstAsync(e => e.Id == db.EmpresaIdAtual, ct);
        empresa.EmailCopiaOculta = email.Length == 0 ? null : email;
        empresa.AtualizadoEm = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Ok(new { emailCopiaOculta = empresa.EmailCopiaOculta });
    }
}
