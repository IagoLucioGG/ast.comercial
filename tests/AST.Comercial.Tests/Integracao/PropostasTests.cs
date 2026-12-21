using System.Net;
using System.Net.Http.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Propostas: itens e totais, compartilhamento e resposta do cliente pelo link público (anônimo).</summary>
public class PropostasTests(ApiFixture api) : TesteApi(api)
{
    private async Task<long> NovaPropostaAsync(HttpClient http, decimal? desconto = null, decimal? frete = null)
    {
        var negocio = await NovoNegocioAsync(C.AdminA);
        return IdDe(await CriarAsync(http, "/odata/Propostas", new
        {
            Titulo = Unico("Proposta"), NegocioId = negocio, ClienteId = C.ClienteA, Desconto = desconto, CustoFrete = frete,
            DataExpiracao = DateTime.UtcNow.AddDays(30).ToString("O"),
        }));
    }

    private static Task<System.Text.Json.JsonElement> NovoItemAsync(HttpClient http, long proposta, double qtd, decimal preco, double desconto = 0)
        => CriarAsync(http, "/odata/Propostas@Produtos", new
        {
            PropostaId = proposta, ProdutoNome = "Serviço", Quantidade = qtd, PrecoUnitario = preco, Desconto = desconto,
        });

    private async Task<string> CompartilharAsync(HttpClient http, long proposta)
    {
        var resp = await http.PostAsync($"/odata/Propostas({proposta})/Compartilhar", null);
        await EsperarAsync(resp, HttpStatusCode.OK);
        return (await LerJsonAsync(resp)).GetProperty("chave").GetString()!;
    }

    private Task<Proposta> LerAsync(long id)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Propostas.AsNoTracking().SingleAsync(p => p.Id == id));

    [Fact]
    public async Task Recalcular_soma_itens_com_desconto_e_frete()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await NovaPropostaAsync(admin, desconto: 30m, frete: 50m);
        await NovoItemAsync(admin, id, 2, 100m, desconto: 10); // 180
        await NovoItemAsync(admin, id, 1, 99.99m);              // 99.99

        var resp = await admin.PostAsync($"/odata/Propostas({id})/Recalcular", null);
        await EsperarAsync(resp, HttpStatusCode.OK);

        Assert.Equal(299.99m, (await LerAsync(id)).Valor); // 279.99 - 30 + 50
        var itens = await Api.NoBancoAsync(C.EmpresaA, db => db.ItensProposta.AsNoTracking().Where(i => i.PropostaId == id).Select(i => i.Total).ToListAsync());
        Assert.Equal([180m, 99.99m], itens.OrderByDescending(x => x));
    }

    [Fact]
    public async Task Valor_nunca_fica_negativo()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await NovaPropostaAsync(admin, desconto: 1000m);
        await NovoItemAsync(admin, id, 1, 10m);

        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({id})/Recalcular", null), HttpStatusCode.OK);

        Assert.Equal(0m, (await LerAsync(id)).Valor);
    }

    [Fact]
    public async Task Item_com_valor_de_tipo_errado_da_422()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await NovaPropostaAsync(admin);

        await EsperarAsync(await admin.PostAsync("/odata/Propostas@Produtos", Json(new { PropostaId = id, Quantidade = "muitos" })), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Chave_publica_nao_pode_ser_escolhida_pelo_cliente()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var negocio = await NovoNegocioAsync(C.AdminA);

        var json = await CriarAsync(admin, "/odata/Propostas", new { Titulo = "Chave forjada", NegocioId = negocio, Chave = "minha-chave", Compartilhada = true });

        var p = await LerAsync(IdDe(json));
        Assert.Null(p.Chave);
        Assert.False(p.Compartilhada);
    }

    [Fact]
    public async Task Link_publico_mostra_a_proposta_sem_login_e_sem_cache()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await NovaPropostaAsync(admin);
        var chave = await CompartilharAsync(admin, id);
        Assert.Equal(chave, await CompartilharAsync(admin, id)); // idempotente

        using var anonimo = Api.ClienteAnonimo();
        var resp = await anonimo.GetAsync($"/api/publico/propostas/{chave}");
        await EsperarAsync(resp, HttpStatusCode.OK);

        Assert.Contains("no-store", resp.Headers.CacheControl?.ToString());
        Assert.Contains("noindex", string.Join(",", resp.Headers.GetValues("X-Robots-Tag")));
    }

    [Fact]
    public async Task Proposta_nao_compartilhada_ou_chave_invalida_da_404()
    {
        using var anonimo = Api.ClienteAnonimo();
        await EsperarAsync(await anonimo.GetAsync("/api/publico/propostas/chave-que-nao-existe-0000000000000000000000"), HttpStatusCode.NotFound);
        await EsperarAsync(await anonimo.PostAsJsonAsync("/api/publico/propostas/chave-que-nao-existe-0000000000000000000000/aceitar",
            new { nome = "X", email = "x@x.com" }), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Cliente_aceita_pelo_link_e_nao_responde_duas_vezes()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await NovaPropostaAsync(admin);
        var chave = await CompartilharAsync(admin, id);
        using var anonimo = Api.ClienteAnonimo();

        var resp = await anonimo.PostAsJsonAsync($"/api/publico/propostas/{chave}/aceitar", new { nome = "Fulano Cliente", email = "fulano@cliente.teste" });
        await EsperarAsync(resp, HttpStatusCode.OK);
        await EsperarAsync(await anonimo.PostAsJsonAsync($"/api/publico/propostas/{chave}/recusar", new { motivo = "mudei de ideia" }), HttpStatusCode.Conflict);

        var p = await LerAsync(id);
        Assert.Equal(StatusRespostaProposta.Aceita, p.StatusResposta);
        Assert.Equal(StatusAprovacaoProposta.Aprovada, p.StatusAprovacao);
        Assert.Equal("Fulano Cliente", p.RespondidaPorNome);
        Assert.NotNull(p.RespondidaEm);
    }

    [Fact]
    public async Task Cliente_recusa_pelo_link_com_motivo()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await NovaPropostaAsync(admin);
        var chave = await CompartilharAsync(admin, id);
        using var anonimo = Api.ClienteAnonimo();

        await EsperarAsync(await anonimo.PostAsJsonAsync($"/api/publico/propostas/{chave}/recusar", new { motivo = "Preço acima do orçamento" }), HttpStatusCode.OK);

        var p = await LerAsync(id);
        Assert.Equal(StatusRespostaProposta.Recusada, p.StatusResposta);
        Assert.Equal("Preço acima do orçamento", p.MotivoRecusa);
    }

    [Fact]
    public async Task Aceite_sem_nome_ou_email_valido_da_400()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var chave = await CompartilharAsync(admin, await NovaPropostaAsync(admin));
        using var anonimo = Api.ClienteAnonimo();

        await EsperarAsync(await anonimo.PostAsJsonAsync($"/api/publico/propostas/{chave}/aceitar", new { nome = "", email = "nao-e-email" }), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Proposta_vencida_abre_com_aviso_e_nao_responde()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await NovaPropostaAsync(admin);
        var chave = await CompartilharAsync(admin, id);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({id})", new { DataExpiracao = DateTime.UtcNow.AddDays(-1).ToString("O") }), HttpStatusCode.OK);

        using var anonimo = Api.ClienteAnonimo();
        // O cliente ainda vê a proposta, com o aviso de prazo encerrado, mas não responde.
        var publica = await LerJsonAsync(await anonimo.GetAsync($"/api/publico/propostas/{chave}"));
        Assert.True(publica.GetProperty("vencida").GetBoolean());
        Assert.False(publica.GetProperty("podeResponder").GetBoolean());
        Assert.Equal(HttpStatusCode.Forbidden, (await anonimo.PostAsJsonAsync($"/api/publico/propostas/{chave}/aceitar", new { nome = "X" })).StatusCode);
    }

    [Fact]
    public async Task Aprovar_e_rejeitar_sem_fluxo_mudam_o_status()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var aprovar = await NovaPropostaAsync(admin);
        var rejeitar = await NovaPropostaAsync(admin);

        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({aprovar})/Aprovar", Json(new { })), HttpStatusCode.NoContent);
        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({rejeitar})/Rejeitar", Json(new { comentario = "Margem baixa" })), HttpStatusCode.NoContent);

        Assert.Equal(StatusAprovacaoProposta.Aprovada, (await LerAsync(aprovar)).StatusAprovacao);
        Assert.Equal(StatusAprovacaoProposta.Rejeitada, (await LerAsync(rejeitar)).StatusAprovacao);
        // Rejeitada na aprovação não pode ser enviada ao cliente.
        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({rejeitar})/Compartilhar", null), HttpStatusCode.UnprocessableEntity);
    }
}
