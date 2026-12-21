using System.Text;
using AST.Comercial.Application;
using AST.Comercial.Application.Conta;
using AST.Comercial.Application.Documentos;
using AST.Comercial.Application.Servicos;

namespace AST.Comercial.Tests.Documentos;

/// <summary>Cores da marca, validação de imagens (SVG seguro) e formatos regionais: lógica pura, sem banco.</summary>
public class ContaRegionalMarcaTests
{
    // ---------------------------------------------------------------- cores
    [Theory]
    [InlineData("#FFF", "#ffffff")]
    [InlineData("1f4fd8", "#1f4fd8")]
    [InlineData("  #1F4FD8 ", "#1f4fd8")]
    public void Cor_valida_e_normalizada(string entrada, string esperado) => Assert.Equal(esperado, CoresMarca.Normalizar(entrada));

    [Theory]
    [InlineData("vermelho")]
    [InlineData("#12345")]
    [InlineData("#gggggg")]
    [InlineData("rgb(1,2,3)")]
    [InlineData("")]
    public void Cor_invalida_e_recusada(string entrada) => Assert.Null(CoresMarca.Normalizar(entrada));

    [Fact]
    public void Contraste_segue_a_formula_do_WCAG()
    {
        Assert.Equal(21.0, CoresMarca.Contraste("#000000", "#ffffff"), 1);
        Assert.Equal(1.0, CoresMarca.Contraste("#336699", "#336699"), 3);
        Assert.Equal("#ffffff", CoresMarca.CorTexto("#13214a"));
        Assert.Equal("#111827", CoresMarca.CorTexto("#fde68a"));
    }

    [Fact]
    public void Cor_clara_demais_gera_aviso_e_variacoes_ficam_entre_a_cor_e_o_branco()
    {
        Assert.Single(CoresMarca.Avisos("#13214a", "#ffe066"));
        Assert.Empty(CoresMarca.Avisos("#13214a", "#1f4fd8"));
        var clara = CoresMarca.Clarear("#1f4fd8", 0.9);
        Assert.True(CoresMarca.Luminancia(clara) > CoresMarca.Luminancia("#1f4fd8"));
        Assert.True(CoresMarca.Luminancia(CoresMarca.Escurecer("#1f4fd8", 0.15)) < CoresMarca.Luminancia("#1f4fd8"));
    }

    // ---------------------------------------------------------------- imagens
    private static byte[] Png() => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];
    private static byte[] Texto(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public void Png_jpg_e_svg_simples_sao_aceitos_e_o_tipo_vem_do_conteudo()
    {
        Assert.Equal("image/png", ImagemMarca.Validar(Png(), false).Tipo);
        Assert.Equal("image/jpeg", ImagemMarca.Validar([0xFF, 0xD8, 0xFF, 0xE0, 0, 0], false).Tipo);
        Assert.Equal("image/svg+xml", ImagemMarca.Validar(Texto("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><rect width=\"10\" height=\"10\" fill=\"url(#g)\"/></svg>"), false).Tipo);
        Assert.Equal("image/x-icon", ImagemMarca.Validar([0, 0, 1, 0, 1, 0], true).Tipo);
        Assert.Throws<RegraNegocioException>(() => ImagemMarca.Validar([0, 0, 1, 0, 1, 0], false)); // ICO só no favicon
    }

    [Theory]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><a href=\"javascript:alert(1)\"><rect/></a></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><image href=\"https://externo.com/x.png\"/></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><foreignObject><div/></foreignObject></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><style>@import url(https://x.com/a.css);</style></svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><rect style=\"fill:url(https://x.com/a)\"/></svg>")]
    [InlineData("<!DOCTYPE svg [<!ENTITY x SYSTEM \"file:///etc/passwd\">]><svg xmlns=\"http://www.w3.org/2000/svg\">&x;</svg>")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><rect>")]
    public void Svg_com_conteudo_executavel_ou_externo_e_recusado(string svg)
        => Assert.Throws<RegraNegocioException>(() => ImagemMarca.Validar(Texto(svg), false));

    [Fact]
    public void Arquivo_que_nao_e_imagem_ou_passa_do_limite_e_recusado()
    {
        Assert.Throws<RegraNegocioException>(() => ImagemMarca.Validar(Texto("MZ executavel"), false));
        Assert.Throws<RegraNegocioException>(() => ImagemMarca.Validar([], false));
        Assert.Throws<RegraNegocioException>(() => ImagemMarca.Validar(new byte[ImagemMarca.TamanhoMaximoFavicon + 1], true));
    }

    // ---------------------------------------------------------------- formatos regionais
    [Fact]
    public void Idiomas_e_paises_aceitos()
    {
        Assert.Equal("en-US", FormatosRegionais.NormalizarIdioma(" EN-us "));
        Assert.Null(FormatosRegionais.NormalizarIdioma("fr-FR"));
        Assert.Equal("55", FormatosRegionais.DdiDe("br"));
        Assert.Equal("351", FormatosRegionais.DdiDe("PT"));
        Assert.Equal("55", FormatosRegionais.DdiDe("XX")); // desconhecido: país padrão
        Assert.All(FormatosRegionais.Paises, p => Assert.Matches(@"^[9() \-]+$", p.Mascara));
    }

    [Fact]
    public void Documento_formata_numero_moeda_e_data_pelo_idioma_da_conta()
    {
        var valor = new ValorTipado(1234567.891m, TipoValor.Moeda);
        var data = new ValorTipado(new DateTime(2026, 1, 31, 15, 5, 0, DateTimeKind.Utc), TipoValor.DataHora);
        var fuso = TimeZoneInfo.Utc;
        Assert.Equal("R$ 1.234.567,89", FormatadorDocumento.Formatar(valor, null, "R$", fuso)); // padrão pt-BR, como antes
        Assert.Equal("R$ 1.234.567,89", FormatadorDocumento.Formatar(valor, null, "R$", fuso, FormatosRegionais.Formato("pt-BR")));
        Assert.Equal("US$ 1,234,567.89", FormatadorDocumento.Formatar(valor, null, "US$", fuso, FormatosRegionais.Formato("en-US")));
        Assert.Equal("€ 1.234.567,89", FormatadorDocumento.Formatar(valor, null, "€", fuso, FormatosRegionais.Formato("es")));
        Assert.Equal("31/01/2026 15:05", FormatadorDocumento.Formatar(data, null, "R$", fuso));
        Assert.Equal("01/31/2026 03:05 PM", FormatadorDocumento.Formatar(data, null, "R$", fuso, FormatosRegionais.Formato("en-US")));
        Assert.Equal("31/01/2026 15:05", FormatadorDocumento.Formatar(data, null, "R$", fuso, FormatosRegionais.Formato("es")));
        Assert.Equal("12.5%", FormatadorDocumento.Formatar(new ValorTipado(12.5m, TipoValor.Percentual), null, "R$", fuso, FormatosRegionais.Formato("en-US")));
    }

    [Theory]
    [InlineData("(11) 98765-4321", "55", "5511987654321")]
    [InlineData("11987654321", "55", "5511987654321")]
    [InlineData("+351 912 345 678", "55", "351912345678")] // já vem com o código do país
    [InlineData("912 345 678", "351", "351912345678")]
    [InlineData("(555) 123-4567", "1", "15551234567")]
    [InlineData("0044 7911 123456", "55", "447911123456")]
    [InlineData("123", "55", null)]
    public void Telefone_do_whatsapp_usa_o_ddi_da_conta(string entrada, string ddi, string? esperado)
        => Assert.Equal(esperado, PropostaServico.Telefone(entrada, ddi));
}
