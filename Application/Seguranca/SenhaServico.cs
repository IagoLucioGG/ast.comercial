using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Seguranca;

/// <summary>
/// Ponto único para definir a senha de um usuário (criar, trocar, redefinir): aplica a política da empresa
/// (tamanho, composição e histórico) e guarda só o hash, com o mesmo BCrypt do login.
/// </summary>
public class SenhaServico(AppDbContext db)
{
    /// <summary>O histórico guarda no máximo isto por usuário (limite da configuração).</summary>
    private const int HistoricoGuardado = PoliticaSenha.HistoricoMaximo;

    public async Task<PoliticaSenha> PoliticaAsync(long empresaId, CancellationToken ct)
    {
        var empresa = await db.Empresas.AsNoTracking().FirstOrDefaultAsync(e => e.Id == empresaId, ct);
        return empresa is null ? new PoliticaSenha() : PoliticaSenha.De(empresa);
    }

    /// <summary>
    /// Valida a nova senha contra a política da empresa do usuário e a define (hash, data e histórico).
    /// Não grava: quem chama faz o SaveChanges.
    /// </summary>
    public async Task DefinirAsync(Usuario usuario, string? novaSenha, CancellationToken ct)
    {
        var politica = await PoliticaAsync(usuario.EmpresaId, ct);
        politica.Validar(novaSenha);
        await ExigirNaoRepetidaAsync(usuario, novaSenha!, politica, ct);

        usuario.SenhaHash = BCrypt.Net.BCrypt.HashPassword(novaSenha);
        usuario.SenhaAlteradaEm = DateTime.UtcNow;
        db.HistoricosSenha.Add(new HistoricoSenha { Usuario = usuario, Hash = usuario.SenhaHash });

        if (usuario.Id > 0)
        {
            var antigos = await db.HistoricosSenha
                .Where(h => h.UsuarioId == usuario.Id)
                .OrderByDescending(h => h.CriadoEm).ThenByDescending(h => h.Id)
                .Skip(HistoricoGuardado).ToListAsync(ct);
            db.HistoricosSenha.RemoveRange(antigos);
        }
    }

    private async Task ExigirNaoRepetidaAsync(Usuario usuario, string novaSenha, PoliticaSenha politica, CancellationToken ct)
    {
        if (politica.HistoricoQtd <= 0) return;

        var hashes = new List<string>();
        if (!string.IsNullOrEmpty(usuario.SenhaHash)) hashes.Add(usuario.SenhaHash);
        if (usuario.Id > 0)
        {
            hashes.AddRange(await db.HistoricosSenha.AsNoTracking()
                .Where(h => h.UsuarioId == usuario.Id)
                .OrderByDescending(h => h.CriadoEm).ThenByDescending(h => h.Id)
                .Take(politica.HistoricoQtd).Select(h => h.Hash).ToListAsync(ct));
        }

        if (hashes.Distinct().Any(h => BCrypt.Net.BCrypt.Verify(novaSenha, h)))
            throw new RegraNegocioException(
                $"Essa senha já foi usada. Escolha uma diferente das últimas {politica.HistoricoQtd} senhas.");
    }
}
