using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Application.Interfaces;

/// <summary>Valor de um campo Assinatura como a tela recebe.</summary>
public sealed record AssinaturaValor(long ArquivoId, DateTime AssinadaEm, long? UsuarioId, string? UsuarioNome);

/// <summary>Assinatura desenhada de um campo Assinatura (imagem PNG no armazenamento de arquivos, com data e quem assinou).</summary>
public interface IAssinaturaCampoServico
{
    /// <summary>Guarda o desenho (PNG, bytes) como a assinatura do registro; uma nova assinatura substitui a anterior.</summary>
    Task<AssinaturaValor> AssinarAsync(EntidadeAlvo entidade, long registroId, long campoId, byte[] png, CancellationToken ct = default);
    /// <summary>Abre a imagem da assinatura; null se o registro não tem assinatura.</summary>
    Task<ArquivoBaixado?> BaixarAsync(EntidadeAlvo entidade, long registroId, long campoId, CancellationToken ct = default);
    Task<bool> RemoverAsync(EntidadeAlvo entidade, long registroId, long campoId, CancellationToken ct = default);
}
