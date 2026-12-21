using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Negocios;
using AST.Comercial.Application.Propostas;
using AST.Comercial.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AST.Comercial.Infrastructure.Automacoes;

/// <summary>
/// A cada 10 minutos, dispara "Proposta vencendo" e "Proposta expirada" (<see cref="VencimentoPropostas"/>)
/// e o "Vencido" dos negócios que passaram do prazo da etapa (<see cref="VencimentoEtapaNegocios"/>).
/// </summary>
public class VencimentoPropostasService(IServiceScopeFactory scopeFactory, ILogger<VencimentoPropostasService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var publicador = scope.ServiceProvider.GetRequiredService<IFilaAutomacaoPublicador>();
                var r = await VencimentoPropostas.ExecutarAsync(db, publicador, DateTime.UtcNow, stoppingToken);
                if (r.Vencendo + r.Expiradas > 0)
                    logger.LogInformation("Vencimento de propostas: {Vencendo} vencendo, {Expiradas} expiradas", r.Vencendo, r.Expiradas);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Erro ao verificar o vencimento das propostas"); }

            try
            {
                using var scope = scopeFactory.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var publicador = scope.ServiceProvider.GetRequiredService<IFilaAutomacaoPublicador>();
                var n = await VencimentoEtapaNegocios.ExecutarAsync(db, publicador, DateTime.UtcNow, stoppingToken);
                if (n > 0) logger.LogInformation("Prazo da etapa: {Negocios} negócios vencidos", n);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Erro ao verificar o prazo da etapa dos negócios"); }

            try
            {
                var n = await SincronizacaoAssinaturas.ExecutarAsync(scopeFactory, logger, stoppingToken);
                if (n > 0) logger.LogInformation("Assinatura eletrônica: {Envelopes} envios mudaram de situação", n);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Erro ao consultar as assinaturas eletrônicas pendentes"); }
            await Task.Delay(TimeSpan.FromMinutes(10), stoppingToken);
        }
    }
}
