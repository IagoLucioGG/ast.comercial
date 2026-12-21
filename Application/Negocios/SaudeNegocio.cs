namespace AST.Comercial.Application.Negocios;

public enum NivelSaude { Bom, Atencao, Risco }

/// <summary>Dados que entram no cálculo da saúde de um negócio aberto.</summary>
/// <param name="UltimaMovimentacao">Última vez que algo aconteceu no negócio (edição, atividade criada ou concluída).</param>
/// <param name="PrazoEtapaDias">Prazo configurado na etapa (DiasParaExpirar); null usa o padrão.</param>
public record EntradaSaude(
    DateTime Agora,
    DateTime UltimaMovimentacao,
    int? PrazoEtapaDias,
    int AtividadesAtrasadas,
    bool TemProximaAtividade,
    DateTime? PrevisaoFechamento,
    bool PropostaRecusada,
    bool PropostaVencida);

public record ResultadoSaude(int Percentual, NivelSaude Nivel, IReadOnlyList<string> Motivos, int DiasParado);

/// <summary>
/// Saúde de um negócio aberto, de 0 a 100. Regra simples e explicável: começa em 100 e cada sinal de
/// risco desconta pontos. Os motivos voltam em texto para o card, o detalhe e o Ast.
/// Função pura (sem banco): o serviço carrega os dados e chama aqui.
/// </summary>
public static class SaudeNegocio
{
    /// <summary>Prazo usado quando a etapa não tem "dias para expirar".</summary>
    public const int PrazoPadraoDias = 15;

    public const int LimiteBom = 70;
    public const int LimiteAtencao = 45;

    public static ResultadoSaude Calcular(EntradaSaude e)
    {
        var motivos = new List<string>();
        var pontos = 100;

        var diasParado = Math.Max(0, (int)Math.Floor((e.Agora - e.UltimaMovimentacao).TotalDays));
        var prazo = e.PrazoEtapaDias is > 0 ? e.PrazoEtapaDias.Value : PrazoPadraoDias;

        if (diasParado > prazo * 2)
        {
            pontos -= 40;
            motivos.Add($"Parado há {diasParado} dias (o prazo da etapa é {prazo}).");
        }
        else if (diasParado > prazo)
        {
            pontos -= 25;
            motivos.Add($"Parado há {diasParado} dias (o prazo da etapa é {prazo}).");
        }

        if (e.AtividadesAtrasadas > 0)
        {
            pontos -= Math.Min(30, 15 * e.AtividadesAtrasadas);
            motivos.Add(e.AtividadesAtrasadas == 1 ? "1 atividade atrasada." : $"{e.AtividadesAtrasadas} atividades atrasadas.");
        }

        if (!e.TemProximaAtividade)
        {
            pontos -= 10;
            motivos.Add("Sem próxima atividade agendada.");
        }

        if (e.PrevisaoFechamento is { } previsao && previsao.Date < e.Agora.Date)
        {
            pontos -= 15;
            motivos.Add($"Previsão de fechamento vencida em {previsao:dd/MM/yyyy}.");
        }

        if (e.PropostaRecusada)
        {
            pontos -= 20;
            motivos.Add("O cliente recusou uma proposta.");
        }
        else if (e.PropostaVencida)
        {
            pontos -= 10;
            motivos.Add("Proposta vencida sem resposta do cliente.");
        }

        pontos = Math.Clamp(pontos, 5, 100);
        return new ResultadoSaude(pontos, Nivel(pontos), motivos, diasParado);
    }

    public static NivelSaude Nivel(int percentual)
        => percentual >= LimiteBom ? NivelSaude.Bom : percentual >= LimiteAtencao ? NivelSaude.Atencao : NivelSaude.Risco;
}
