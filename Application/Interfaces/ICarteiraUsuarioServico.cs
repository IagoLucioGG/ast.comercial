using AST.Comercial.Application.Dtos;

namespace AST.Comercial.Application.Interfaces;

/// <summary>Carteira de um usuário (clientes, negócios, atividades e propostas em aberto) e sua transferência para outro usuário.</summary>
public interface ICarteiraUsuarioServico
{
    /// <summary>Quantidades da carteira. Null se o usuário não existe na empresa.</summary>
    Task<CarteiraUsuarioDto?> ObterAsync(long usuarioId, CancellationToken ct = default);

    /// <summary>
    /// Passa para <see cref="TransferirCarteiraRequest.DestinoId"/> a responsabilidade pelos tipos escolhidos.
    /// Tudo ou nada: qualquer falha desfaz a transferência inteira. Null se o usuário de origem não existe.
    /// </summary>
    Task<ResultadoTransferenciaDto?> TransferirAsync(long usuarioId, TransferirCarteiraRequest pedido, CancellationToken ct = default);
}
