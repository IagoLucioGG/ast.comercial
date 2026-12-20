using System.Text.Json;
using AST.Comercial.Application.Dtos;

namespace AST.Comercial.Application.Interfaces;

/// <summary>Administração das conexões do RD Station (Configurações &gt; Integrações).</summary>
public interface IRdStationServico
{
    Task<(string? UrlBase, IReadOnlyList<ConexaoRdStationDto> Conexoes)> ListarAsync(CancellationToken ct = default);
    Task<ConexaoRdStationDto?> ObterAsync(long id, CancellationToken ct = default);
    Task<ConexaoRdStationDto> CriarAsync(ConexaoRdStationEntradaDto entrada, CancellationToken ct = default);
    Task<ConexaoRdStationDto?> AtualizarAsync(long id, ConexaoRdStationEntradaDto entrada, CancellationToken ct = default);
    Task<ConexaoRdStationDto?> DefinirHabilitadoAsync(long id, bool habilitado, CancellationToken ct = default);
    /// <summary>Gera outro token (a URL antiga deixa de funcionar).</summary>
    Task<ConexaoRdStationDto?> RegenerarTokenAsync(long id, CancellationToken ct = default);
    Task<bool> RemoverAsync(long id, CancellationToken ct = default);
    Task<CamposRdStationDto> CamposAsync(CancellationToken ct = default);
}

/// <summary>Webhook público (anônimo) de conversões do RD Station.</summary>
public interface IRdStationPublicoServico
{
    Task<EntradaRdResultado> ReceberAsync(string token, JsonElement corpo, string ip, CancellationToken ct = default);
}

public interface IChavesApiServico
{
    Task<IReadOnlyList<ChaveApiDto>> ListarAsync(CancellationToken ct = default);
    Task<ChaveApiCriadaDto> CriarAsync(ChaveApiEntradaDto entrada, CancellationToken ct = default);
    Task<bool> RevogarAsync(long id, CancellationToken ct = default);
}

public interface IHooksServico
{
    IReadOnlyList<EventoHookDto> Eventos();
    Task<IReadOnlyList<AssinaturaHookDto>> ListarAsync(bool todas, CancellationToken ct = default);
    Task<AssinaturaHookCriadaDto> AssinarAsync(AssinaturaHookEntradaDto entrada, CancellationToken ct = default);
    /// <summary>Cancela a assinatura (do próprio usuário; o administrador cancela qualquer uma).</summary>
    Task<bool> CancelarAsync(long id, bool administrador, CancellationToken ct = default);
    Task<IReadOnlyList<EntregaHookDto>> EntregasAsync(long assinaturaId, int top, CancellationToken ct = default);
    /// <summary>Corpo de exemplo do evento (o último registro visível da entidade ou, sem registros, um modelo).</summary>
    Task<object> AmostraAsync(string entidade, string evento, CancellationToken ct = default);
}

public interface IAgendaServico
{
    Task<AgendaLinkDto> ObterAsync(CancellationToken ct = default);
    /// <summary>Gera (ou troca) o link pessoal. O anterior deixa de funcionar.</summary>
    Task<AgendaLinkDto> GerarAsync(CancellationToken ct = default);
    Task<bool> RevogarAsync(CancellationToken ct = default);
    /// <summary>Calendário (texto iCalendar) do dono do token; nulo se o token não vale.</summary>
    Task<string?> CalendarioPorTokenAsync(string token, CancellationToken ct = default);
    /// <summary>.ics de uma atividade visível ao usuário atual; nulo se não existe.</summary>
    Task<string?> CalendarioDaAtividadeAsync(long atividadeId, CancellationToken ct = default);
}
