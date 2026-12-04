using AST.Comercial.Application.Negocios;
using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Tests.Negocios;

public class RegrasFechamentoNegocioTests
{
    private static readonly DateTime Ontem = DateTime.UtcNow.AddDays(-1);

    [Fact]
    public void Situacao_usa_o_tipo_do_status_e_sem_status_olha_a_data_de_fechamento()
    {
        Assert.Equal(TipoStatusNegocio.Perdido, RegrasFechamentoNegocio.Situacao(TipoStatusNegocio.Perdido, Ontem));
        Assert.Equal(TipoStatusNegocio.Aberto, RegrasFechamentoNegocio.Situacao(TipoStatusNegocio.Aberto, null));
        Assert.Equal(TipoStatusNegocio.Aberto, RegrasFechamentoNegocio.Situacao(null, null));
        Assert.NotEqual(TipoStatusNegocio.Aberto, RegrasFechamentoNegocio.Situacao(null, Ontem));
    }

    [Fact]
    public void So_ganha_negocio_aberto()
    {
        Assert.Null(RegrasFechamentoNegocio.ValidarGanhar(TipoStatusNegocio.Aberto));
        Assert.Contains("já está ganho", RegrasFechamentoNegocio.ValidarGanhar(TipoStatusNegocio.Ganho));
        Assert.Contains("Reabra", RegrasFechamentoNegocio.ValidarGanhar(TipoStatusNegocio.Perdido));
    }

    [Fact]
    public void So_perde_negocio_aberto()
    {
        Assert.Null(RegrasFechamentoNegocio.ValidarPerder(TipoStatusNegocio.Aberto, null, funilExigeMotivo: false));
        Assert.Contains("já está perdido", RegrasFechamentoNegocio.ValidarPerder(TipoStatusNegocio.Perdido, 1, false));
        Assert.Contains("Reabra", RegrasFechamentoNegocio.ValidarPerder(TipoStatusNegocio.Ganho, 1, false));
    }

    [Fact]
    public void Exige_motivo_da_perda_quando_o_funil_pede()
    {
        Assert.Contains("motivo", RegrasFechamentoNegocio.ValidarPerder(TipoStatusNegocio.Aberto, null, funilExigeMotivo: true));
        Assert.Null(RegrasFechamentoNegocio.ValidarPerder(TipoStatusNegocio.Aberto, 7, funilExigeMotivo: true));
    }

    [Fact]
    public void So_reabre_negocio_fechado()
    {
        Assert.NotNull(RegrasFechamentoNegocio.ValidarReabrir(TipoStatusNegocio.Aberto));
        Assert.Null(RegrasFechamentoNegocio.ValidarReabrir(TipoStatusNegocio.Ganho));
        Assert.Null(RegrasFechamentoNegocio.ValidarReabrir(TipoStatusNegocio.Perdido));
    }

    [Fact]
    public void Edicao_comum_de_negocio_aberto_passa()
    {
        Assert.Null(RegrasFechamentoNegocio.ValidarEdicao(
            TipoStatusNegocio.Aberto, TipoStatusNegocio.Aberto, null, null, null, null, etapaOuFunilMudou: true));
    }

    [Theory]
    [InlineData(TipoStatusNegocio.Ganho)]
    [InlineData(TipoStatusNegocio.Perdido)]
    public void Edicao_nao_fecha_negocio_trocando_o_status(TipoStatusNegocio novo)
    {
        var msg = RegrasFechamentoNegocio.ValidarEdicao(TipoStatusNegocio.Aberto, novo, null, null, null, null, false);
        Assert.Equal(RegrasFechamentoNegocio.UseAsAcoes, msg);
    }

    [Fact]
    public void Edicao_nao_reabre_negocio_trocando_o_status()
    {
        var msg = RegrasFechamentoNegocio.ValidarEdicao(TipoStatusNegocio.Ganho, TipoStatusNegocio.Aberto, Ontem, Ontem, null, null, false);
        Assert.Equal(RegrasFechamentoNegocio.UseAsAcoes, msg);
    }

    [Fact]
    public void Edicao_nao_mexe_na_data_de_fechamento()
    {
        Assert.Equal(RegrasFechamentoNegocio.UseAsAcoes, RegrasFechamentoNegocio.ValidarEdicao(
            TipoStatusNegocio.Aberto, TipoStatusNegocio.Aberto, null, Ontem, null, null, false));
        Assert.Equal(RegrasFechamentoNegocio.UseAsAcoes, RegrasFechamentoNegocio.ValidarEdicao(
            TipoStatusNegocio.Ganho, TipoStatusNegocio.Ganho, Ontem, null, null, null, false));
    }

    [Fact]
    public void Motivo_da_perda_so_muda_em_negocio_perdido()
    {
        Assert.NotNull(RegrasFechamentoNegocio.ValidarEdicao(
            TipoStatusNegocio.Aberto, TipoStatusNegocio.Aberto, null, null, null, 3, false));
        Assert.Null(RegrasFechamentoNegocio.ValidarEdicao(
            TipoStatusNegocio.Perdido, TipoStatusNegocio.Perdido, Ontem, Ontem, 2, 3, false));
    }

    [Theory]
    [InlineData(TipoStatusNegocio.Ganho)]
    [InlineData(TipoStatusNegocio.Perdido)]
    public void Negocio_fechado_nao_muda_de_etapa(TipoStatusNegocio situacao)
    {
        var msg = RegrasFechamentoNegocio.ValidarEdicao(situacao, situacao, Ontem, Ontem, null, null, etapaOuFunilMudou: true);
        Assert.Contains("Reabra", msg);
    }

    [Fact]
    public void Troca_entre_status_do_mesmo_tipo_e_edicao_comum()
    {
        // Ex.: dois status do tipo Aberto ("Em andamento" e "Aguardando cliente").
        Assert.Null(RegrasFechamentoNegocio.ValidarEdicao(
            TipoStatusNegocio.Aberto, TipoStatusNegocio.Aberto, null, null, null, null, false));
    }
}
