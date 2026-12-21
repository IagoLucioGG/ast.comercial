using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Application.Interfaces;

public sealed record ArquivoCampoDto(long Id, string Nome, long Tamanho, string Tipo);

/// <summary>Arquivo aberto para download: o chamador devolve o fluxo com o nome original e <c>Content-Disposition: attachment</c>.</summary>
public sealed record ArquivoBaixado(Stream Conteudo, string Nome, string Tipo, long Tamanho);

/// <summary>Arquivos dos campos Anexo de um registro (envio, download e exclusão).</summary>
public interface IAnexoCampoServico
{
    /// <summary>
    /// Valida (tamanho, extensão e conteúdo real) e guarda o arquivo no campo do registro. Campo de um arquivo só: o novo substitui o antigo.
    /// <paramref name="conteudo"/> precisa permitir posicionamento (o servidor lê o início para conferir o formato).
    /// </summary>
    Task<ArquivoCampoDto> EnviarAsync(EntidadeAlvo entidade, long registroId, long campoId, string? nomeOriginal, Stream conteudo, CancellationToken ct = default);

    /// <summary>Abre o arquivo. Só para quem vê o registro e o campo; null se o arquivo não pertence a este campo e registro.</summary>
    Task<ArquivoBaixado?> BaixarAsync(EntidadeAlvo entidade, long registroId, long campoId, long arquivoId, CancellationToken ct = default);

    Task<bool> RemoverAsync(EntidadeAlvo entidade, long registroId, long campoId, long arquivoId, CancellationToken ct = default);
}
