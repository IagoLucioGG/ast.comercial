using System.Text.Json;
using AST.Comercial.Application;
using AST.Comercial.Application.Campos;
using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Tests.Campos;

/// <summary>Conversão dos tipos MultiLista e Referencia (sem banco).</summary>
public class ConversorMultiListaReferenciaTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();
    private static Campo Campo(TipoCampo tipo) => new() { Nome = "Segmentos", Tipo = tipo };

    private static readonly OpcaoCampo[] Opcoes =
    [
        new() { Id = 10, Rotulo = "Indústria", Ordem = 2 },
        new() { Id = 11, Rotulo = "Varejo", Ordem = 1 },
        new() { Id = 12, Rotulo = "Serviços", Ordem = 3 },
        new() { Id = 13, Rotulo = "Antiga", Ordem = 4, Ativo = false },
    ];

    [Fact]
    public void MultiLista_grava_ids_sem_repetir_na_ordem_das_opcoes_e_os_rotulos()
    {
        var vc = new ValorCampo();
        ConversorValorCampo.Aplicar(vc, Campo(TipoCampo.MultiLista), Json("[10, \"11\", 10]"), Opcoes);

        Assert.Equal([11L, 10L], vc.OpcoesValorIds);
        Assert.Equal(["Varejo", "Indústria"], ConversorValorCampo.LerRotulos(vc));
        Assert.Equal(new long[] { 11, 10 }, ConversorValorCampo.Ler(vc, TipoCampo.MultiLista));
    }

    [Theory]
    [InlineData("[10, 99]")]      // opção de outro campo
    [InlineData("[13]")]          // opção removida
    [InlineData("10")]            // não é lista
    [InlineData("[\"abc\"]")]
    public void MultiLista_recusa_opcao_invalida(string json)
    {
        var erro = Assert.Throws<RegraNegocioException>(() =>
            ConversorValorCampo.Aplicar(new ValorCampo(), Campo(TipoCampo.MultiLista), Json(json), Opcoes));
        Assert.Contains("Segmentos", erro.Message);
    }

    [Fact]
    public void Lista_vazia_conta_como_vazio()
    {
        Assert.True(ConversorValorCampo.EhVazio(Json("[]")));
        Assert.False(ConversorValorCampo.EhVazio(Json("[1]")));
    }

    [Fact]
    public void Referencia_guarda_o_id_e_limpar_zera_as_colunas_novas()
    {
        var vc = new ValorCampo();
        ConversorValorCampo.Aplicar(vc, Campo(TipoCampo.Referencia), Json("\"42\""), []);
        Assert.Equal(42L, vc.ReferenciaValorId);
        Assert.Equal(42L, ConversorValorCampo.Ler(vc, TipoCampo.Referencia));

        ConversorValorCampo.Aplicar(vc, Campo(TipoCampo.MultiLista), Json("[12]"), Opcoes);
        Assert.Null(vc.ReferenciaValorId);
        Assert.Equal([12L], vc.OpcoesValorIds);

        ConversorValorCampo.Limpar(vc);
        Assert.Empty(vc.OpcoesValorIds);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("\"cliente\"")]
    public void Referencia_recusa_id_invalido(string json)
        => Assert.Throws<RegraNegocioException>(() =>
            ConversorValorCampo.Aplicar(new ValorCampo(), Campo(TipoCampo.Referencia), Json(json), []));
}
