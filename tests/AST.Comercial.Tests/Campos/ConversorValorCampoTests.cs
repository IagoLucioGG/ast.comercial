using System.Text.Json;
using AST.Comercial.Application;
using AST.Comercial.Application.Campos;
using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Tests.Campos;

public class ConversorValorCampoTests
{
    [Theory]
    [InlineData("AAA-9999", "ABC-1234", true)]
    [InlineData("AAA-9999", "abc-1234", true)]
    [InlineData("AAA-####", "ABC-1234", true)]
    [InlineData("AAA-9999", "AB1-1234", false)]
    [InlineData("AAA-9999", "ABC-123", false)]
    [InlineData("AAA-9999", "ABC 1234", false)]
    [InlineData("**-99", "1x-42", true)]
    [InlineData("**-99", "1x-4a", false)]
    public void Mascara_confere_posicao_a_posicao(string mascara, string valor, bool esperado)
        => Assert.Equal(esperado, AST.Comercial.Application.Campos.MascaraCampo.Confere(mascara, valor));

    [Fact]
    public void Texto_fora_da_mascara_e_recusado_com_mensagem_clara()
    {
        var campo = new Campo { Nome = "Placa", Tipo = TipoCampo.Texto, Mascara = "AAA-9999" };
        var erro = Assert.Throws<RegraNegocioException>(() => ConversorValorCampo.Aplicar(new ValorCampo(), campo, Json("\"ab-12\""), []));
        Assert.Contains("formato AAA-9999 (ex.: AAA-0000)", erro.Message);
        ConversorValorCampo.Aplicar(new ValorCampo(), campo, Json("\"ABC-1234\""), []);
    }

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();
    private static Campo Campo(TipoCampo tipo) => new() { Nome = "Código no ERP", Tipo = tipo };

    [Fact]
    public void Texto_vai_para_ValorTexto_e_remove_espacos()
    {
        var vc = new ValorCampo();
        ConversorValorCampo.Aplicar(vc, Campo(TipoCampo.Texto), Json("\"  ERP-123  \""), []);

        Assert.Equal("ERP-123", vc.ValorTexto);
        Assert.Equal("ERP-123", ConversorValorCampo.Ler(vc, TipoCampo.Texto));
    }

    [Fact]
    public void Texto_longo_vai_para_ValorTextoGrande()
    {
        var vc = new ValorCampo();
        ConversorValorCampo.Aplicar(vc, Campo(TipoCampo.TextoLongo), Json("\"observação longa\""), []);

        Assert.Equal("observação longa", vc.ValorTextoGrande);
        Assert.Null(vc.ValorTexto);
    }

    [Theory]
    [InlineData("12.5", 12.5)]
    [InlineData("\"12,5\"", 12.5)]
    public void Decimal_aceita_numero_e_texto_com_virgula(string json, double esperado)
    {
        var vc = new ValorCampo();
        ConversorValorCampo.Aplicar(vc, Campo(TipoCampo.Decimal), Json(json), []);

        Assert.Equal((decimal)esperado, vc.ValorDecimal);
    }

    [Fact]
    public void Numero_inteiro_rejeita_fracao()
    {
        var ex = Assert.Throws<RegraNegocioException>(() =>
            ConversorValorCampo.Aplicar(new ValorCampo(), Campo(TipoCampo.Numero), Json("3.5"), []));
        Assert.Contains("inteiros", ex.Message);
    }

    [Fact]
    public void Numero_respeita_minimo_e_maximo()
    {
        var campo = Campo(TipoCampo.Numero);
        campo.ValorMinimo = 1;
        campo.ValorMaximo = 10;

        Assert.Throws<RegraNegocioException>(() => ConversorValorCampo.Aplicar(new ValorCampo(), campo, Json("0"), []));
        Assert.Throws<RegraNegocioException>(() => ConversorValorCampo.Aplicar(new ValorCampo(), campo, Json("11"), []));
        var vc = new ValorCampo();
        ConversorValorCampo.Aplicar(vc, campo, Json("5"), []);
        Assert.Equal(5, vc.ValorInteiro);
    }

    [Fact]
    public void Texto_respeita_tamanho_maximo()
    {
        var campo = Campo(TipoCampo.Texto);
        campo.TamanhoMaximo = 3;

        var ex = Assert.Throws<RegraNegocioException>(() => ConversorValorCampo.Aplicar(new ValorCampo(), campo, Json("\"abcd\""), []));
        Assert.Contains("no máximo 3", ex.Message);
    }

    [Fact]
    public void Data_vira_meia_noite_UTC_e_volta_como_yyyy_MM_dd()
    {
        var vc = new ValorCampo();
        ConversorValorCampo.Aplicar(vc, Campo(TipoCampo.Data), Json("\"2026-11-29\""), []);

        Assert.Equal(DateTimeKind.Utc, vc.ValorDataHora!.Value.Kind);
        Assert.Equal("2026-11-29", ConversorValorCampo.Ler(vc, TipoCampo.Data));
    }

    [Fact]
    public void Data_invalida_gera_erro_de_regra()
    {
        Assert.Throws<RegraNegocioException>(() =>
            ConversorValorCampo.Aplicar(new ValorCampo(), Campo(TipoCampo.Data), Json("\"ontem\""), []));
    }

    [Fact]
    public void Booleano_aceita_true_e_texto()
    {
        var vc = new ValorCampo();
        ConversorValorCampo.Aplicar(vc, Campo(TipoCampo.Booleano), Json("true"), []);
        Assert.True(vc.ValorBooleano);

        ConversorValorCampo.Aplicar(vc, Campo(TipoCampo.Booleano), Json("\"false\""), []);
        Assert.False(vc.ValorBooleano);
    }

    [Fact]
    public void Lista_exige_opcao_existente_do_proprio_campo()
    {
        var opcoes = new[] { new OpcaoCampo { Id = 7, Rotulo = "Gold" }, new OpcaoCampo { Id = 8, Rotulo = "Silver", Ativo = false } };
        var campo = Campo(TipoCampo.Lista);

        var vc = new ValorCampo();
        ConversorValorCampo.Aplicar(vc, campo, Json("7"), opcoes);
        Assert.Equal(7, vc.OpcaoValorId);
        Assert.Equal("Gold", vc.OpcaoValorNome);
        Assert.Equal(7L, ConversorValorCampo.Ler(vc, TipoCampo.Lista));

        Assert.Throws<RegraNegocioException>(() => ConversorValorCampo.Aplicar(new ValorCampo(), campo, Json("99"), opcoes));
        Assert.Throws<RegraNegocioException>(() => ConversorValorCampo.Aplicar(new ValorCampo(), campo, Json("8"), opcoes));
    }

    [Fact]
    public void Aplicar_substitui_o_valor_anterior_sem_deixar_resto_em_outra_coluna()
    {
        var vc = new ValorCampo { ValorTextoGrande = "antigo", ValorInteiro = 9 };
        ConversorValorCampo.Aplicar(vc, Campo(TipoCampo.Texto), Json("\"novo\""), []);

        Assert.Equal("novo", vc.ValorTexto);
        Assert.Null(vc.ValorTextoGrande);
        Assert.Null(vc.ValorInteiro);
    }

    [Theory]
    [InlineData("null", true)]
    [InlineData("\"\"", true)]
    [InlineData("\"   \"", true)]
    [InlineData("\"x\"", false)]
    [InlineData("0", false)]
    [InlineData("false", false)]
    public void EhVazio_considera_nulo_e_texto_em_branco(string json, bool esperado)
    {
        Assert.Equal(esperado, ConversorValorCampo.EhVazio(Json(json)));
    }
}
