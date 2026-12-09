namespace AST.Comercial.Application.Interfaces;

public record ColaboradorDto(long Id, string Nome, string? FotoUrl);

/// <summary>Colaboradores de negócios e clientes (usuários que trabalham o registro junto com o responsável).</summary>
public interface IColaboradorServico
{
    Task<IReadOnlyList<ColaboradorDto>> ListarDoNegocioAsync(long negocioId, CancellationToken ct = default);
    Task<IReadOnlyList<ColaboradorDto>> DefinirDoNegocioAsync(long negocioId, IReadOnlyCollection<long> usuarioIds, CancellationToken ct = default);
    Task<IReadOnlyList<ColaboradorDto>> ListarDoClienteAsync(long clienteId, CancellationToken ct = default);
    Task<IReadOnlyList<ColaboradorDto>> DefinirDoClienteAsync(long clienteId, IReadOnlyCollection<long> usuarioIds, CancellationToken ct = default);
}
