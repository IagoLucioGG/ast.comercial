namespace AST.Comercial.Application.Interfaces;

public sealed record ItemListaOpcoesDto(long Id, string Rotulo, int Ordem, string? Cor, bool Inativo, bool EmUso);
public sealed record CampoDaListaDto(long Id, string Nome, string Entidade);
public sealed record ListaOpcoesDto(long Id, string Nome, string? Descricao, IReadOnlyList<ItemListaOpcoesDto> Itens, IReadOnlyList<CampoDaListaDto> Campos);

/// <param name="Id">Vazio = item novo.</param>
public sealed record ItemListaOpcoesRequest(long? Id, string? Rotulo, int? Ordem, string? Cor, bool Inativo);
public sealed record ListaOpcoesRequest(string? Nome, string? Descricao, List<ItemListaOpcoesRequest>? Itens);

/// <summary>Listas de opções reutilizáveis dos campos Lista e MultiLista.</summary>
public interface IListaOpcoesServico
{
    Task<List<ListaOpcoesDto>> ListarAsync(CancellationToken ct = default);
    Task<ListaOpcoesDto?> ObterAsync(long id, CancellationToken ct = default);
    Task<ListaOpcoesDto> CriarAsync(ListaOpcoesRequest corpo, CancellationToken ct = default);

    /// <summary>Troca nome, descrição e itens. Item que não vem na lista é retirado: inativado se em uso, apagado se não. Atualiza todos os campos que usam a lista.</summary>
    Task<ListaOpcoesDto?> AtualizarAsync(long id, ListaOpcoesRequest corpo, CancellationToken ct = default);

    /// <summary>Só apaga lista que nenhum campo usa.</summary>
    Task<bool> RemoverAsync(long id, CancellationToken ct = default);
}
