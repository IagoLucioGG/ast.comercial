using AST.Comercial.Application.Interfaces;
using AST.Comercial.Infrastructure.Assinatura;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
namespace AST.Comercial.Infrastructure.Automacoes;
/// <summary>
/// Consulta periódica das assinaturas pendentes (reserva do webhook). Cada envelope é consultado num escopo próprio, porque
/// o contexto leva a empresa do envelope; o resultado é aplicado pela mesma rotina do webhook e é idempotente.
/// Falha de um envelope (provedor fora do ar, credencial trocada) não impede os demais.
/// </summary>
public static class SincronizacaoAssinaturas
{
    /// <summary>Devolve quantos envelopes mudaram de situação.</summary>
    public static async Task<int> ExecutarAsync(IServiceScopeFactory fabrica, ILogger logger, CancellationToken ct)
    {
        List<(long Id, long EmpresaId)> pendentes;
        using (var escopo = fabrica.CreateScope())
            pendentes = await escopo.ServiceProvider.GetRequiredService<IAssinaturaPropostaServico>().ListarPendentesAsync(ct);
        var mudaram = 0;
        foreach (var (id, empresaId) in pendentes)
        {
            try
            {
                using var escopo = fabrica.CreateScope();
                if (await escopo.ServiceProvider.GetRequiredService<IAssinaturaPropostaServico>().SincronizarAsync(id, empresaId, ct)) mudaram++;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (ProvedorAssinaturaException e) { logger.LogWarning("Assinatura {Envelope}: {Mensagem}", id, e.Message); }
            catch (Exception e) { logger.LogError(e, "Erro ao consultar a assinatura {Envelope}", id); }
        }
        return mudaram;
    }
}
