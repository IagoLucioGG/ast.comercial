using AST.Comercial.Infrastructure.Autorizacao;
using Microsoft.AspNetCore.Http;

namespace AST.Comercial.Tests.Autorizacao;

/// <summary>Rotas dos valores de campos personalizados: ler é livre; gravar exige poder editar algum registro comercial.</summary>
public class ValoresCampoRotasTests
{
    private static RegraRota Resolver(string metodo, string caminho)
        => MapaPermissaoRotas.Resolver(metodo, new PathString(caminho), new QueryCollection(), null);

    [Fact]
    public void Ler_valores_do_registro_e_livre()
    {
        Assert.Equal(TipoRegra.Livre, Resolver("GET", "/api/valores-campo/Cliente/5").Tipo);
    }

    [Fact]
    public void Gravar_valores_exige_edicao_comercial()
    {
        var regra = Resolver("PUT", "/api/valores-campo/Cliente/5");

        Assert.Equal(TipoRegra.EdicaoComercial, regra.Tipo);
        Assert.Equal(AcaoPermissao.Editar, regra.Acao);
    }
}

/// <summary>A rota crua de ValorCampo ignora escopo e permissão por campo: só administrador.</summary>
public class ValoresCampoCruRotasTests
{
    [Theory]
    [InlineData("GET", "/odata/Campos@Valores")]
    [InlineData("POST", "/odata/Campos@Valores")]
    [InlineData("PATCH", "/odata/Campos@Valores(3)")]
    public void Rota_crua_de_valores_e_so_do_administrador(string metodo, string caminho)
        => Assert.Equal(TipoRegra.SomenteAdministrador,
            MapaPermissaoRotas.Resolver(metodo, new PathString(caminho), new QueryCollection(), null).Tipo);
}
