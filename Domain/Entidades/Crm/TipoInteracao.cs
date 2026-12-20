namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Tipo de registro de interação configurável por empresa (Nota, Ligação feita, Visita, WhatsApp...).
/// Aparece na linha do tempo do registro. Ícone é uma classe do Material Design Icons (ex.: "mdi-phone-outline").
/// </summary>
public class TipoInteracao : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;
    public string? Icone { get; set; }
    public string? Cor { get; set; }
    public int Ordem { get; set; }
    /// <summary>Usado quando o registro é criado sem tipo. Só um por empresa.</summary>
    public bool Padrao { get; set; }

    /// <summary>Tipos criados para toda empresa nova (e para as existentes na migração). O primeiro é o padrão.</summary>
    public static readonly (string Nome, string Icone, string Cor)[] Iniciais =
    [
        ("Nota", "mdi-note-text-outline", "#64748b"),
        ("Ligação feita", "mdi-phone-outline", "#22c55e"),
        ("Visita", "mdi-car-outline", "#a855f7"),
        ("WhatsApp", "mdi-whatsapp", "#16a34a"),
        ("E-mail enviado", "mdi-email-outline", "#f59e0b"),
        ("Reunião realizada", "mdi-account-group-outline", "#3b82f6"),
    ];
}