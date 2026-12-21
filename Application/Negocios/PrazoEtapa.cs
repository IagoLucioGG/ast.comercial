namespace AST.Comercial.Application.Negocios;

/// <summary>
/// Prazo da etapa (DiasParaExpirar) contado desde a entrada do negócio nela (Negocio.EtapaDesde).
/// Função pura (sem banco). Prazo vazio ou zero = etapa sem prazo.
/// </summary>
public static class PrazoEtapa
{
    public static bool TemPrazo(int? diasParaExpirar) => diasParaExpirar is > 0;

    public static int DiasNaEtapa(DateTime etapaDesde, DateTime agora)
        => Math.Max(0, (int)Math.Floor((agora - etapaDesde).TotalDays));

    /// <summary>Vencido quando passou do prazo inteiro (entrada + N dias).</summary>
    public static bool Vencido(DateTime etapaDesde, int? diasParaExpirar, DateTime agora)
        => diasParaExpirar is > 0 && etapaDesde.AddDays(diasParaExpirar.Value) < agora;
}
