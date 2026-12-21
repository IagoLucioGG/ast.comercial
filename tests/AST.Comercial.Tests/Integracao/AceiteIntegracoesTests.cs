using System.Net;
using System.Net.Http.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using IntegracaoEntidade = AST.Comercial.Domain.Entidades.Integracao;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Roteiro de aceite das integrações (docs/aceite/04-automacoes-integracoes.md): webhook de entrada das "Integrações e
/// aplicativos" com a chave externa de registros mesclados, token do usuário de integração e o .ics de uma atividade.
/// RD Station, chaves de API, REST hooks e agenda pessoal têm os testes em IntegracoesProntasTests.
/// </summary>
public class AceiteIntegracoesTests(ApiFixture api) : TesteApi(api)
{
    private sealed record Webhook(long IntegracaoId, string Chave, long FluxoId);

    /// <summary>Integração ligada com um fluxo de entrada por webhook para Cliente (chave de duplicidade: ChaveExterna).</summary>
    private Task<Webhook> NovoWebhookAsync(string? identificadorCampo = null, string? identificadorValor = null, StatusIntegracao status = StatusIntegracao.Ligado)
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var integracao = new IntegracaoEntidade
            {
                EmpresaId = C.EmpresaA, Nome = Unico("ERP aceite"), Provedor = "ERP de teste", Status = status,
                TipoAuth = TipoAutenticacao.Nenhuma, ChaveWebhook = Guid.NewGuid().ToString("N"),
            };
            db.Integracoes.Add(integracao);
            await db.SaveChangesAsync();
            var fluxo = new FluxoIntegracao
            {
                EmpresaId = C.EmpresaA, IntegracaoId = integracao.Id, Nome = "Clientes do ERP", Direcao = DirecaoFluxo.Entrada,
                EntidadeAlvo = EntidadeAlvo.Cliente, ModoEntrada = ModoEntrada.Webhook, Duplicidade = ComportamentoDuplicidade.CriarOuAtualizar,
                CampoChaveDuplicidade = "ChaveExterna", WebhookCampoIdentificador = identificadorCampo, WebhookValorIdentificador = identificadorValor,
            };
            db.FluxosIntegracao.Add(fluxo);
            await db.SaveChangesAsync();
            foreach (var (interno, externo, ordem) in new[] { ("ChaveExterna", "id", 1), ("Nome", "nome", 2), ("Email", "contato.email", 3) })
                db.MapeamentosIntegracao.Add(new MapeamentoCampoIntegracao
                {
                    EmpresaId = C.EmpresaA, IntegracaoId = integracao.Id, FluxoIntegracaoId = fluxo.Id, EntidadeAlvo = EntidadeAlvo.Cliente,
                    CampoInterno = interno, CampoExterno = externo, Direcao = DirecaoMapeamento.Entrada, Ordem = ordem,
                });
            await db.SaveChangesAsync();
            return new Webhook(integracao.Id, integracao.ChaveWebhook!, fluxo.Id);
        });

    private Task<List<Cliente>> ClientesPorChaveAsync(string chave)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Clientes.IgnoreQueryFilters().AsNoTracking().Where(c => c.ChaveExterna == chave && c.Ativo).ToListAsync());

    private static Task<HttpResponseMessage> Chamar(HttpClient http, string chave, object corpo)
        => http.PostAsJsonAsync($"/integracoes/callback/{chave}", corpo);

    [Fact]
    public async Task Webhook_de_entrada_cria_depois_atualiza_pela_chave_externa_e_registra_o_log()
    {
        var w = await NovoWebhookAsync();
        var externo = $"ERP-{Guid.NewGuid():N}"[..20];
        using var anonimo = Api.ClienteAnonimo();

        var criado = await LerJsonAsync(await Chamar(anonimo, w.Chave, new { id = externo, nome = "Cliente do ERP", contato = new { email = $"{externo}@erp.teste" } }));
        Assert.True(Prop(criado, "recebido").GetBoolean());
        Assert.True(Prop(criado, "processado").GetBoolean());
        var cliente = Assert.Single(await ClientesPorChaveAsync(externo));
        Assert.Equal("Cliente do ERP", cliente.Nome);
        Assert.Equal($"{externo}@erp.teste", cliente.Email);

        await EsperarAsync(await Chamar(anonimo, w.Chave, new { id = externo, nome = "Cliente do ERP (renomeado)", contato = new { email = $"{externo}@erp.teste" } }), HttpStatusCode.OK);
        var atualizado = Assert.Single(await ClientesPorChaveAsync(externo));      // o mesmo registro, sem duplicar
        Assert.Equal(cliente.Id, atualizado.Id);
        Assert.Equal("Cliente do ERP (renomeado)", atualizado.Nome);

        var logs = await Api.NoBancoAsync(C.EmpresaA, db => db.LogsIntegracao.IgnoreQueryFilters().AsNoTracking().Where(l => l.IntegracaoId == w.IntegracaoId).ToListAsync());
        Assert.Equal(2, logs.Count);
        Assert.All(logs, l => Assert.True(l.Sucesso));
        Assert.All(logs, l => Assert.Equal(cliente.Id, l.RegistroId));
    }

    [Fact]
    public async Task Webhook_com_chave_errada_integracao_desligada_ou_corpo_invalido_nao_grava_nada()
    {
        var ligada = await NovoWebhookAsync();
        var desligada = await NovoWebhookAsync(status: StatusIntegracao.Desligado);
        var externo = $"ERP-{Guid.NewGuid():N}"[..20];
        using var anonimo = Api.ClienteAnonimo();

        await EsperarAsync(await Chamar(anonimo, "chave-que-nao-existe", new { id = externo, nome = "X" }), HttpStatusCode.NotFound);
        await EsperarAsync(await Chamar(anonimo, desligada.Chave, new { id = externo, nome = "X" }), HttpStatusCode.NotFound);
        await EsperarAsync(await anonimo.PostAsync($"/integracoes/callback/{ligada.Chave}", new StringContent("{ não é json", System.Text.Encoding.UTF8, "application/json")),
            HttpStatusCode.BadRequest);
        Assert.Empty(await ClientesPorChaveAsync(externo));
    }

    [Fact]
    public async Task Webhook_so_aplica_o_fluxo_cujo_identificador_bate_com_o_corpo()
    {
        var w = await NovoWebhookAsync("evento", "cliente.criado");
        var externo = $"ERP-{Guid.NewGuid():N}"[..20];
        using var anonimo = Api.ClienteAnonimo();

        var outro = await LerJsonAsync(await Chamar(anonimo, w.Chave, new { evento = "pedido.criado", id = externo, nome = "Não deve entrar" }));
        Assert.False(Prop(outro, "processado").GetBoolean());
        Assert.Empty(await ClientesPorChaveAsync(externo));

        var certo = await LerJsonAsync(await Chamar(anonimo, w.Chave, new { evento = "cliente.criado", id = externo, nome = "Deve entrar" }));
        Assert.True(Prop(certo, "processado").GetBoolean());
        Assert.Single(await ClientesPorChaveAsync(externo));
    }

    [Fact]
    public async Task Webhook_com_a_chave_de_um_cliente_mesclado_atualiza_o_que_ficou_sem_criar_outro()
    {
        var w = await NovoWebhookAsync();
        var chaveSai = $"ERP-{Guid.NewGuid():N}"[..20];
        var chaveFica = $"ERP-{Guid.NewGuid():N}"[..20];
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var anonimo = Api.ClienteAnonimo();
        await EsperarAsync(await Chamar(anonimo, w.Chave, new { id = chaveSai, nome = "Duplicado do ERP" }), HttpStatusCode.OK);
        await EsperarAsync(await Chamar(anonimo, w.Chave, new { id = chaveFica, nome = "Principal do ERP" }), HttpStatusCode.OK);
        var sai = Assert.Single(await ClientesPorChaveAsync(chaveSai)).Id;
        var fica = Assert.Single(await ClientesPorChaveAsync(chaveFica)).Id;

        await EsperarAsync(await admin.PostAsJsonAsync("/api/mesclagem/clientes", new { mantemId = fica, removeId = sai }), HttpStatusCode.OK);
        Assert.Empty(await ClientesPorChaveAsync(chaveSai));                         // o que saiu perdeu a chave

        // O ERP ainda manda a chave antiga: o sistema reconhece que ela agora pertence ao cliente que ficou.
        await EsperarAsync(await Chamar(anonimo, w.Chave, new { id = chaveSai, nome = "Principal do ERP (via chave antiga)" }), HttpStatusCode.OK);
        var repetidos = await Api.NoBancoAsync(C.EmpresaA, db => db.Clientes.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.Nome == "Principal do ERP (via chave antiga)" && c.Ativo).ToListAsync());
        var principal = Assert.Single(repetidos);                                    // nenhum cliente novo foi criado
        Assert.Equal(fica, principal.Id);
        // Como o mapeamento grava "id" em ChaveExterna, o cliente que ficou passa a levar a chave que o ERP mandou por último.
        Assert.Equal(chaveSai, principal.ChaveExterna);
    }

    [Fact]
    public async Task Token_do_usuario_de_integracao_vale_como_administrador_e_so_o_ultimo_token_funciona()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var criado = await CriarAsync(admin, "/odata/Usuarios", new
        {
            Nome = Unico("Integração ERP"), Email = $"erp-{Guid.NewGuid():N}@integracoes.teste", Tipo = "Integracao", DescricaoIntegracao = "Integração com o ERP",
        });
        var id = IdDe(criado);

        async Task<string> NovoTokenAsync()
        {
            var resp = await admin.PostAsync($"/odata/Usuarios({id})/RegenerarToken", null);
            await EsperarAsync(resp, HttpStatusCode.OK);
            return Prop(await LerJsonAsync(resp), "TokenIntegracao").GetString()!;
        }
        HttpClient ComToken(string token)
        {
            var http = Api.ClienteAnonimo();
            http.DefaultRequestHeaders.Add("X-Api-Key", token);
            return http;
        }

        var primeiro = await NovoTokenAsync();
        using (var http = ComToken(primeiro))
        {
            await EsperarAsync(await http.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);
            await EsperarAsync(await http.PostAsync("/odata/Clientes", Json(new { Nome = Unico("Criado pelo ERP") })), HttpStatusCode.Created);
        }

        var segundo = await NovoTokenAsync();
        Assert.NotEqual(primeiro, segundo);
        using (var antigo = ComToken(primeiro)) await EsperarAsync(await antigo.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.Unauthorized);
        using (var novo = ComToken(segundo)) await EsperarAsync(await novo.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);

        await EsperarAsync(await PatchAsync(admin, $"/odata/Usuarios({id})", new { Ativo = false }), HttpStatusCode.OK);
        using (var inativo = ComToken(segundo)) await EsperarAsync(await inativo.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.Unauthorized);

        // Só usuário de integração tem token para regenerar.
        var recusa = await EsperarAsync(await admin.PostAsync($"/odata/Usuarios({C.Ana})/RegenerarToken", null), HttpStatusCode.BadRequest);
        Assert.Contains("usuários de integração", recusa);
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.PostAsync($"/odata/Usuarios({id})/RegenerarToken", null), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Ics_de_uma_atividade_so_sai_para_quem_ve_a_atividade()
    {
        var id = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var a = new Atividade
            {
                EmpresaId = C.EmpresaA, Titulo = Unico("Reunião reservada"), ResponsavelId = C.AdminA, TipoAtividadeId = C.TipoTarefa,
                DataVencimento = DateTime.UtcNow.AddDays(2),
            };
            db.Atividades.Add(a);
            await db.SaveChangesAsync();
            return a.Id;
        });
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await EsperarAsync(await admin.GetAsync($"/api/atividades/{id}/ics"), HttpStatusCode.OK);

        using var ana = await ComoAsync(Cenario.EmailAna);
        var pelaApi = await ana.GetAsync($"/odata/Atividades({id})");            // Ana não vê a atividade do administrador...
        Assert.Equal(HttpStatusCode.NotFound, pelaApi.StatusCode);
        var ics = await ana.GetAsync($"/api/atividades/{id}/ics");               // ...e o .ics não pode abrir essa porta
        Assert.True(ics.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden, $"o .ics devolveu {(int)ics.StatusCode} para quem não vê a atividade");
    }
}
