using AST.Comercial.Domain.Autorizacao;
using AST.Comercial.Infrastructure.Autorizacao;
using Microsoft.AspNetCore.Http;

namespace AST.Comercial.Tests.Autorizacao;

/// <summary>Rotas de api/mesclagem: sempre a ação "Mesclar" da entidade; recurso desconhecido não é mapeado.</summary>
public class MapaMesclagemTests
{
    private static RegraRota Resolver(string metodo, string caminho)
        => MapaPermissaoRotas.Resolver(metodo, new PathString(caminho), new QueryCollection(), null);

    [Theory]
    [InlineData("POST", "/api/mesclagem/clientes", CatalogoEntidades.Cliente)]
    [InlineData("GET", "/api/mesclagem/clientes/comparar", CatalogoEntidades.Cliente)]
    [InlineData("GET", "/api/mesclagem/clientes/duplicados", CatalogoEntidades.Cliente)]
    [InlineData("POST", "/api/mesclagem/contatos", CatalogoEntidades.PessoaContato)]
    [InlineData("GET", "/api/mesclagem/contatos/duplicados", CatalogoEntidades.PessoaContato)]
    [InlineData("POST", "/api/mesclagem/negocios", CatalogoEntidades.Negocio)]
    public void Rotas_de_mesclagem_exigem_mesclar_na_entidade(string metodo, string caminho, string entidade)
    {
        var regra = Resolver(metodo, caminho);

        Assert.Equal(TipoRegra.Entidade, regra.Tipo);
        Assert.Equal(AcaoPermissao.Mesclar, regra.Acao);
        Assert.Equal(entidade, regra.Entidade);
    }

    [Theory]
    [InlineData("/api/mesclagem")]
    [InlineData("/api/mesclagem/produtos")]
    public void Recurso_de_mesclagem_desconhecido_nao_e_mapeado(string caminho)
        => Assert.Equal(TipoRegra.NaoMapeada, Resolver("POST", caminho).Tipo);

    [Fact]
    public void So_cliente_contato_e_negocio_tem_a_permissao_mesclar()
    {
        Assert.True(CatalogoEntidades.PodeMesclar(CatalogoEntidades.Cliente));
        Assert.True(CatalogoEntidades.PodeMesclar(CatalogoEntidades.PessoaContato));
        Assert.True(CatalogoEntidades.PodeMesclar(CatalogoEntidades.Negocio));
        Assert.False(CatalogoEntidades.PodeMesclar(CatalogoEntidades.Produto));
    }
}
