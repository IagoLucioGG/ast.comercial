namespace AST.Comercial.Application.Interfaces;

public record EtiquetaResumoDto(long Id, string Nome, string? Cor);

public record ProximaAtividadeDto(long Id, string Titulo, DateTime? DataVencimento, string Tipo);

/// <summary>Indicadores de um negócio para o card do funil, o detalhe e o Ast.</summary>
public record IndicadorNegocioDto(
    long Id,
    string Situacao,
    int Saude,
    string Nivel,
    IReadOnlyList<string> Motivos,
    int DiasParado,
    int AtividadesAtrasadas,
    ProximaAtividadeDto? ProximaAtividade,
    IReadOnlyList<EtiquetaResumoDto> Etiquetas,
    int DiasNaEtapa = 0,
    int? PrazoEtapaDias = null,
    bool PrazoEtapaVencido = false);

public interface IIndicadoresNegocioServico
{
    /// <summary>Indicadores dos negócios informados que o usuário pode ver (os demais são ignorados).</summary>
    Task<IReadOnlyList<IndicadorNegocioDto>> ObterAsync(IReadOnlyCollection<long> ids, CancellationToken ct = default);

    /// <summary>
    /// Valores (já em texto) dos campos personalizados escolhidos para o card do kanban: negócio → campo → texto.
    /// Só dos negócios que o usuário vê e dos campos que ele pode ver; sem valor, o campo não aparece.
    /// </summary>
    Task<IReadOnlyDictionary<long, IReadOnlyDictionary<long, string>>> CamposCardAsync(
        IReadOnlyCollection<long> ids, IReadOnlyCollection<long> campoIds, CancellationToken ct = default);
    /// <summary>Define as etiquetas do negócio (substitui o conjunto atual).</summary>
    Task<IReadOnlyList<EtiquetaResumoDto>> DefinirEtiquetasAsync(long negocioId, IReadOnlyCollection<long> etiquetaIds, CancellationToken ct = default);
}
