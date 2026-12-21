using AST.Comercial.Domain.Entidades;
using Microsoft.AspNetCore.OData.Deltas;

namespace AST.Comercial.Application.Interfaces;

public interface ICampoServico
{
    IQueryable<Campo> ObterTodos();
    Task<Campo?> ObterPorIdAsync(long id, CancellationToken ct = default);
    Task<Campo> CriarAsync(Delta<Campo> delta, CancellationToken ct = default);
    Task<Campo?> AtualizarAsync(long id, Delta<Campo> delta, CancellationToken ct = default);
    Task<bool> RemoverAsync(long id, CancellationToken ct = default);

    IQueryable<OpcaoCampo> ObterOpcoes();
    Task<OpcaoCampo> CriarOpcaoAsync(Delta<OpcaoCampo> delta, CancellationToken ct = default);
    Task<OpcaoCampo?> AtualizarOpcaoAsync(long id, Delta<OpcaoCampo> delta, CancellationToken ct = default);
    Task<bool> RemoverOpcaoAsync(long id, CancellationToken ct = default);

    Task<List<RegraCampoDto>> ListarRegrasAsync(long? campoId, EntidadeAlvo? entidade, CancellationToken ct = default);
    Task<RegraCampoDto> CriarRegraAsync(RegraCampoRequest corpo, CancellationToken ct = default);
    Task<RegraCampoDto?> AtualizarRegraAsync(long id, RegraCampoRequest corpo, CancellationToken ct = default);
    Task<bool> RemoverRegraAsync(long id, CancellationToken ct = default);

    IQueryable<ConfiguracaoCampo> ObterConfiguracoes();
    Task<ConfiguracaoCampo> CriarConfiguracaoAsync(Delta<ConfiguracaoCampo> delta, CancellationToken ct = default);
    Task<ConfiguracaoCampo?> AtualizarConfiguracaoAsync(long id, Delta<ConfiguracaoCampo> delta, CancellationToken ct = default);
    Task<bool> RemoverConfiguracaoAsync(long id, CancellationToken ct = default);

    IQueryable<ValorCampo> ObterValores();
    Task<ValorCampo> CriarValorAsync(Delta<ValorCampo> delta, CancellationToken ct = default);
    Task<ValorCampo?> AtualizarValorAsync(long id, Delta<ValorCampo> delta, CancellationToken ct = default);
    Task<bool> RemoverValorAsync(long id, CancellationToken ct = default);
}

/// <summary>Regra de campo como a tela vê e envia (JSON comum: o valor da comparação é de qualquer tipo).</summary>
public sealed record RegraCampoDto(
    long Id, long CampoId, long CampoOrigemId, OperadorRegra Operador,
    System.Text.Json.JsonElement? ValorComparacao, AcaoRegra Acao, string? FormulaCondicao);

public sealed record RegraCampoRequest(
    long CampoId, long CampoOrigemId, OperadorRegra Operador,
    System.Text.Json.JsonElement? ValorComparacao, AcaoRegra Acao, string? FormulaCondicao);
