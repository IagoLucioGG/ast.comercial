namespace AST.Comercial.Application.Interfaces;

/// <summary>
/// "Não lido" dos negócios: por usuário, guarda quando ele abriu o negócio. O negócio fica não lido para o responsável
/// e os colaboradores quando outra pessoa (ou automação/integração) alterou o negócio, registrou interação, atividade
/// ou proposta depois dessa abertura. Só vale em funis com "Destacar negócios com atualização não lida".
/// </summary>
public interface INegocioLeituraServico
{
    /// <summary>Marca o negócio como aberto agora pelo usuário atual. Não gera histórico nem notifica ninguém.</summary>
    Task MarcarLidoAsync(long negocioId, CancellationToken ct = default);

    /// <summary>Ids (até 1000) dos negócios com novidades para o usuário atual, no funil informado ou em todos.</summary>
    Task<IReadOnlyList<long>> NaoLidosAsync(long? funilId, CancellationToken ct = default);
}