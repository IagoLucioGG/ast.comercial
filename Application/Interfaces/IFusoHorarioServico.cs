namespace AST.Comercial.Application.Interfaces;

/// <summary>Opção da lista de fusos da tela de configurações.</summary>
public sealed record FusoOpcaoDto(string Id, string Nome, string Grupo, string HoraAtual, string Deslocamento);

/// <summary>
/// Fuso horário da conta (empresa). Um só ponto resolve o <see cref="TimeZoneInfo"/> de cada empresa:
/// aceita id IANA ou do Windows, guarda em cache e cai em America/Sao_Paulo quando o id é inválido.
/// </summary>
public interface IFusoHorarioServico
{
    /// <summary>Fuso da empresa da requisição atual.</summary>
    Task<TimeZoneInfo> AtualAsync(CancellationToken ct = default);

    Task<TimeZoneInfo> ObterAsync(long empresaId, CancellationToken ct = default);

    /// <summary>Descarta o cache (chamado ao salvar os dados da empresa).</summary>
    void Invalidar(long empresaId);

    /// <summary>Fusos do Brasil e os principais do mundo, com a hora atual de cada um.</summary>
    IReadOnlyList<FusoOpcaoDto> Opcoes();
}
