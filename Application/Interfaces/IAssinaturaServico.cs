using AST.Comercial.Application.Dtos;
using AST.Comercial.Infrastructure.Assinatura;
namespace AST.Comercial.Application.Interfaces;

/// <summary>Provedor e credenciais prontos para usar (já decifrados, só em memória).</summary>
public sealed record ProvedorConfigurado(IProvedorAssinatura Provedor, CredenciaisAssinatura Credenciais, bool Habilitado);

public interface IConfiguracaoAssinaturaServico
{
    Task<ConfiguracaoAssinaturaDto> ObterAsync(CancellationToken ct = default);
    Task<ConfiguracaoAssinaturaDto> SalvarAsync(SalvarConfiguracaoAssinaturaDto dto, CancellationToken ct = default);
    /// <summary>Chama o provedor com as credenciais salvas. Lança <see cref="ProvedorAssinaturaException"/> se falhar.</summary>
    Task TestarAsync(CancellationToken ct = default);
    /// <summary>Provedor da empresa atual com as credenciais; null se não houver provedor e credenciais completos.</summary>
    Task<ProvedorConfigurado?> ResolverAsync(CancellationToken ct = default);
}

public interface IAssinaturaPropostaServico
{
    /// <summary>Situação da assinatura da proposta; null se a proposta não existe.</summary>
    Task<AssinaturaPropostaDto?> ObterAsync(long propostaId, CancellationToken ct = default);
    /// <summary>Gera o PDF atual, cria o envelope no provedor e guarda o vínculo; null se a proposta não existe.</summary>
    Task<AssinaturaPropostaDto?> EnviarAsync(long propostaId, EnviarAssinaturaRequest pedido, CancellationToken ct = default);
    Task<AssinaturaPropostaDto?> CancelarAsync(long propostaId, CancellationToken ct = default);
    /// <summary>Consulta o provedor agora e aplica o que mudou.</summary>
    Task<AssinaturaPropostaDto?> AtualizarAsync(long propostaId, CancellationToken ct = default);
    /// <summary>PDF assinado do último envio concluído; null se não houver.</summary>
    Task<ArquivoAssinado?> BaixarAssinadoAsync(long propostaId, CancellationToken ct = default);
    /// <summary>Aviso do provedor (anônimo): confere a assinatura e, só então, consulta o provedor e aplica o resultado.</summary>
    Task<ResultadoWebhookAssinatura> ProcessarWebhookAsync(string provedor, byte[] corpo, string? contentType, IReadOnlyDictionary<string, string> cabecalhos, CancellationToken ct = default);
    /// <summary>Envelopes aguardando assinatura de todas as empresas (consulta periódica).</summary>
    Task<List<(long Id, long EmpresaId)>> ListarPendentesAsync(CancellationToken ct = default);
    /// <summary>Consulta um envelope pendente e aplica o resultado (idempotente). Define a empresa do contexto.</summary>
    Task<bool> SincronizarAsync(long envelopeId, long empresaId, CancellationToken ct = default);
}
