using AST.Comercial.Application.Negocios;
using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Tests.Negocios;

public class ValidadorGanharNegocioTests
{
    private static Cliente ClienteCompleto() => new()
    {
        Nome = "Alfa", Documento = "11.222.333/0001-81", Endereco = "Rua A, 100", Cidade = "São Paulo", Estado = "SP", Cep = "01001-000"
    };

    [Fact]
    public void Funil_sem_exigencias_nunca_bloqueia()
    {
        var pendencias = ValidadorGanharNegocio.Pendencias(new Funil(), new Cliente { Nome = "Sem nada" }, temContatoPrincipal: false, quantidadeItens: 0);
        Assert.Empty(pendencias);
    }

    [Fact]
    public void Exige_contato_principal_quando_o_funil_pede()
    {
        var funil = new Funil { ExigirContatoAoGanhar = true };

        Assert.Single(ValidadorGanharNegocio.Pendencias(funil, ClienteCompleto(), false, 1), p => p.Contains("contato principal"));
        Assert.Empty(ValidadorGanharNegocio.Pendencias(funil, ClienteCompleto(), true, 1));
    }

    [Fact]
    public void Exige_ao_menos_um_produto_quando_o_funil_pede()
    {
        var funil = new Funil { ExigirItensAoGanhar = true };

        Assert.Single(ValidadorGanharNegocio.Pendencias(funil, ClienteCompleto(), true, 0), p => p.Contains("produto"));
        Assert.Empty(ValidadorGanharNegocio.Pendencias(funil, ClienteCompleto(), true, 2));
    }

    [Fact]
    public void Exige_documento_valido_e_endereco_completo_do_cliente()
    {
        var funil = new Funil { ExigirDadosClienteAoGanhar = true };

        Assert.Empty(ValidadorGanharNegocio.Pendencias(funil, ClienteCompleto(), true, 1));

        var semDocumento = ClienteCompleto(); semDocumento.Documento = null;
        Assert.Contains("Informe o CNPJ do cliente.", ValidadorGanharNegocio.Pendencias(funil, semDocumento, true, 1));

        var invalido = ClienteCompleto(); invalido.Documento = "11.111.111/1111-11";
        Assert.Contains(ValidadorGanharNegocio.Pendencias(funil, invalido, true, 1), p => p.Contains("inválido"));

        var semEndereco = ClienteCompleto(); semEndereco.Endereco = " "; semEndereco.Cep = null;
        var msg = Assert.Single(ValidadorGanharNegocio.Pendencias(funil, semEndereco, true, 1));
        Assert.Contains("endereço", msg);
        Assert.Contains("CEP", msg);
        Assert.DoesNotContain("cidade", msg);
    }

    [Fact]
    public void Junta_todas_as_pendencias_de_uma_vez()
    {
        var funil = new Funil { ExigirContatoAoGanhar = true, ExigirItensAoGanhar = true, ExigirDadosClienteAoGanhar = true };
        var pendencias = ValidadorGanharNegocio.Pendencias(funil, new Cliente { Nome = "Vazio" }, false, 0);

        Assert.Equal(4, pendencias.Count); // contato, produto, CNPJ e endereço
    }

    [Theory]
    [InlineData("11.222.333/0001-81", true)]
    [InlineData("11222333000181", true)]
    [InlineData("529.982.247-25", true)]
    [InlineData("11.111.111/1111-11", false)]
    [InlineData("111.111.111-11", false)]
    [InlineData("11.222.333/0001-82", false)]
    [InlineData("123", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Documento_fiscal_confere_digitos_verificadores(string? documento, bool esperado)
    {
        Assert.Equal(esperado, DocumentoFiscal.Valido(documento));
    }
}
