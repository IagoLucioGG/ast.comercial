using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Propostas;

/// <summary>
/// Vencimento das propostas sem resposta (revisão atual): "Proposta vencendo" 3 dias antes da validade e
/// "Proposta expirada" quando ela passa. Cada evento sai uma vez por proposta (volta a valer se a validade mudar).
/// Roda em segundo plano para todas as empresas (cada evento leva a empresa da proposta).
/// </summary>
public static class VencimentoPropostas
{
    public static readonly TimeSpan Antecedencia = TimeSpan.FromDays(3);

    public sealed record Resultado(int Vencendo, int Expiradas);

    public static async Task<Resultado> ExecutarAsync(AppDbContext db, IFilaAutomacaoPublicador publicador, DateTime agora, CancellationToken ct)
    {
        var abertas = db.Propostas.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.Ativo && !p.IsTemplate && p.UltimaRevisao && p.StatusResposta == StatusRespostaProposta.Aguardando && p.DataExpiracao != null);

        var limite = agora.Add(Antecedencia);
        var vencendo = await abertas.Where(p => p.AvisoVencimentoEm == null && p.DataExpiracao > agora && p.DataExpiracao <= limite)
            .Select(p => new { p.Id, p.EmpresaId }).Take(500).ToListAsync(ct);
        var expiradas = await abertas.Where(p => p.ExpiracaoNotificadaEm == null && p.DataExpiracao <= agora)
            .Select(p => new { p.Id, p.EmpresaId }).Take(500).ToListAsync(ct);

        foreach (var p in vencendo)
        {
            // Marca antes de publicar: em caso de erro, o evento não sai duas vezes.
            var marcadas = await db.Propostas.IgnoreQueryFilters().Where(x => x.Id == p.Id && x.AvisoVencimentoEm == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.AvisoVencimentoEm, agora), ct);
            if (marcadas == 0) continue;
            await publicador.PublicarEventoAsync(new EventoAutomacao
            {
                EmpresaId = p.EmpresaId, RegistroId = p.Id, EntidadeAlvo = "Proposta", Gatilho = "PropostaVencendo", DisparadoPor = "Sistema (vencimento)",
            }, ct);
        }
        foreach (var p in expiradas)
        {
            var marcadas = await db.Propostas.IgnoreQueryFilters().Where(x => x.Id == p.Id && x.ExpiracaoNotificadaEm == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.ExpiracaoNotificadaEm, agora), ct);
            if (marcadas == 0) continue;
            await publicador.PublicarEventoAsync(new EventoAutomacao
            {
                EmpresaId = p.EmpresaId, RegistroId = p.Id, EntidadeAlvo = "Proposta", Gatilho = "PropostaExpirada", DisparadoPor = "Sistema (vencimento)",
            }, ct);
        }
        return new Resultado(vencendo.Count, expiradas.Count);
    }
}
