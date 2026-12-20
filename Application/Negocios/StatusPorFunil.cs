using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Negocios;

/// <summary>
/// Regras de status do negócio por funil. Funil sem lista de status (<see cref="Funil.StatusNegocioIds"/> vazia) aceita
/// todos. Com lista, só os status de andamento dela são aceitos; Ganho e Perdido valem em qualquer funil.
/// </summary>
public static class StatusPorFunil
{
    public static bool TemConfiguracao(Funil funil) => funil.StatusNegocioIds.Count > 0;

    public static bool Permite(Funil funil, StatusNegocio status)
        => !TemConfiguracao(funil) || status.TipoBase != TipoStatusNegocio.Aberto || funil.StatusNegocioIds.Contains(status.Id);

    /// <summary>Status de andamento padrão do funil configurado (nulo se o funil não tem configuração).</summary>
    public static long? PadraoConfigurado(Funil funil)
    {
        if (!TemConfiguracao(funil)) return null;
        return funil.StatusNegocioPadraoId is { } p && funil.StatusNegocioIds.Contains(p) ? p : funil.StatusNegocioIds[0];
    }

    /// <summary>Status de andamento padrão: o do funil, ou o padrão global quando o funil não tem configuração.</summary>
    public static async Task<long?> PadraoAsync(AppDbContext db, Funil? funil, CancellationToken ct)
    {
        if (funil is not null && PadraoConfigurado(funil) is { } id
            && await db.StatusNegocios.AnyAsync(s => s.Id == id && s.TipoBase == TipoStatusNegocio.Aberto, ct)) return id;
        if (funil is not null && TemConfiguracao(funil))
        {
            var ids = funil.StatusNegocioIds;
            var primeiro = await db.StatusNegocios.AsNoTracking()
                .Where(s => s.TipoBase == TipoStatusNegocio.Aberto && ids.Contains(s.Id))
                .OrderBy(s => s.Ordem).Select(s => (long?)s.Id).FirstOrDefaultAsync(ct);
            if (primeiro is not null) return primeiro;
        }
        return await db.StatusNegocios.AsNoTracking()
            .Where(s => s.TipoBase == TipoStatusNegocio.Aberto)
            .OrderByDescending(s => s.Padrao).ThenBy(s => s.Ordem)
            .Select(s => (long?)s.Id).FirstOrDefaultAsync(ct);
    }

    /// <summary>Lança RegraNegocioException (422) se o status não pode ser usado em negócios do funil.</summary>
    public static async Task GarantirAsync(AppDbContext db, long funilId, StatusNegocio status, CancellationToken ct)
    {
        var funil = await db.Funis.AsNoTracking().FirstOrDefaultAsync(f => f.Id == funilId, ct);
        if (funil is not null && !Permite(funil, status))
            throw new RegraNegocioException($"O status \"{status.Nome}\" não está disponível no funil \"{funil.Nome}\".");
    }
}
