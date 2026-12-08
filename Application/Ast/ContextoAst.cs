using System.Globalization;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Ast;

/// <summary>Utilitários compartilhados pelo briefing, pelas ferramentas do Ast e pela tela de negócios.</summary>
public static class ContextoAst
{
    public static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private static readonly TimeZoneInfo Fuso = ObterFuso();

    private static TimeZoneInfo ObterFuso()
    {
        foreach (var id in new[] { "America/Sao_Paulo", "E. South America Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch (TimeZoneNotFoundException) { } catch (InvalidTimeZoneException) { }
        }
        return TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "Brasília", "Brasília");
    }

    /// <summary>Agora no horário de Brasília.</summary>
    public static DateTime AgoraLocal() => TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Fuso);

    /// <summary>Início do dia local (Brasília) convertido para UTC, deslocado em <paramref name="dias"/>.</summary>
    public static DateTime InicioDoDiaUtc(int dias = 0)
    {
        var local = AgoraLocal().Date.AddDays(dias);
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Fuso);
    }

    public static DateTime ParaLocal(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Fuso);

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
