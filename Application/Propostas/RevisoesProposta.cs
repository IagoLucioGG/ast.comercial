using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Propostas;

/// <summary>
/// Revisões da proposta: todas as revisões de um número ficam guardadas, mas só a última vale (é editada, enviada,
/// aprovada, gera pedido e entra em totais e relatórios). As anteriores ficam só para consulta.
/// </summary>
public static class RevisoesProposta
{
    /// <summary>Barra a escrita em revisão antiga (422), dizendo qual é a revisão atual.</summary>
    public static async Task ExigirUltimaAsync(AppDbContext db, long propostaId, CancellationToken ct)
    {
        var p = await db.Propostas.AsNoTracking().Where(x => x.Id == propostaId)
            .Select(x => new { x.UltimaRevisao, x.UltimaRevisaoId, x.Prefixo, x.Tipo, x.Numero, x.Revisao, x.Id })
            .FirstOrDefaultAsync(ct);
        if (p is null || p.UltimaRevisao) return;
        var codigo = CodigoProposta.Montar(p.Prefixo, p.Tipo, p.Numero ?? p.Id, p.Revisao);
        throw new RegraNegocioException(await MensagemAsync(db, codigo, p.UltimaRevisaoId, ct));
    }

    /// <summary>Mesma regra com a proposta já carregada.</summary>
    public static async Task ExigirUltimaAsync(AppDbContext db, Proposta p, CancellationToken ct)
    {
        if (p.UltimaRevisao) return;
        throw new RegraNegocioException(await MensagemAsync(db, CodigoProposta.De(p), p.UltimaRevisaoId, ct));
    }

    /// <summary>Código da revisão atual (para avisos), ou null se não houver.</summary>
    public static async Task<string?> CodigoAtualAsync(AppDbContext db, long? ultimaRevisaoId, CancellationToken ct, bool ignorarFiltros = false)
    {
        if (ultimaRevisaoId is null) return null;
        var q = ignorarFiltros ? db.Propostas.IgnoreQueryFilters() : db.Propostas;
        var atual = await q.AsNoTracking().Where(x => x.Id == ultimaRevisaoId)
            .Select(x => new { x.Prefixo, x.Tipo, x.Numero, x.Revisao, x.Id }).FirstOrDefaultAsync(ct);
        return atual is null ? null : CodigoProposta.Montar(atual.Prefixo, atual.Tipo, atual.Numero ?? atual.Id, atual.Revisao);
    }

    private static async Task<string> MensagemAsync(AppDbContext db, string codigo, long? ultimaRevisaoId, CancellationToken ct)
    {
        var atual = await CodigoAtualAsync(db, ultimaRevisaoId, ct);
        return atual is null
            ? $"{codigo} é uma revisão antiga e não pode ser alterada."
            : $"{codigo} é uma revisão antiga e não pode ser alterada. Use a revisão atual, {atual}.";
    }
}
