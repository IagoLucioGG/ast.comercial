using AST.Comercial.Application.Negocios;

namespace AST.Comercial.Tests.Negocios;

/// <summary>Formas em que o mesmo CNPJ/CPF pode estar gravado: base da detecção de cliente duplicado.</summary>
public class DocumentoFiscalVariantesTests
{
    [Fact]
    public void Cnpj_digitado_com_mascara_tambem_acha_o_gravado_so_com_digitos()
    {
        var variantes = DocumentoFiscal.Variantes("11.222.333/0001-81");

        Assert.Contains("11.222.333/0001-81", variantes);
        Assert.Contains("11222333000181", variantes);
    }

    [Fact]
    public void Cnpj_so_com_digitos_gera_a_forma_com_mascara()
    {
        Assert.Contains("11.222.333/0001-81", DocumentoFiscal.Variantes("11222333000181"));
    }

    [Fact]
    public void Cpf_gera_mascara_de_cpf()
    {
        var variantes = DocumentoFiscal.Variantes("52998224725");
        Assert.Contains("529.982.247-25", variantes);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("123")]
    [InlineData("abc")]
    public void Documento_que_nao_parece_cpf_ou_cnpj_nao_gera_variantes(string? documento)
    {
        Assert.Empty(DocumentoFiscal.Variantes(documento));
    }

    [Fact]
    public void Variantes_nao_repetem_valores()
    {
        var variantes = DocumentoFiscal.Variantes("11222333000181");
        Assert.Equal(variantes.Count, variantes.Distinct().Count());
    }
}
