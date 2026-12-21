using System.Text.Json;
using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Application.Interfaces;

/// <summary>Valores dos campos personalizados (não nativos) de um registro: cliente, negócio, contato etc.</summary>
public interface IValorCampoRegistroServico
{
    /// <summary>campoId → valor simples (texto, número, data, bool ou id da opção).</summary>
    Task<Dictionary<long, object?>> ObterAsync(EntidadeAlvo entidade, long registroId, CancellationToken ct = default);

    /// <summary>Grava os valores informados. Valor vazio limpa o campo (e falha se o campo for obrigatório).</summary>
    Task SalvarAsync(EntidadeAlvo entidade, long registroId, IReadOnlyDictionary<long, JsonElement> valores, CancellationToken ct = default);

    /// <summary>Como <see cref="SalvarAsync(EntidadeAlvo, long, IReadOnlyDictionary{long, JsonElement}, CancellationToken)"/>, informando a origem (Tela, Importação...) do aceite dos campos Consentimento marcados.</summary>
    Task SalvarAsync(EntidadeAlvo entidade, long registroId, IReadOnlyDictionary<long, JsonElement> valores, string origemConsentimento, CancellationToken ct = default);
    /// <summary>
    /// Itens que um campo Lista, MultiLista ou Referência oferece agora (já com o filtro de itens aplicado), com busca por nome.
    /// <paramref name="registroId"/> 0 = registro novo; <paramref name="edicao"/> traz o que está digitado (a fórmula do filtro enxerga).
    /// </summary>
    Task<List<Campos.ItemEscolha>> BuscarOpcoesAsync(EntidadeAlvo entidade, long registroId, long campoId, string? busca,
        Infrastructure.Formulas.ValoresEmEdicao? edicao, CancellationToken ct = default);
}
