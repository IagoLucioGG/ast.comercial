using AST.Comercial.Application.Dtos;

namespace AST.Comercial.Application.Interfaces;

/// <summary>Administração dos formulários externos (exige permissão de formulários).</summary>
public interface IFormularioExternoServico
{
    Task<FormulariosExternosListaDto> ListarAsync(CancellationToken ct = default);
    Task<FormularioExternoDto?> ObterAsync(long id, CancellationToken ct = default);
    Task<FormularioExternoDto> CriarAsync(FormularioExternoEntradaDto entrada, CancellationToken ct = default);
    Task<FormularioExternoDto?> AtualizarAsync(long id, FormularioExternoEntradaDto entrada, CancellationToken ct = default);
    Task<FormularioExternoDto?> DefinirHabilitadoAsync(long id, bool habilitado, CancellationToken ct = default);
    Task<bool> RemoverAsync(long id, CancellationToken ct = default);
    /// <summary>Campos do sistema e personalizados (de Cliente, Contato e Negócio) que o formulário aceita.</summary>
    Task<IReadOnlyList<CampoDisponivelFormularioExternoDto>> CamposDisponiveisAsync(CancellationToken ct = default);
    Task<IReadOnlyList<EnvioFormularioExternoDto>?> EnviosAsync(long id, int top, CancellationToken ct = default);
}

/// <summary>Página pública (anônima) do formulário externo.</summary>
public interface IFormularioExternoPublicoServico
{
    Task<FormularioExternoPublicoDto?> ObterAsync(string token, CancellationToken ct = default);
    Task<EnvioFormularioExternoResultado> EnviarAsync(string token, EnvioFormularioExternoEntradaDto entrada, string ip, CancellationToken ct = default);
}
