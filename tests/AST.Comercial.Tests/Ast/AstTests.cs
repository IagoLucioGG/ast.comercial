using System.Net;
using System.Text.Json.Nodes;
using AST.Comercial.Application;
using AST.Comercial.Application.Ast;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Ast;
using AST.Comercial.Infrastructure.Autorizacao;
using Microsoft.AspNetCore.Http;

namespace AST.Comercial.Tests.Ast;

public class AstTests
{
    private static readonly ConexaoLlm Conexao = new("https://api.exemplo.com/v1", "modelo-x", "chave", 500);

    [Fact]
    public void Corpo_leva_modelo_mensagens_e_ferramentas_no_formato_openai()
    {
        var mensagens = new[]
        {
            MensagemLlm.Sistema("sys"),
            MensagemLlm.Usuario("oi"),
            MensagemLlm.Assistente(null, [new ChamadaFerramenta("c1", "listar_negocios", "{\"limite\":3}")]),
            MensagemLlm.Ferramenta("c1", "{\"total\":0}"),
        };
        var corpo = ClienteLlmOpenAiCompativel.MontarCorpo(Conexao, mensagens, FerramentasAst.Definicoes);

        Assert.Equal("modelo-x", corpo["model"]!.GetValue<string>());
        Assert.Equal(500, corpo["max_tokens"]!.GetValue<int>());
        var msgs = corpo["messages"]!.AsArray();
        Assert.Equal(4, msgs.Count);
        Assert.Equal("listar_negocios", msgs[2]!["tool_calls"]![0]!["function"]!["name"]!.GetValue<string>());
        Assert.Equal("c1", msgs[3]!["tool_call_id"]!.GetValue<string>());
        Assert.Equal(FerramentasAst.Definicoes.Count, corpo["tools"]!.AsArray().Count);
        Assert.Equal("object", corpo["tools"]![0]!["function"]!["parameters"]!["type"]!.GetValue<string>());
    }

    [Fact]
    public void Sem_ferramentas_nao_envia_tools()
    {
        var corpo = ClienteLlmOpenAiCompativel.MontarCorpo(Conexao, [MensagemLlm.Usuario("oi")], []);
        Assert.Null(corpo["tools"]);
    }

    [Fact]
    public void Le_texto_final()
    {
        var r = ClienteLlmOpenAiCompativel.LerResposta("""
            {"choices":[{"message":{"role":"assistant","content":"Você tem 3 negócios."}}],"usage":{"total_tokens":42}}
            """);
        Assert.Equal("Você tem 3 negócios.", r.Texto);
        Assert.Empty(r.Chamadas);
        Assert.Equal(42, r.TokensUsados);
    }

    [Fact]
    public void Le_chamadas_de_ferramenta()
    {
        var r = ClienteLlmOpenAiCompativel.LerResposta("""
            {"choices":[{"message":{"role":"assistant","content":null,"tool_calls":[
              {"id":"call_1","type":"function","function":{"name":"negocios_em_risco","arguments":"{\"limite\":5}"}},
              {"id":"call_2","type":"function","function":{"name":"propostas_vencendo","arguments":""}}
            ]}}]}
            """);
        Assert.Null(r.Texto);
        Assert.Equal(2, r.Chamadas.Count);
        Assert.Equal(new ChamadaFerramenta("call_1", "negocios_em_risco", "{\"limite\":5}"), r.Chamadas[0]);
        Assert.Equal("{}", r.Chamadas[1].ArgumentosJson);
    }

    [Fact]
    public void Resposta_invalida_vira_falha_legivel()
    {
        Assert.Throws<FalhaLlmException>(() => ClienteLlmOpenAiCompativel.LerResposta("<html>erro</html>"));
        Assert.Throws<FalhaLlmException>(() => ClienteLlmOpenAiCompativel.LerResposta("{\"choices\":[]}"));
    }

    [Fact]
    public void Erro_do_provedor_explica_sem_expor_o_corpo_inteiro()
    {
        var msg = ClienteLlmOpenAiCompativel.MensagemDeErro(HttpStatusCode.Unauthorized, """{"error":{"message":"Invalid API key"}}""");
        Assert.Contains("chave da API foi recusada", msg);
        Assert.Contains("Invalid API key", msg);
        Assert.Contains("limite de uso", ClienteLlmOpenAiCompativel.MensagemDeErro(HttpStatusCode.TooManyRequests, "x"));
    }

    [Theory]
    [InlineData("https://api.openai.com/v1", true)]
    [InlineData("http://localhost:11434/v1", true)]
    [InlineData("http://127.0.0.1:11434/v1", true)]
    [InlineData("http://api.openai.com/v1", false)]
    [InlineData("ftp://x/v1", false)]
    [InlineData("https://usuario:senha@api.x.com/v1", false)]
    [InlineData("nao-e-url", false)]
    public void Url_da_api_precisa_ser_https_ou_local(string url, bool valida)
    {
        if (valida) AssistenteAst.ValidarUrl(url);
        else Assert.Throws<RegraNegocioException>(() => AssistenteAst.ValidarUrl(url));
    }

    [Fact]
    public void Sem_chave_so_conta_como_configurado_em_servidor_local()
    {
        Assert.False(AssistenteAst.Configurada(new ConfiguracaoIa { UrlBase = "https://api.openai.com/v1" }));
        Assert.True(AssistenteAst.Configurada(new ConfiguracaoIa { UrlBase = "https://api.openai.com/v1", ChaveApi = "sk-1" }));
        Assert.True(AssistenteAst.Configurada(new ConfiguracaoIa { UrlBase = "http://localhost:11434/v1" }));
    }

    [Fact]
    public void Definicoes_das_ferramentas_sao_schemas_validos_e_nomes_unicos()
    {
        Assert.Equal(FerramentasAst.Definicoes.Count, FerramentasAst.Definicoes.Select(f => f.Nome).Distinct().Count());
        foreach (var f in FerramentasAst.Definicoes)
        {
            Assert.Equal("object", f.Parametros["type"]!.GetValue<string>());
            Assert.IsType<JsonObject>(f.Parametros["properties"]);
            Assert.False(string.IsNullOrWhiteSpace(f.Descricao));
        }
    }

    // ---- rotas ----

    private static RegraRota Resolver(string metodo, string caminho)
        => MapaPermissaoRotas.Resolver(metodo, new PathString(caminho), new QueryCollection(), null);

    [Theory]
    [InlineData("GET", "/api/ast/status")]
    [InlineData("GET", "/api/ast/briefing")]
    [InlineData("POST", "/api/ast/perguntar")]
    [InlineData("PUT", "/api/ast/configuracao")]
    public void Rotas_do_ast_sao_livres_e_o_controller_decide(string metodo, string caminho)
        => Assert.Equal(TipoRegra.Livre, Resolver(metodo, caminho).Tipo);

    [Fact]
    public void Indicadores_exigem_ver_negocio_e_etiquetas_exigem_editar()
    {
        var ver = Resolver("GET", "/api/negocios/indicadores");
        Assert.Equal(TipoRegra.Entidade, ver.Tipo);
        Assert.Equal(AcaoPermissao.Ver, ver.Acao);

        var editar = Resolver("PUT", "/api/negocios/5/etiquetas");
        Assert.Equal(TipoRegra.Entidade, editar.Tipo);
        Assert.Equal(AcaoPermissao.Editar, editar.Acao);
    }
}
