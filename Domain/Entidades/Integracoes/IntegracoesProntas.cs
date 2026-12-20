namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Entrada de leads do RD Station Marketing. A URL pública do webhook leva o <see cref="Token"/> (256 bits,
/// gerado pelo servidor); a empresa vem do token, nunca de um id.
/// </summary>
public class ConexaoRdStation : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;
    /// <summary>Segredo da URL pública. Nunca aparece em listagens além da própria tela de configuração.</summary>
    public string Token { get; set; } = string.Empty;
    /// <summary>Desligada: a URL responde 404.</summary>
    public bool Habilitado { get; set; } = true;
    public long FunilId { get; set; }
    public long EtapaId { get; set; }
    /// <summary>Responsável fixo. Vazio com <see cref="UsuariosRodizio"/> preenchido = rodízio.</summary>
    public long? ResponsavelId { get; set; }
    public List<long> UsuariosRodizio { get; set; } = [];
    public int ContadorRodizio { get; set; }
    public long? EtiquetaId { get; set; }
    public DuplicadosFormularioExterno Duplicados { get; set; } = DuplicadosFormularioExterno.UsarExistente;
    /// <summary>Lista JSON de { origem, destino }: caminho no lead do RD → campo do CRM ("Cliente.Nome", "Campo.12").</summary>
    public string MapeamentoJson { get; set; } = "[]";
    public int TotalRecebidos { get; set; }
    public DateTime? UltimoRecebimentoEm { get; set; }
    /// <summary>Último lead que não pôde ser criado (para o admin ver o motivo).</summary>
    public string? UltimoErro { get; set; }
    public DateTime? UltimoErroEm { get; set; }
}

/// <summary>Conversão de lead já processada (idempotência: o RD reenvia o mesmo evento quando não recebe 2xx a tempo).</summary>
public class EventoLeadRdStation : EntidadeBase
{
    public long ConexaoRdStationId { get; set; }
    public ConexaoRdStation ConexaoRdStation { get; set; } = null!;
    /// <summary>"{id ou uuid do lead}|{identificador da conversão}".</summary>
    public string Chave { get; set; } = string.Empty;
    public long ClienteId { get; set; }
    public long NegocioId { get; set; }
}

/// <summary>
/// Chave de API (Zapier, Make, n8n...) de uma empresa. Só o hash SHA-256 é guardado; a chave aparece uma vez, ao criar.
/// Age como o <see cref="UsuarioId"/> (usuário de integração): vale o perfil de acesso dele.
/// </summary>
public class ChaveApi : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;
    /// <summary>Início da chave, para o admin reconhecê-la na lista.</summary>
    public string Prefixo { get; set; } = string.Empty;
    [System.Runtime.Serialization.IgnoreDataMember]
    [System.Text.Json.Serialization.JsonIgnore]
    public string Hash { get; set; } = string.Empty;
    public long UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    public DateTime? UltimoUsoEm { get; set; }
    public DateTime? RevogadaEm { get; set; }
}

/// <summary>Inscrição REST hook: quando <see cref="Evento"/> acontece em <see cref="Entidade"/>, o sistema faz POST em <see cref="UrlDestino"/>.</summary>
public class AssinaturaHook : EntidadeBase
{
    public long UsuarioId { get; set; }
    public long? ChaveApiId { get; set; }
    /// <summary>Gatilho (Criado, Editado, EtapaMudou...).</summary>
    public string Evento { get; set; } = string.Empty;
    public EntidadeAlvo Entidade { get; set; }
    public string UrlDestino { get; set; } = string.Empty;
    /// <summary>Segredo do HMAC, protegido com o Data Protection. Nunca exposto.</summary>
    [System.Runtime.Serialization.IgnoreDataMember]
    [System.Text.Json.Serialization.JsonIgnore]
    public string SegredoProtegido { get; set; } = string.Empty;
    public int FalhasSeguidas { get; set; }
    public DateTime? UltimaEntregaEm { get; set; }
}

public enum StatusEntregaHook { Pendente = 0, Enviada = 1, Falhou = 2 }

/// <summary>Uma entrega de evento para uma inscrição, com tentativas e último erro (registro de falhas).</summary>
public class EntregaHook : EntidadeBase
{
    public long AssinaturaHookId { get; set; }
    public AssinaturaHook AssinaturaHook { get; set; } = null!;
    /// <summary>Identificador enviado no cabeçalho X-AST-Delivery.</summary>
    public Guid Identificador { get; set; } = Guid.NewGuid();
    public string Evento { get; set; } = string.Empty;
    public EntidadeAlvo Entidade { get; set; }
    public long RegistroId { get; set; }
    public string Corpo { get; set; } = string.Empty;
    public StatusEntregaHook Status { get; set; } = StatusEntregaHook.Pendente;
    public int Tentativas { get; set; }
    public DateTime ProximaTentativaEm { get; set; } = DateTime.UtcNow;
    public int? UltimoStatusHttp { get; set; }
    public string? UltimoErro { get; set; }
    public DateTime? EnviadaEm { get; set; }
}

/// <summary>Link pessoal secreto (.ics) da agenda de um usuário. Revogar = desativar; gerar de novo cria outro token.</summary>
public class TokenAgenda : EntidadeBase
{
    public long UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;
    public string Token { get; set; } = string.Empty;
    public DateTime? UltimoAcessoEm { get; set; }
}
