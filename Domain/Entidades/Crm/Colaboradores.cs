namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Usuário que colabora no negócio sem ser o responsável. No escopo "Próprios" o colaborador alcança o negócio
/// como se fosse dele; no escopo "Equipe", vale o colaborador ser da equipe.
/// </summary>
public class ColaboradorNegocio
{
    public long NegocioId { get; set; }
    public Negocio Negocio { get; set; } = null!;

    public long UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;

    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
}

/// <summary>Usuário que colabora no cliente (e, por ele, nos contatos do cliente) sem ser o responsável.</summary>
public class ColaboradorCliente
{
    public long ClienteId { get; set; }
    public Cliente Cliente { get; set; } = null!;

    public long UsuarioId { get; set; }
    public Usuario Usuario { get; set; } = null!;

    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
}
