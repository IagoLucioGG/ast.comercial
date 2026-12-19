using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Propostas, fase P2: revisões (mesmo número, revisão seguinte; só a última vale).</summary>
public class PropostasRevisoesTests(ApiFixture api) : TesteApi(api)
{
    private async Task<long> NovaAsync(HttpClient http, long? cliente = null)
    {
        var cli = cliente ?? C.ClienteA;
        var negocio = await NovoNegocioAsync(C.AdminA, ajuste: n => n.ClienteId = cli);
        return IdDe(await CriarAsync(http, "/odata/Propostas", new
        {
            Titulo = Unico("Proposta"), NegocioId = negocio, ClienteId = cli, DataExpiracao = DateTime.UtcNow.AddDays(30).ToString("O"),
        }));
    }

    private Task<Proposta> LerAsync(long id)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Propostas.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Id == id));

    private static async Task<JsonElement> RevisarAsync(HttpClient http, long id)
    {
        var resp = await http.PostAsync($"/odata/Propostas({id})/Revisar", null);
        await EsperarAsync(resp, HttpStatusCode.Created);
        return await LerJsonAsync(resp);
    }

    private static async Task<string> CompartilharAsync(HttpClient http, long id)
    {
        var resp = await http.PostAsync($"/odata/Propostas({id})/Compartilhar", null);
        await EsperarAsync(resp, HttpStatusCode.OK);
        return Prop(await LerJsonAsync(resp), "Chave").GetString()!;
    }

    [Fact]
    public async Task Revisar_copia_o_conteudo_no_mesmo_numero_e_a_anterior_fica_so_para_consulta()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = IdDe(await CriarAsync(admin, "/odata/Campos", new { Nome = Unico("Garantia"), Tipo = "Texto", EntidadeAlvo = "Proposta" }));
        var origem = await NovaAsync(admin);
        var item = IdDe(await CriarAsync(admin, "/odata/Propostas@Produtos", new { PropostaId = origem, ProdutoNome = "Serviço", Quantidade = 2, PrecoUnitario = 100m }));
        await CriarAsync(admin, "/odata/Propostas@Parcelas", new { PropostaId = origem, Numero = 1, Valor = 200m });
        await EsperarAsync(await admin.PutAsJsonAsync($"/api/valores-campo/proposta/{origem}", new { valores = new Dictionary<string, object> { [campo.ToString()] = "12 meses" } }), HttpStatusCode.NoContent);
        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({origem})/Recalcular", null), HttpStatusCode.OK);
        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({origem})/Aprovar", Json(new { })), HttpStatusCode.NoContent);
        await CompartilharAsync(admin, origem);

        var r = await RevisarAsync(admin, origem);
        var novaId = IdDe(r);
        var (o, n) = (await LerAsync(origem), await LerAsync(novaId));
        Assert.Equal($"PRO-{o.Numero}-2", Prop(r, "Codigo").GetString());
        Assert.Equal((o.Numero, o.Prefixo, o.Tipo, o.Titulo, o.Valor, o.NegocioId), (n.Numero, n.Prefixo, n.Tipo, n.Titulo, n.Valor, n.NegocioId));
        Assert.Equal((2, true, (long?)null), (n.Revisao!.Value, n.UltimaRevisao, n.UltimaRevisaoId));
        Assert.Equal((false, (long?)novaId), (o.UltimaRevisao, o.UltimaRevisaoId));
        Assert.Null(n.StatusAprovacao);
        Assert.False(n.Compartilhada);
        Assert.Equal(StatusRespostaProposta.Aguardando, n.StatusResposta);
        var (itens, parcelas) = await Api.NoBancoAsync(C.EmpresaA, async db =>
            (await db.ItensProposta.CountAsync(i => i.PropostaId == novaId), await db.ParcelasProposta.CountAsync(i => i.PropostaId == novaId)));
        Assert.Equal((1, 1), (itens, parcelas));
        Assert.Equal("12 meses", (await LerJsonAsync(await admin.GetAsync($"/api/valores-campo/proposta/{novaId}"))).GetProperty(campo.ToString()).GetString());

        // A revisão antiga não muda mais por nenhum caminho.
        var bloqueadas = new (string Nome, Func<Task<HttpResponseMessage>> Chamada)[]
        {
            ("PATCH", () => PatchAsync(admin, $"/odata/Propostas({origem})", new { Titulo = "Mudou" })),
            ("item novo", () => admin.PostAsync("/odata/Propostas@Produtos", Json(new { PropostaId = origem, ProdutoNome = "X", Quantidade = 1, PrecoUnitario = 1m }))),
            ("item editado", () => PatchAsync(admin, $"/odata/Propostas@Produtos({item})", new { Quantidade = 5 })),
            ("item excluído", () => admin.DeleteAsync($"/odata/Propostas@Produtos({item})")),
            ("parcela", () => admin.PostAsync("/odata/Propostas@Parcelas", Json(new { PropostaId = origem, Numero = 2, Valor = 1m }))),
            ("recalcular", () => admin.PostAsync($"/odata/Propostas({origem})/Recalcular", null)),
            ("compartilhar", () => admin.PostAsync($"/odata/Propostas({origem})/Compartilhar", null)),
            ("aprovar", () => admin.PostAsync($"/odata/Propostas({origem})/Aprovar", Json(new { }))),
            ("campos", () => admin.PutAsJsonAsync($"/api/valores-campo/proposta/{origem}", new { valores = new Dictionary<string, object> { [campo.ToString()] = "24 meses" } })),
            ("revisar de novo", () => admin.PostAsync($"/odata/Propostas({origem})/Revisar", null)),
            ("excluir", () => admin.DeleteAsync($"/odata/Propostas({origem})")),
            ("gerar pedido", () => admin.PostAsJsonAsync("/api/pedidos/de-proposta", new { propostaId = origem })),
        };
        foreach (var (nome, chamada) in bloqueadas)
        {
            var resp = await chamada();
            Assert.True(resp.StatusCode == HttpStatusCode.UnprocessableEntity, $"{nome}: {(int)resp.StatusCode} {await resp.Content.ReadAsStringAsync()}");
        }
        var depois = await LerAsync(origem);
        Assert.Equal((o.Titulo, o.Valor, true), (depois.Titulo, depois.Valor, depois.Ativo));

        // Duplicar uma revisão antiga é permitido (começa uma proposta nova a partir dela).
        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({origem})/Duplicar", Json(new { })), HttpStatusCode.Created);

        // A revisão 3 sai da 2; todas apontam para a atual; a lista vem da mais nova para a mais antiga.
        var terceira = IdDe(await RevisarAsync(admin, novaId));
        Assert.Equal(terceira, (await LerAsync(origem)).UltimaRevisaoId);
        var lista = (await LerJsonAsync(await admin.GetAsync($"/odata/Propostas({origem})/Revisoes"))).EnumerateArray().ToList();
        Assert.Equal([3, 2, 1], lista.Select(x => Prop(x, "Revisao").GetInt32()));
        Assert.Equal([true, false, false], lista.Select(x => Prop(x, "Atual").GetBoolean()));
        Assert.Equal($"PRO-{o.Numero}-3", Prop(lista[0], "Codigo").GetString());
    }

    [Fact]
    public async Task Numero_nao_muda_depois_que_a_proposta_tem_revisoes()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var origem = await NovaAsync(admin);
        var nova = IdDe(await RevisarAsync(admin, origem));
        var numero = (await LerAsync(nova)).Numero!.Value;
        await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({nova})", new { Numero = numero + 9000 }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({nova})", new { Titulo = "Revisão ajustada" }), HttpStatusCode.OK);
        Assert.Equal(numero, (await LerAsync(nova)).Numero);
    }

    [Fact]
    public async Task Link_da_revisao_antiga_avisa_qual_vale_e_nao_aceita_resposta()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var origem = await NovaAsync(admin);
        var chave = await CompartilharAsync(admin, origem);
        var codigoNovo = Prop(await RevisarAsync(admin, origem), "Codigo").GetString();

        using var anonimo = Api.ClienteAnonimo();
        var resp = await anonimo.GetAsync($"/api/publico/propostas/{chave}");
        await EsperarAsync(resp, HttpStatusCode.OK);
        var publica = await LerJsonAsync(resp);
        Assert.False(Prop(publica, "PodeResponder").GetBoolean());
        Assert.Equal(codigoNovo, Prop(publica, "SubstituidaPor").GetString());
        await EsperarAsync(await anonimo.PostAsJsonAsync($"/api/publico/propostas/{chave}/aceitar", new { nome = "Fulano" }), HttpStatusCode.Forbidden);
        Assert.Equal(StatusRespostaProposta.Aguardando, (await LerAsync(origem)).StatusResposta);
    }

    [Fact]
    public async Task Excluir_a_revisao_atual_devolve_a_vez_para_a_anterior()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var origem = await NovaAsync(admin);
        var segunda = IdDe(await RevisarAsync(admin, origem));
        await EsperarAsync(await admin.DeleteAsync($"/odata/Propostas({segunda})"), HttpStatusCode.NoContent);

        var o = await LerAsync(origem);
        Assert.Equal((true, (long?)null), (o.UltimaRevisao, o.UltimaRevisaoId));
        await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({origem})", new { Titulo = "Voltou a valer" }), HttpStatusCode.OK);

        // A revisão excluída continua ocupando o número 2: a próxima é a 3.
        var terceira = await LerAsync(IdDe(await RevisarAsync(admin, origem)));
        Assert.Equal(3, terceira.Revisao);
        var lista = (await LerJsonAsync(await admin.GetAsync($"/odata/Propostas({origem})/Revisoes"))).EnumerateArray().ToList();
        Assert.Equal([3, 1], lista.Select(x => Prop(x, "Revisao").GetInt32()));
    }

    [Fact]
    public async Task Revisoes_simultaneas_geram_uma_so()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var origem = await NovaAsync(admin);
        var respostas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => admin.PostAsync($"/odata/Propostas({origem})/Revisar", null)));
        Assert.Single(respostas, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(respostas.Where(r => r.StatusCode != HttpStatusCode.Created),
            r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Conflict, HttpStatusCode.UnprocessableEntity }));
        var numero = (await LerAsync(origem)).Numero;
        var atuais = await Api.NoBancoAsync(C.EmpresaA, db => db.Propostas.CountAsync(p => p.Numero == numero && p.Tipo == TipoProposta.Proposta && p.UltimaRevisao));
        Assert.Equal(1, atuais);
    }

    [Fact]
    public async Task Revisar_cancela_a_aprovacao_pendente_da_anterior_e_a_nova_e_avaliada()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var cliente = IdDe(await CriarAsync(admin, "/odata/Clientes", new { Nome = Unico("Cliente revisão") }));
        var bruno = await Api.NoBancoAsync(C.EmpresaA, db => db.Usuarios.IgnoreQueryFilters().Where(u => u.Email == Cenario.EmailBruno).Select(u => u.Id).SingleAsync());
        var fluxoResp = await admin.PostAsJsonAsync("/api/fluxos-aprovacao", new
        {
            nome = Unico("Regra revisão"), entidade = "Proposta", tipo = "ControleAlcada", mensagem = "Fale com a diretoria.", ordem = 0, ativo = true,
            filtros = new[] { new { grupo = 0, campoReferencia = "ClienteId", operador = "Igual", valor = cliente.ToString() } },
            niveis = new[] { new { descricao = "Nível 1", aprovadores = new[] { new { usuarioId = bruno } } } },
        });
        await EsperarAsync(fluxoResp, HttpStatusCode.Created);
        var fluxo = (await LerJsonAsync(fluxoResp)).GetProperty("id").GetInt64();
        try
        {
            var origem = await NovaAsync(admin, cliente);
            Assert.Equal(StatusAprovacaoProposta.Pendente, (await LerAsync(origem)).StatusAprovacao);

            var nova = IdDe(await RevisarAsync(admin, origem));
            var (o, n) = (await LerAsync(origem), await LerAsync(nova));
            Assert.Null(o.StatusAprovacao);
            Assert.Equal(StatusAprovacaoProposta.Pendente, n.StatusAprovacao);
            var abertas = await Api.NoBancoAsync(C.EmpresaA, db => db.SolicitacoesAprovacao
                .Where(s => s.EntidadeAlvo == EntidadeAlvo.Proposta && (s.RegistroId == origem || s.RegistroId == nova))
                .Select(s => s.RegistroId).ToListAsync());
            Assert.Equal([nova], abertas);
        }
        finally { await admin.DeleteAsync($"/odata/FluxosAprovacao({fluxo})"); }
    }
}
