using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Application.Dtos;

// ---------------------------------------------------------------- RD Station

/// <summary>Uma linha do mapeamento: caminho no lead do RD (ex.: "personal_phone", "custom_fields.cf_cargo") → campo do CRM ("PessoaContato.Telefone", "Campo.12").</summary>
public sealed record MapeamentoRdDto(string Origem, string Destino);

public sealed class ConexaoRdStationEntradaDto
{
    public string? Nome { get; set; }
    public long FunilId { get; set; }
    public long EtapaId { get; set; }
    public long? ResponsavelId { get; set; }
    public List<long>? UsuariosRodizio { get; set; }
    public long? EtiquetaId { get; set; }
    public string? Duplicados { get; set; }
    /// <summary>Vazio: vale o mapeamento padrão.</summary>
    public List<MapeamentoRdDto>? Mapeamento { get; set; }
}

public sealed class ConexaoRdStationDto
{
    public long Id { get; set; }
    public string Nome { get; set; } = "";
    public bool Habilitado { get; set; }
    public string Token { get; set; } = "";
    /// <summary>Caminho público do webhook (sem o endereço do servidor).</summary>
    public string Caminho { get; set; } = "";
    public long FunilId { get; set; }
    public long EtapaId { get; set; }
    public long? ResponsavelId { get; set; }
    public List<long> UsuariosRodizio { get; set; } = [];
    public long? EtiquetaId { get; set; }
    public string Duplicados { get; set; } = "";
    public List<MapeamentoRdDto> Mapeamento { get; set; } = [];
    public int TotalRecebidos { get; set; }
    public DateTime? UltimoRecebimentoEm { get; set; }
    public string? UltimoErro { get; set; }
    public DateTime? UltimoErroEm { get; set; }
    public DateTime CriadoEm { get; set; }
}

public sealed record OpcaoRdDto(string Valor, string Rotulo);
public sealed record CamposRdStationDto(IReadOnlyList<OpcaoRdDto> Origens, IReadOnlyList<OpcaoRdDto> Destinos, IReadOnlyList<MapeamentoRdDto> Padrao);

public enum ResultadoLeadRd { Criado, Duplicado, Ignorado }
public sealed record LeadRdResultado(ResultadoLeadRd Resultado, string? Motivo = null);

public enum ResultadoEntradaRd { Ok, NaoEncontrado, LimiteExcedido, Invalido }
public sealed record EntradaRdResultado(ResultadoEntradaRd Resultado, int Criados = 0, int Duplicados = 0, IReadOnlyList<string>? Avisos = null, string? Erro = null);

// ---------------------------------------------------------------- Chaves de API

public sealed class ChaveApiEntradaDto
{
    public string? Nome { get; set; }
    public long UsuarioId { get; set; }
}

public sealed record ChaveApiDto(long Id, string Nome, string Prefixo, long UsuarioId, string? UsuarioNome, DateTime CriadaEm, DateTime? UltimoUsoEm, DateTime? RevogadaEm);
/// <summary>Resposta da criação: a chave completa só aparece aqui.</summary>
public sealed record ChaveApiCriadaDto(ChaveApiDto Chave, string Valor);

// ---------------------------------------------------------------- REST hooks

public sealed class AssinaturaHookEntradaDto
{
    public string? Evento { get; set; }
    public string? Entidade { get; set; }
    public string? Url { get; set; }
    /// <summary>Opcional: segredo do HMAC escolhido por quem assina. Sem ele, o servidor gera um.</summary>
    public string? Segredo { get; set; }
}

public sealed record AssinaturaHookDto(long Id, string Evento, string Entidade, string Url, DateTime CriadaEm, long UsuarioId, int FalhasSeguidas, DateTime? UltimaEntregaEm);
public sealed record AssinaturaHookCriadaDto(long Id, string Evento, string Entidade, string Url, string Segredo);
public sealed record EntregaHookDto(long Id, Guid Identificador, string Evento, string Entidade, long RegistroId, string Status, int Tentativas, int? UltimoStatusHttp, string? UltimoErro, DateTime CriadaEm, DateTime? EnviadaEm, DateTime ProximaTentativaEm);
public sealed record EventoHookDto(string Entidade, string Evento, string Descricao);

// ---------------------------------------------------------------- Agenda

public sealed record AgendaLinkDto(bool Ativo, string? Caminho, string? Token);
