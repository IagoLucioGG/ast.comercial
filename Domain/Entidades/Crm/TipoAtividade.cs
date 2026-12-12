namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Tipo de atividade/tarefa configurável por empresa (Tarefa, Ligação, E-mail, Reunião, Nota, ou os que o
/// administrador criar). Ícone é uma classe do Material Design Icons (ex.: "mdi-phone-outline").
/// </summary>
public class TipoAtividade : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;
    public string? Icone { get; set; }
    public string? Cor { get; set; }
    public int Ordem { get; set; }
    /// <summary>Usado quando a atividade é criada sem tipo. Só um por empresa.</summary>
    public bool Padrao { get; set; }

    /// <summary>Tipos criados para toda empresa nova (e para as existentes na migração que tirou o enum fixo).</summary>
    public static readonly (string Nome, string Icone, string Cor)[] Iniciais =
    [
        ("Tarefa", "mdi-checkbox-marked-circle-outline", "#3b82f6"),
        ("Ligação", "mdi-phone-outline", "#22c55e"),
        ("E-mail", "mdi-email-outline", "#f59e0b"),
        ("Reunião", "mdi-account-group-outline", "#a855f7"),
        ("Nota", "mdi-note-text-outline", "#64748b"),
    ];
}
