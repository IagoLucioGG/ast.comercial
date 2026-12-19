using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Propostas;
using AST.Comercial.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AST.Comercial.Infrastructure.Automacoes;

/// <summary>A cada 10 minutos, dispara "Proposta vencendo" e "Proposta expirada" (<see cref="VencimentoPropostas"/>).</summary>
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
            await Task.Delay(TimeSpan.FromMinutes(10), stoppingToken);
        }
    }
}
