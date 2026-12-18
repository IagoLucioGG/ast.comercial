namespace AST.Comercial.Infrastructure.Automacoes;

/// <summary>
/// Automação em execução no escopo (um item da fila por escopo). O motor preenche; o publicador lê para marcar
/// os eventos que as ações geram: origem (para "impedir cascata") e profundidade (para cortar laços).
/// </summary>
public sealed class ContextoExecucaoAutomacao
{
    /// <summary>Limite de automações encadeadas: além disso o evento não é enfileirado.</summary>
    public const int ProfundidadeMaxima = 3;

    public long? AutomacaoId { get; set; }
    public int Profundidade { get; set; }
}
