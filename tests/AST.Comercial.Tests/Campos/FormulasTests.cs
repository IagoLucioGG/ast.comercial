using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Formulas;

namespace AST.Comercial.Tests.Campos;

/// <summary>Motor de fórmulas (Jint isolado), conversão do resultado e chave legível dos campos. Sem banco.</summary>
public class FormulasTests
{
    private static Dictionary<string, object?> Contexto(decimal valor = 20000m, DateTime? previsao = null, object? desconto = null) => new()
    {
        ["$registro"] = new Dictionary<string, object?>
        {
            ["Titulo"] = "Pacote corporativo",
            ["Valor"] = valor,
            ["PrevisaoFechamento"] = previsao,
            ["Cliente"] = new Dictionary<string, object?> { ["Nome"] = "Rede Bom Preço" },
        },
        ["$cliente"] = new Dictionary<string, object?> { ["Nome"] = "Rede Bom Preço" },
        ["$campos"] = new Dictionary<string, object?> { ["Desconto"] = desconto },
    };

    [Theory]
    [InlineData("$registro.Valor * 0.05", 1000)]
    [InlineData("$registro.Valor > 10000 ? $registro.Valor * 0.05 : $registro.Valor * 0.03", 1000)]
    [InlineData("arredondar($registro.Valor / 3, 2)", 6666.67)]
    [InlineData("$registro.Valor * (1 - ($campos.Desconto || 0) / 100)", 20000)]
    public void Calcula_expressoes_numericas(string formula, double esperado)
    {
        var r = AvaliadorFormula.Avaliar(formula, Contexto());

        Assert.True(r.Sucesso, r.Erro);
        Assert.Equal((decimal)esperado, Assert.IsType<decimal>(r.Valor));
    }

    [Fact]
    public void Aceita_corpo_com_return()
    {
        var r = AvaliadorFormula.Avaliar("const taxa = $registro.Valor > 10000 ? 0.05 : 0.03;\nreturn $registro.Valor * taxa;", Contexto());

        Assert.True(r.Sucesso, r.Erro);
        Assert.Equal(1000m, r.Valor);
    }

    [Fact]
    public void Textos_e_navegacoes()
    {
        var r = AvaliadorFormula.Avaliar("$registro.Titulo + ' - ' + $cliente.Nome", Contexto());

        Assert.Equal("Pacote corporativo - Rede Bom Preço", r.Valor);
    }

    [Fact]
    public void Datas_com_auxiliares()
    {
        var previsao = DateTime.UtcNow.Date.AddDays(10).AddHours(15);
        var r = AvaliadorFormula.Avaliar("diasEntre(hoje(), $registro.PrevisaoFechamento)", Contexto(previsao: previsao));

        Assert.True(r.Sucesso, r.Erro);
        Assert.InRange(Assert.IsType<decimal>(r.Valor), 9m, 11m); // depende do fuso do Brasil
    }

    [Fact]
    public void Campo_vazio_nao_quebra()
    {
        Assert.Null(AvaliadorFormula.Avaliar("diasEntre(hoje(), $registro.PrevisaoFechamento)", Contexto()).Valor);
        Assert.Equal(true, AvaliadorFormula.Avaliar("vazio($campos.Desconto)", Contexto()).Valor);
        Assert.Equal("x", AvaliadorFormula.Avaliar("primeiroPreenchido($campos.Desconto, 'x')", Contexto()).Valor);
    }

    [Fact]
    public void Erro_de_variavel_inexistente_vem_em_portugues()
    {
        var r = AvaliadorFormula.Avaliar("$registro.Valor * taxa", Contexto());

        Assert.False(r.Sucesso);
        Assert.Contains("\"taxa\" não existe", r.Erro);
    }

    [Theory]
    [InlineData("$registro.Valor * ")]
    [InlineData("($registro.Valor")]
    public void Sintaxe_invalida_e_detectada(string formula)
    {
        var erro = AvaliadorFormula.ValidarSintaxe(formula);
        Assert.StartsWith("Erro de sintaxe", erro);
        Assert.Contains("incompleta", erro);
        Assert.DoesNotContain("anonymous", erro);
        Assert.Null(AvaliadorFormula.ValidarSintaxe("$registro.Valor * 2"));
        Assert.Null(AvaliadorFormula.ValidarSintaxe("  "));
    }

    [Fact]
    public void Repeticao_sem_fim_e_interrompida()
    {
        var r = AvaliadorFormula.Avaliar("(() => { while (true) {} })()", Contexto());

        Assert.False(r.Sucesso);
    }

    [Theory]
    [InlineData("System")]
    [InlineData("importNamespace('System.IO')")]
    [InlineData("require('fs')")]
    public void Nao_acessa_o_dotnet_nem_o_sistema(string formula)
    {
        var r = AvaliadorFormula.Avaliar(formula, Contexto());

        Assert.False(r.Sucesso);
    }

    [Fact]
    public void Resultado_e_convertido_para_o_tipo_do_campo()
    {
        Assert.Equal(1235, RecalculadorFormulas.Converter(new Campo { Tipo = TipoCampo.Numero }, 1234.5m));
        Assert.Equal(10.13m, RecalculadorFormulas.Converter(new Campo { Tipo = TipoCampo.Moeda }, 10.125m));
        Assert.Equal("1234,5", RecalculadorFormulas.Converter(new Campo { Tipo = TipoCampo.Texto }, 1234.5m));
        Assert.Equal("Sim", RecalculadorFormulas.Converter(new Campo { Tipo = TipoCampo.Texto }, true));
        Assert.Equal(true, RecalculadorFormulas.Converter(new Campo { Tipo = TipoCampo.Booleano }, 1m));
        Assert.Null(RecalculadorFormulas.Converter(new Campo { Tipo = TipoCampo.Moeda }, "abc"));
        Assert.Null(RecalculadorFormulas.Converter(new Campo { Tipo = TipoCampo.Texto }, ""));
    }

    [Fact]
    public void Chave_legivel_sem_acento_e_unica()
    {
        var campo = new Campo { Nome = "Comissão de venda", EntidadeAlvo = EntidadeAlvo.Negocio };
        campo.GerarChaveLegivel(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "Negocio_ComissaoDeVenda" });

        Assert.Equal("Negocio_ComissaoDeVenda2", campo.Chave);
        Assert.Equal("ComissaoDeVenda2", campo.ObterApelido());
    }
}
