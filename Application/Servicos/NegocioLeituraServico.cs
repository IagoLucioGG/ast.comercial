using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public class NegocioLeituraServico(AppDbContext db) : INegocioLeituraServico
{
    public const int MaximoNaoLidos = 1000;

    public async Task MarcarLidoAsync(long negocioId, CancellationToken ct = default)
    {
        var eu = db.UsuarioIdAtual;
        if (eu is not { } usuarioId) return; // sem usuário (serviço de fundo): nada a marcar
        // Passa pelo filtro global: quem não vê o negócio não o abre.
        if (!await db.Negocios.AnyAsync(n => n.Id == negocioId, ct))
            throw new KeyNotFoundException($"Negócio {negocioId} não encontrado.");
        var ultimo = await db.RegistrosAlteracao.Where(r => r.NegocioId == negocioId).MaxAsync(r => (long?)r.Id, ct) ?? 0;
        var agora = DateTime.UtcNow;
        var atualizadas = await db.LeiturasNegocio.Where(l => l.UsuarioId == usuarioId && l.NegocioId == negocioId)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.AbertoEm, agora).SetProperty(l => l.UltimoRegistroId, ultimo), ct);
        if (atualizadas > 0) return;
        db.LeiturasNegocio.Add(new LeituraNegocio { UsuarioId = usuarioId, NegocioId = negocioId, AbertoEm = agora, UltimoRegistroId = ultimo });
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            // Duas aberturas ao mesmo tempo: a outra gravou primeiro; esta só atualiza.
            db.ChangeTracker.Clear();
            await db.LeiturasNegocio.Where(l => l.UsuarioId == usuarioId && l.NegocioId == negocioId)
                .ExecuteUpdateAsync(s => s.SetProperty(l => l.AbertoEm, agora).SetProperty(l => l.UltimoRegistroId, ultimo), ct);
        }
    }

    public async Task<IReadOnlyList<long>> NaoLidosAsync(long? funilId, CancellationToken ct = default)
    {
        if (db.UsuarioIdAtual is not { } eu) return [];
        // Uma consulta só: negócios do usuário (responsável ou colaborador) em funis com a opção, com EXISTS no histórico
        // de outra pessoa depois do último registro visto (índice por NegocioId + Id).
        return await db.Negocios.AsNoTracking()
            .Where(n => n.Funil.DestacarNaoLidos && (funilId == null || n.FunilId == funilId)
                && (n.ResponsavelId == eu || n.Colaboradores.Any(c => c.UsuarioId == eu)))
            .Where(n => db.RegistrosAlteracao.Any(r => r.NegocioId == n.Id && (r.UsuarioId == null || r.UsuarioId != eu)
                && r.Id > (db.LeiturasNegocio.Where(l => l.UsuarioId == eu && l.NegocioId == n.Id)
                    .Select(l => (long?)l.UltimoRegistroId).FirstOrDefault() ?? 0)))
            .OrderByDescending(n => n.Id).Select(n => n.Id).Take(MaximoNaoLidos)
            .ToListAsync(ct);
    }
}