using System.Text.Json;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Negocios;

/// <summary>
/// Gatilho "Vencido" do negócio: o negócio aberto passou do prazo da etapa (DiasParaExpirar contado desde EtapaDesde).
/// Sai uma vez por entrada na etapa: o varredor marca PrazoEtapaNotificadoEm antes de publicar, e a marca só vale
/// enquanto for posterior a EtapaDesde (mudou de etapa, a entrada nova volta a valer). Roda em segundo plano para todas as empresas.
/// </summary>
public static class VencimentoEtapaNegocios
{
    private const int LoteMaximo = 500;

    public static async Task<int> ExecutarAsync(AppDbContext db, IFilaAutomacaoPublicador publicador, DateTime agora, CancellationToken ct)
    {
        // TENANT: escopo de fundo sem empresa; filtros explícitos (Ativo e aberto) e cada evento leva a empresa do negócio.
        var vencidos = await db.Negocios.IgnoreQueryFilters().AsNoTracking()
            .Where(n => n.Ativo && n.FechadoEm == null
                && (n.Status == null || n.Status.TipoBase == TipoStatusNegocio.Aberto)
                && n.Etapa.DiasParaExpirar > 0
                && (n.PrazoEtapaNotificadoEm == null || n.PrazoEtapaNotificadoEm < n.EtapaDesde)
                && n.EtapaDesde.AddDays((double)n.Etapa.DiasParaExpirar!.Value) < agora)
            .OrderBy(n => n.Id)
            .Select(n => new { n.Id, n.EmpresaId, n.EtapaId, n.EtapaDesde, Etapa = n.Etapa.Nome, Prazo = n.Etapa.DiasParaExpirar })
            .Take(LoteMaximo)
            .ToListAsync(ct);

        var disparados = 0;
        foreach (var n in vencidos)
        {
            // Marca antes de publicar (e só se a entrada na etapa continua a mesma): em caso de erro, o evento não sai duas vezes.
            var marcados = await db.Negocios.IgnoreQueryFilters()
                .Where(x => x.Id == n.Id && x.EtapaDesde == n.EtapaDesde && x.FechadoEm == null
                    && (x.PrazoEtapaNotificadoEm == null || x.PrazoEtapaNotificadoEm < x.EtapaDesde))
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.PrazoEtapaNotificadoEm, agora), ct);
            if (marcados == 0) continue;

            await publicador.PublicarEventoAsync(new EventoAutomacao
            {
                EmpresaId = n.EmpresaId, RegistroId = n.Id, EntidadeAlvo = "Negocio", Gatilho = "Vencido",
                DadosEvento = JsonSerializer.Serialize(new Dictionary<string, object?>
                {
                    ["EtapaId"] = n.EtapaId,
                    ["Etapa"] = n.Etapa,
                    ["PrazoEtapaDias"] = n.Prazo,
                    ["DiasNaEtapa"] = PrazoEtapa.DiasNaEtapa(n.EtapaDesde, agora),
                }),
                DisparadoPor = "Sistema (prazo da etapa)",
            }, ct);
            disparados++;
        }
        return disparados;
    }
}
