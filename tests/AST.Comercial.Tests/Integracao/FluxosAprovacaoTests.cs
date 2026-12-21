using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Regras de aprovação (fluxos): proposta e negócio. Cada teste filtra pelo próprio cliente, para o fluxo não pegar
/// registros dos outros testes, e desativa o fluxo no fim.
/// </summary>
public class FluxosAprovacaoTests(ApiFixture api) : TesteApi(api)
{
    private sealed record Filtro(string Campo, string Operador, string? Valor, int Grupo = 0);

    private Task<long> UsuarioAsync(string email)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Usuarios.IgnoreQueryFilters().Where(u => u.Email == email).Select(u => u.Id).SingleAsync());

    private static async Task<long> NovoClienteAsync(HttpClient admin)
        => IdDe(await CriarAsync(admin, "/odata/Clientes", new { Nome = Unico("Cliente aprovação") }));

    private static async Task<long> FluxoAsync(HttpClient admin, string entidade, string tipo, IEnumerable<Filtro> filtros, params long[][] niveis)
    {
        var resp = await admin.PostAsJsonAsync("/api/fluxos-aprovacao", new
        {
            nome = Unico("Regra"), entidade, tipo, mensagem = "Fale com a diretoria.", ordem = 0, ativo = true,
            filtros = filtros.Select(f => new { grupo = f.Grupo, campoReferencia = f.Campo, operador = f.Operador, valor = f.Valor }),
            niveis = niveis.Select((n, i) => new { descricao = $"Nível {i + 1}", aprovadores = n.Select(u => new { usuarioId = u }) }),
        });
        await EsperarAsync(resp, HttpStatusCode.Created);
        return (await LerJsonAsync(resp)).GetProperty("id").GetInt64();
    }

    private static Task DesativarAsync(HttpClient admin, long fluxo) => admin.DeleteAsync($"/odata/FluxosAprovacao({fluxo})");

    private static async Task<List<JsonElement>> MinhasAsync(HttpClient http)
    {
        var resp = await http.GetAsync("/api/aprovacoes/minhas");
        await EsperarAsync(resp, HttpStatusCode.OK);
        return (await LerJsonAsync(resp)).EnumerateArray().ToList();
    }

    private static Task<HttpResponseMessage> DecidirAsync(HttpClient http, long solicitacao, bool aprovar, string? comentario = null)
        => http.PostAsJsonAsync($"/api/aprovacoes/{solicitacao}/{(aprovar ? "aprovar" : "rejeitar")}", new { comentario });

    // ---------------- Proposta (comportamento que já existia) ----------------

    private async Task<long> PropostaAsync(HttpClient admin, long cliente)
    {
        var negocio = await NovoNegocioAsync(C.AdminA, ajuste: n => n.ClienteId = cliente);
        return IdDe(await CriarAsync(admin, "/odata/Propostas", new
        {
            Titulo = Unico("Proposta"), NegocioId = negocio, ClienteId = cliente, DataExpiracao = DateTime.UtcNow.AddDays(30).ToString("O"),
        }));
    }

    private Task<Proposta> LerPropostaAsync(long id)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Propostas.AsNoTracking().SingleAsync(p => p.Id == id));

    [Fact]
    public async Task Proposta_com_desconto_passa_pelos_niveis_e_so_e_enviada_depois_de_aprovada()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var bruno = await ComoAsync(Cenario.EmailBruno);
        using var dora = await ComoAsync(Cenario.EmailDora);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var cliente = await NovoClienteAsync(admin);
        var fluxo = await FluxoAsync(admin, "Proposta", "ControleAlcada",
            [new("ClienteId", "Igual", cliente.ToString()), new("DescontoPercentual", "Maior", "10")],
            [C.Bruno], [C.Dora]);
        try
        {
            var id = await PropostaAsync(admin, cliente);
            Assert.Null((await LerPropostaAsync(id)).StatusAprovacao);
            await CriarAsync(admin, "/odata/Propostas@Produtos", new { PropostaId = id, ProdutoNome = "Serviço", Quantidade = 1, PrecoUnitario = 1000m, Desconto = 20 });
            Assert.Equal(StatusAprovacaoProposta.Pendente, (await LerPropostaAsync(id)).StatusAprovacao);
            await EsperarAsync(await admin.PostAsync($"/odata/Propostas({id})/Compartilhar", null), HttpStatusCode.UnprocessableEntity);

            var sol = (await MinhasAsync(bruno)).Single(s => s.GetProperty("registroId").GetInt64() == id);
            var solId = sol.GetProperty("id").GetInt64();
            Assert.Equal("Proposta", sol.GetProperty("entidade").GetString());
            Assert.DoesNotContain(await MinhasAsync(dora), s => s.GetProperty("id").GetInt64() == solId);

            await EsperarAsync(await DecidirAsync(ana, solId, true), HttpStatusCode.Forbidden);
            await EsperarAsync(await DecidirAsync(bruno, solId, true), HttpStatusCode.OK);
            Assert.Equal(StatusAprovacaoProposta.Pendente, (await LerPropostaAsync(id)).StatusAprovacao);
            await EsperarAsync(await DecidirAsync(dora, solId, true), HttpStatusCode.OK);

            Assert.Equal(StatusAprovacaoProposta.Aprovada, (await LerPropostaAsync(id)).StatusAprovacao);
            await EsperarAsync(await admin.PostAsync($"/odata/Propostas({id})/Compartilhar", null), HttpStatusCode.OK);
        }
        finally { await DesativarAsync(admin, fluxo); }
    }

    [Fact]
    public async Task Proposta_rejeitada_exige_motivo_e_volta_a_aprovacao_quando_muda()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var bruno = await ComoAsync(Cenario.EmailBruno);
        var cliente = await NovoClienteAsync(admin);
        var fluxo = await FluxoAsync(admin, "Proposta", "Bloqueio", [new("ClienteId", "Igual", cliente.ToString())], [C.Bruno]);
        try
        {
            var id = await PropostaAsync(admin, cliente);
            Assert.Equal(StatusAprovacaoProposta.Pendente, (await LerPropostaAsync(id)).StatusAprovacao);
            var solId = (await MinhasAsync(bruno)).Single(s => s.GetProperty("registroId").GetInt64() == id).GetProperty("id").GetInt64();

            await EsperarAsync(await DecidirAsync(bruno, solId, false), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await DecidirAsync(bruno, solId, false, "Prazo curto"), HttpStatusCode.OK);
            Assert.Equal(StatusAprovacaoProposta.Rejeitada, (await LerPropostaAsync(id)).StatusAprovacao);

            await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({id})", new { CustoFrete = 30m }), HttpStatusCode.OK);
            Assert.Equal(StatusAprovacaoProposta.Pendente, (await LerPropostaAsync(id)).StatusAprovacao);
        }
        finally { await DesativarAsync(admin, fluxo); }
    }

    // ---------------- Negócio ----------------

    private async Task<string[]> PendenciasAsync(HttpClient http, long negocio)
    {
        var resp = await http.GetAsync($"/odata/Negocios({negocio})/PendenciasGanho");
        await EsperarAsync(resp, HttpStatusCode.OK);
        return (await LerJsonAsync(resp)).EnumerateObject().First().Value.EnumerateArray().Select(e => e.GetString()!).ToArray();
    }

    private Task<Negocio> LerNegocioBancoAsync(long id)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Negocios.IgnoreQueryFilters().AsNoTracking().SingleAsync(n => n.Id == id));

    [Fact]
    public async Task Negocio_que_se_enquadra_so_e_ganho_depois_de_aprovado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var bruno = await ComoAsync(Cenario.EmailBruno);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var cliente = await NovoClienteAsync(admin);
        var fluxo = await FluxoAsync(admin, "Negocio", "ControleAlcada",
            [new("ClienteId", "Igual", cliente.ToString()), new("Valor", "Maior", "1000")], [C.Bruno]);
        try
        {
            var pequeno = await NovoNegocioAsync(C.Ana, valor: 500m, ajuste: n => n.ClienteId = cliente);
            var grande = await NovoNegocioAsync(C.Ana, valor: 5000m, ajuste: n => n.ClienteId = cliente);

            Assert.DoesNotContain(await PendenciasAsync(ana, pequeno), p => p.Contains("aprovação"));
            var pendencias = await PendenciasAsync(ana, grande);
            Assert.Contains(pendencias, p => p.Contains("precisa de aprovação") && p.Contains("Fale com a diretoria."));
            await EsperarAsync(await ana.PostAsync($"/odata/Negocios({grande})/Ganhar", null), HttpStatusCode.UnprocessableEntity);

            await EsperarAsync(await ana.PostAsJsonAsync($"/odata/Negocios({grande})/SolicitarAprovacao", new { observacao = "Cliente estratégico" }), HttpStatusCode.OK);
            Assert.Equal(StatusAprovacaoProposta.Pendente, (await LerNegocioBancoAsync(grande)).StatusAprovacao);
            Assert.Contains(await PendenciasAsync(ana, grande), p => p.Contains("aguardando aprovação"));
            await EsperarAsync(await ana.PostAsJsonAsync($"/odata/Negocios({grande})/SolicitarAprovacao", new { }), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await ana.PostAsJsonAsync($"/odata/Negocios({pequeno})/SolicitarAprovacao", new { }), HttpStatusCode.UnprocessableEntity);

            var sol = (await MinhasAsync(bruno)).Single(s => s.GetProperty("registroId").GetInt64() == grande);
            Assert.Equal("Negocio", sol.GetProperty("entidade").GetString());
            Assert.Equal(5000m, sol.GetProperty("registro").GetProperty("valor").GetDecimal());
            await EsperarAsync(await DecidirAsync(bruno, sol.GetProperty("id").GetInt64(), true), HttpStatusCode.OK);

            Assert.Equal(StatusAprovacaoProposta.Aprovada, (await LerNegocioBancoAsync(grande)).StatusAprovacao);
            Assert.DoesNotContain(await PendenciasAsync(ana, grande), p => p.Contains("aprovação"));
            await EsperarAsync(await ana.PostAsync($"/odata/Negocios({grande})/Ganhar", null), HttpStatusCode.NoContent);
            await EsperarAsync(await ana.PostAsync($"/odata/Negocios({pequeno})/Ganhar", null), HttpStatusCode.NoContent);

            var historico = await LerJsonAsync(await ana.GetAsync($"/api/aprovacoes/historico?entidade=Negocio&id={grande}"));
            Assert.Equal("Aprovada", historico.EnumerateArray().First().GetProperty("situacao").GetString());
        }
        finally { await DesativarAsync(admin, fluxo); }
    }

    [Fact]
    public async Task Mudar_o_valor_do_negocio_aprovado_reabre_a_aprovacao_e_rejeicao_bloqueia()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var bruno = await ComoAsync(Cenario.EmailBruno);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var cliente = await NovoClienteAsync(admin);
        var fluxo = await FluxoAsync(admin, "Negocio", "Bloqueio", [new("ClienteId", "Igual", cliente.ToString())], [C.Bruno]);
        try
        {
            var id = await NovoNegocioAsync(C.Ana, valor: 2000m, ajuste: n => n.ClienteId = cliente);
            await EsperarAsync(await ana.PostAsJsonAsync($"/odata/Negocios({id})/SolicitarAprovacao", new { }), HttpStatusCode.OK);
            long Sol(List<JsonElement> l) => l.Single(s => s.GetProperty("registroId").GetInt64() == id).GetProperty("id").GetInt64();
            await EsperarAsync(await DecidirAsync(bruno, Sol(await MinhasAsync(bruno)), true), HttpStatusCode.OK);
            Assert.Equal(StatusAprovacaoProposta.Aprovada, (await LerNegocioBancoAsync(id)).StatusAprovacao);

            // PATCH não muda a situação da aprovação; mudar o valor reabre.
            await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { StatusAprovacao = "Aprovada", Titulo = Unico("Renomeado") }), HttpStatusCode.OK);
            Assert.Equal(StatusAprovacaoProposta.Aprovada, (await LerNegocioBancoAsync(id)).StatusAprovacao);
            await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { Valor = 9000m }), HttpStatusCode.OK);
            Assert.Null((await LerNegocioBancoAsync(id)).StatusAprovacao);

            await EsperarAsync(await ana.PostAsJsonAsync($"/odata/Negocios({id})/SolicitarAprovacao", new { }), HttpStatusCode.OK);
            await EsperarAsync(await DecidirAsync(bruno, Sol(await MinhasAsync(bruno)), false, "Valor alto demais"), HttpStatusCode.OK);
            Assert.Equal(StatusAprovacaoProposta.Rejeitada, (await LerNegocioBancoAsync(id)).StatusAprovacao);
            Assert.Contains(await PendenciasAsync(ana, id), p => p.Contains("rejeitado"));
            await EsperarAsync(await ana.PostAsync($"/odata/Negocios({id})/Ganhar", null), HttpStatusCode.UnprocessableEntity);
        }
        finally { await DesativarAsync(admin, fluxo); }
    }

    [Fact]
    public async Task Fluxo_de_negocio_aceita_so_campos_do_negocio_e_lista_traz_a_entidade()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var invalido = await admin.PostAsJsonAsync("/api/fluxos-aprovacao", new
        {
            nome = "X", entidade = "Negocio", tipo = "Bloqueio", ordem = 0,
            filtros = new[] { new { grupo = 0, campoReferencia = "DescontoPercentual", operador = "Maior", valor = "5" } },
            niveis = new[] { new { aprovadores = new[] { new { usuarioId = C.Bruno } } } },
        });
        await EsperarAsync(invalido, HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsJsonAsync("/api/fluxos-aprovacao", new { nome = "Y", entidade = "Cliente", tipo = "Bloqueio" }), HttpStatusCode.UnprocessableEntity);

        var campos = await LerJsonAsync(await admin.GetAsync("/api/fluxos-aprovacao/campos?entidade=Negocio"));
        Assert.Contains(campos.EnumerateArray(), c => c.GetProperty("campo").GetString() == "FunilId");

        var cliente = await NovoClienteAsync(admin);
        var fluxo = await FluxoAsync(admin, "Negocio", "Bloqueio", [new("ClienteId", "Igual", cliente.ToString())], [C.Bruno]);
        try
        {
            var lista = await LerJsonAsync(await admin.GetAsync("/api/fluxos-aprovacao"));
            var meu = lista.EnumerateArray().Single(f => f.GetProperty("id").GetInt64() == fluxo);
            Assert.Equal("Negocio", meu.GetProperty("entidade").GetString());
        }
        finally { await DesativarAsync(admin, fluxo); }
    }
}
