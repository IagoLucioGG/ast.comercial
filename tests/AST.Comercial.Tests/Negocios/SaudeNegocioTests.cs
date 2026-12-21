using AST.Comercial.Application.Negocios;

namespace AST.Comercial.Tests.Negocios;

public class SaudeNegocioTests
{
    private static readonly DateTime Agora = new(2026, 12, 4, 15, 0, 0, DateTimeKind.Utc);

    private static EntradaSaude Saudavel() => new(Agora, Agora.AddDays(-2), 15, 0, true, Agora.AddDays(10), false, false);

    [Fact]
    public void Negocio_em_dia_fica_com_100_e_sem_motivos()
    {
        var r = SaudeNegocio.Calcular(Saudavel());

        Assert.Equal(100, r.Percentual);
        Assert.Equal(NivelSaude.Bom, r.Nivel);
        Assert.Empty(r.Motivos);
        Assert.Equal(2, r.DiasParado);
    }

    [Fact]
    public void Parado_alem_do_prazo_da_etapa_perde_pontos_e_explica()
    {
        var r = SaudeNegocio.Calcular(Saudavel() with { UltimaMovimentacao = Agora.AddDays(-20) });

        Assert.Equal(75, r.Percentual);
        Assert.Contains(r.Motivos, m => m.Contains("Parado há 20 dias") && m.Contains("prazo da etapa é 15"));
    }

    [Fact]
    public void Parado_mais_do_dobro_do_prazo_perde_mais()
    {
        var r = SaudeNegocio.Calcular(Saudavel() with { UltimaMovimentacao = Agora.AddDays(-31) });
        Assert.Equal(60, r.Percentual);
        Assert.Equal(NivelSaude.Atencao, r.Nivel);
    }

    [Fact]
    public void Sem_prazo_na_etapa_usa_o_padrao()
    {
        var r = SaudeNegocio.Calcular(Saudavel() with { PrazoEtapaDias = null, UltimaMovimentacao = Agora.AddDays(-16) });
        Assert.Contains(r.Motivos, m => m.Contains($"prazo da etapa é {SaudeNegocio.PrazoPadraoDias}"));
    }

    [Fact]
    public void Atividades_atrasadas_descontam_ate_30()
    {
        Assert.Equal(85, SaudeNegocio.Calcular(Saudavel() with { AtividadesAtrasadas = 1 }).Percentual);
        Assert.Equal(70, SaudeNegocio.Calcular(Saudavel() with { AtividadesAtrasadas = 5 }).Percentual);
    }

    [Fact]
    public void Sem_proxima_atividade_e_previsao_vencida_somam()
    {
        var r = SaudeNegocio.Calcular(Saudavel() with { TemProximaAtividade = false, PrevisaoFechamento = Agora.AddDays(-1) });

        Assert.Equal(75, r.Percentual);
        Assert.Equal(2, r.Motivos.Count);
    }

    [Fact]
    public void Proposta_recusada_pesa_mais_que_vencida_e_nao_somam()
    {
        Assert.Equal(80, SaudeNegocio.Calcular(Saudavel() with { PropostaRecusada = true, PropostaVencida = true }).Percentual);
        Assert.Equal(90, SaudeNegocio.Calcular(Saudavel() with { PropostaVencida = true }).Percentual);
    }

    [Fact]
    public void Tudo_errado_fica_em_risco_e_nunca_abaixo_de_5()
    {
        var r = SaudeNegocio.Calcular(new EntradaSaude(Agora, Agora.AddDays(-90), 10, 4, false, Agora.AddDays(-30), true, true));

        Assert.Equal(5, r.Percentual);
        Assert.Equal(NivelSaude.Risco, r.Nivel);
    }

    [Theory]
    [InlineData(100, NivelSaude.Bom)]
    [InlineData(70, NivelSaude.Bom)]
    [InlineData(69, NivelSaude.Atencao)]
    [InlineData(45, NivelSaude.Atencao)]
    [InlineData(44, NivelSaude.Risco)]
    public void Faixas_de_nivel(int percentual, NivelSaude esperado) => Assert.Equal(esperado, SaudeNegocio.Nivel(percentual));
}
