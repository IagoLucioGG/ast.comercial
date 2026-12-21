using AST.Comercial.Infrastructure.Autorizacao;
using Microsoft.AspNetCore.Http;

namespace AST.Comercial.Tests.Autorizacao;

/// <summary>Quais rotas pertencem ao módulo Pedidos (desativado quando as vendas são integradas ao ERP).</summary>
public class RotasDePedidosTests
{
    [Theory]
    [InlineData("/odata/Pedidos")]
    [InlineData("/odata/Pedidos(5)")]
    [InlineData("/odata/pedidos(5)/algo")]
    [InlineData("/odata/ItensPedido")]
    [InlineData("/odata/EtapasPedido(2)")]
    [InlineData("/api/pedidos/de-proposta")]
    public void Rotas_do_modulo_sao_reconhecidas(string caminho)
    {
        Assert.True(MapaPermissaoRotas.EhRotaDePedidos(new PathString(caminho)));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/odata")]
    [InlineData("/odata/Propostas(1)")]
    [InlineData("/odata/Negocios(1)/Ganhar")]
    [InlineData("/api/permissoes/minhas")]
    [InlineData("/odata/PedidosDeCompra")]
    [InlineData("/swagger/pedidos")]
    public void Outras_rotas_nao_sao_do_modulo(string caminho)
    {
        Assert.False(MapaPermissaoRotas.EhRotaDePedidos(new PathString(caminho)));
    }
}
