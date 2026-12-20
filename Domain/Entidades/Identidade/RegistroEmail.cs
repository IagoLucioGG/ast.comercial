namespace AST.Comercial.Domain.Entidades;

public enum SituacaoRegistroEmail { Enviado = 0, Falhou = 1 }

/// <summary>
/// Registro de um e-mail enviado pelo sistema (para quem, assunto, quando, origem e situação).
/// Guarda só os metadados: nunca o corpo nem os anexos.
/// </summary>
public class RegistroEmail : EntidadeBase
{
    public string Para { get; set; } = string.Empty;
    public string? Copia { get; set; }
    /// <summary>Endereço que recebeu a cópia oculta, se a empresa configurou.</summary>
    public string? CopiaOculta { get; set; }
    public string Assunto { get; set; } = string.Empty;
    /// <summary>Proposta, Automacao, Aprovacao ou Outro.</summary>
    public string Origem { get; set; } = "Outro";
    public SituacaoRegistroEmail Situacao { get; set; }
    public string? Erro { get; set; }
    public int QuantidadeAnexos { get; set; }
}
