namespace AST.Comercial.Domain.Entidades;

public enum EventoConsentimento
{
    Aceite = 0,
    Revogacao = 1
}

/// <summary>
/// Histórico de um campo Consentimento: cada aceite e cada revogação, com o texto e a versão do termo vigentes
/// naquele momento, a origem (Tela, Importação, Formulário externo...) e quem marcou. Nunca é apagado nem alterado
/// (a anonimização só troca o nome de quem consentiu quando o dado é pessoal).
/// O estado atual fica em <c>ValorCampo</c> (booleano + data do último aceite).
/// </summary>
public class ConsentimentoCampo : EntidadeBase
{
    public long CampoId { get; set; }
    public Campo Campo { get; set; } = null!;
    public EntidadeAlvo EntidadeAlvo { get; set; }
    public long RegistroId { get; set; }
    public EventoConsentimento Evento { get; set; }
    public DateTime DataHora { get; set; } = DateTime.UtcNow;
    public int VersaoTermo { get; set; }
    public string? TextoTermo { get; set; }
    public string Origem { get; set; } = "Tela";
    public long? UsuarioId { get; set; }
    public string? UsuarioNome { get; set; }
    /// <summary>Revogação: motivo informado (opcional).</summary>
    public string? Motivo { get; set; }
}
