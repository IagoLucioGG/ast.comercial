using AST.Comercial.Domain.Autorizacao;
using AST.Comercial.Infrastructure.Autorizacao;
using Microsoft.AspNetCore.Http;

namespace AST.Comercial.Tests.Autorizacao;

/// <summary>Rota → módulo (desligar o módulo responde 403 nestas rotas).</summary>
public class ModulosRotasTests
{
    [Theory]
    [InlineData("GET", "/odata/Atividades", ModulosSistema.Atividades)]
    [InlineData("POST", "/odata/Atividades(5)/Concluir", ModulosSistema.Atividades)]
    [InlineData("GET", "/odata/Propostas", ModulosSistema.Propostas)]
    [InlineData("POST", "/odata/Propostas(3)/EnviarEmail", ModulosSistema.Propostas)]
    [InlineData("GET", "/odata/Propostas@Produtos", ModulosSistema.Propostas)]
    [InlineData("GET", "/odata/ItensProposta", ModulosSistema.Propostas)]
    [InlineData("GET", "/api/numeracao-propostas", ModulosSistema.Propostas)]
    [InlineData("GET", "/odata/Pedidos", ModulosSistema.Pedidos)]
    [InlineData("POST", "/api/pedidos/de-proposta", ModulosSistema.Pedidos)]
    [InlineData("GET", "/odata/Produtos", ModulosSistema.Produtos)]
    [InlineData("GET", "/odata/Produtos@Familias", ModulosSistema.Produtos)]
    [InlineData("GET", "/api/produtos/4/precos", ModulosSistema.Produtos)]
    [InlineData("GET", "/odata/ListasPreco", ModulosSistema.Produtos)]
    [InlineData("GET", "/odata/Metas", ModulosSistema.Metas)]
    [InlineData("GET", "/api/metas/progresso", ModulosSistema.Metas)]
    [InlineData("GET", "/odata/PaineisRelatorio", ModulosSistema.Relatorios)]
    [InlineData("POST", "/api/relatorios/dados", ModulosSistema.Relatorios)]
    [InlineData("GET", "/api/aprovacoes/pendentes", ModulosSistema.Aprovacoes)]
    [InlineData("GET", "/odata/FluxosAprovacao@Solicitacoes", ModulosSistema.Aprovacoes)]
    [InlineData("GET", "/api/fluxos-aprovacao", ModulosSistema.Aprovacoes)]
    [InlineData("POST", "/odata/Negocios(1)/SolicitarAprovacao", ModulosSistema.Aprovacoes)]
    [InlineData("POST", "/odata/Propostas(1)/SolicitarAprovacao", ModulosSistema.Aprovacoes)]
    [InlineData("POST", "/odata/Propostas(1)/Aprovar", ModulosSistema.Aprovacoes)]
    [InlineData("GET", "/api/ast/status", ModulosSistema.Ast)]
    [InlineData("POST", "/api/ast/perguntar", ModulosSistema.Ast)]
    public void Rota_pertence_ao_modulo(string metodo, string caminho, string esperado)
        => Assert.Equal(esperado, MapaPermissaoRotas.ModuloDaRota(metodo, new PathString(caminho)));

    [Theory]
    [InlineData("GET", "/odata/Clientes")]
    [InlineData("GET", "/odata/Negocios(1)")]
    [InlineData("POST", "/odata/Negocios(1)/Ganhar")]
    [InlineData("GET", "/odata/Atividades@Tipos")]      // cadastro auxiliar, usado fora do módulo
    [InlineData("GET", "/odata/TiposAtividade")]
    [InlineData("GET", "/api/permissoes/minhas")]
    [InlineData("GET", "/api/modelos-documento")]
    [InlineData("OPTIONS", "/odata/Atividades")]
    [InlineData("GET", "/swagger")]
    public void Rota_fora_dos_modulos(string metodo, string caminho)
        => Assert.Null(MapaPermissaoRotas.ModuloDaRota(metodo, new PathString(caminho)));

    [Fact]
    public void Modulos_ler_e_gravar_ignoram_chaves_invalidas_e_repetidas()
    {
        Assert.Equal("metas,ast", ModulosSistema.Gravar(["ast", "METAS", "inexistente", "metas"]));
        Assert.Equal(["ast", "metas"], ModulosSistema.Ler("ast, metas,,x,metas"));
        Assert.Empty(ModulosSistema.Ler(null));
        Assert.Equal("", ModulosSistema.Gravar(null));
    }
}
