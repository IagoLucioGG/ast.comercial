namespace AST.Comercial.Infrastructure.Arquivos;

/// <summary>
/// Onde os bytes dos arquivos enviados ficam (anexos de campos). A chave é gerada pelo servidor
/// (<c>{empresaId}/{guid}</c>) e guardada no banco; o nome original do arquivo nunca vira caminho.
/// A implementação atual grava em disco (<see cref="ArmazenamentoArquivosEmDisco"/>); outra (S3, Azure Blob) entra aqui.
/// </summary>
public interface IArmazenamentoArquivos
{
    Task SalvarAsync(string chave, Stream conteudo, CancellationToken ct = default);

    /// <summary>Abre o arquivo para leitura; null se não existir.</summary>
    Task<Stream?> AbrirAsync(string chave, CancellationToken ct = default);

    /// <summary>Apaga o arquivo (sem erro se já não existir).</summary>
    Task ExcluirAsync(string chave, CancellationToken ct = default);
}
