namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Motivo de perda de um negócio (preço, concorrência, timing, etc.)
/// Configurável pelo admin.
/// </summary>
public class MotivoPerda : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;
    public int Ordem { get; set; }

    /// <summary>Funis em que o motivo vale. Vazio = vale para todos.</summary>
    public List<long> Funis { get; set; } = [];

    public bool ValeParaFunil(long funilId) => Funis.Count == 0 || Funis.Contains(funilId);
}
