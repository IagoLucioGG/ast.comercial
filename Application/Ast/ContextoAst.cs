using System.Globalization;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Ast;

/// <summary>Utilitários compartilhados pelo briefing, pelas ferramentas do Ast e pela tela de negócios.</summary>
public static class ContextoAst
{
    public static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>Agora no fuso da conta.</summary>
    public static DateTime AgoraLocal(TimeZoneInfo fuso) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fuso);

    /// <summary>Início do dia local (fuso da conta) convertido para UTC, deslocado em <paramref name="dias"/>.</summary>
    public static DateTime InicioDoDiaUtc(TimeZoneInfo fuso, int dias = 0)
        => Infrastructure.Fusos.FusoHorarioEmpresa.ParaUtc(AgoraLocal(fuso).Date.AddDays(dias), fuso);

    public static DateTime ParaLocal(DateTime utc, TimeZoneInfo fuso) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), fuso);

    public static string Moeda(decimal? valor) => (valor ?? 0m).ToString("C", PtBr);

    /// <summary>Negócio aberto: sem data de fechamento e com status do tipo Aberto (ou sem status).</summary>
    public static IQueryable<Negocio> Abertos(this IQueryable<Negocio> q)
        => q.Where(n => n.FechadoEm == null && (n.Status == null || n.Status.TipoBase == TipoStatusNegocio.Aberto));

    /// <summary>
    /// Usuários que estão em alguma equipe com o usuário atual (inclui ele mesmo).
    /// Vale para qualquer perfil, inclusive administrador.
    /// </summary>
    public static async Task<long[]> CompanheirosDeEquipeAsync(AppDbContext db, CancellationToken ct)
    {
        if (db.UsuarioIdAtual is not { } eu) return [];
        var minhasEquipes = db.MembrosEquipe.Where(m => m.UsuarioId == eu).Select(m => m.EquipeId);
        var ids = await db.MembrosEquipe.Where(m => minhasEquipes.Contains(m.EquipeId))
            .Select(m => m.UsuarioId).Distinct().ToListAsync(ct);
        if (!ids.Contains(eu)) ids.Add(eu);
        return [.. ids];
    }

    /// <summary>
    /// Responsáveis de um recorte: "meus" (só o usuário), "equipe" (ele e quem divide equipe com ele) ou
    /// "todos" (null = sem filtro; o filtro global de visibilidade continua valendo).
    /// </summary>
    public static async Task<long[]?> ResponsaveisDoEscopoAsync(AppDbContext db, string? escopo, CancellationToken ct)
    {
        switch ((escopo ?? "meus").Trim().ToLowerInvariant())
        {
            case "todos": return null;
            case "equipe": return await CompanheirosDeEquipeAsync(db, ct);
            default: return db.UsuarioIdAtual is { } eu ? [eu] : [];
        }
    }
}
