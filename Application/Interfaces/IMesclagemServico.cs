using AST.Comercial.Application.Dtos;
using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Application.Interfaces;

/// <summary>Mesclagem de duplicados de clientes, contatos e negócios (EntidadeAlvo.Cliente, PessoaContato ou Negocio).</summary>
public interface IMesclagemServico
{
    /// <summary>Campos lado a lado e quantidade de vínculos que seriam movidos. Não grava nada.</summary>
    Task<ComparacaoMesclagemDto> CompararAsync(EntidadeAlvo tipo, long mantemId, long removeId, CancellationToken ct = default);

    /// <summary>Aplica os valores escolhidos, move os vínculos e inativa o registro que sai, numa transação.</summary>
    Task<ResultadoMesclagemDto> MesclarAsync(EntidadeAlvo tipo, MesclarRequest pedido, CancellationToken ct = default);

    /// <summary>Grupos de possíveis duplicados (clientes e contatos), agrupados no banco e paginados.</summary>
    Task<PaginaDuplicadosDto> ListarDuplicadosAsync(EntidadeAlvo tipo, string? criterio, int pagina, int tamanho, CancellationToken ct = default);
}
