namespace AST.Comercial.Domain.Entidades;

public enum ModoAcessoSuporte { SomenteLeitura = 0, LeituraEscrita = 1 }

/// <summary>
/// Liberação temporária para o suporte da plataforma entrar na conta. O administrador da empresa libera por N horas,
/// com motivo e modo (somente leitura ou leitura e escrita), e pode revogar a qualquer momento.
/// </summary>
public class LiberacaoSuporte : EntidadeBase
{
    public long LiberadoPorId { get; set; }
    public string LiberadoPorNome { get; set; } = string.Empty;
    public string Motivo { get; set; } = string.Empty;
    public ModoAcessoSuporte Modo { get; set; }
    public DateTime InicioEm { get; set; } = DateTime.UtcNow;
    public DateTime ExpiraEm { get; set; }
    public DateTime? RevogadaEm { get; set; }
    public string? RevogadaPorNome { get; set; }
    /// <summary>A liberação nasceu da política "Permitir" (sem pedido do administrador).</summary>
    public bool PorPolitica { get; set; }
    public DateTime? UltimoAcessoEm { get; set; }

    public bool VigenteEm(DateTime agora) => RevogadaEm is null && ExpiraEm > agora;
}

/// <summary>Trilha do acesso do suporte: liberação, revogação, entradas, negativas e cada requisição feita na sessão.</summary>
public class EventoSuporte : EntidadeBase
{
    public long? LiberacaoSuporteId { get; set; }
    public DateTime Em { get; set; } = DateTime.UtcNow;
    /// <summary>Liberada, Revogada, Entrada, Negada, Requisicao, Bloqueada.</summary>
    public string Tipo { get; set; } = string.Empty;
    /// <summary>Quem fez: o administrador (liberar/revogar) ou o profissional do suporte.</summary>
    public string Autor { get; set; } = string.Empty;
    public string? Detalhe { get; set; }
}
