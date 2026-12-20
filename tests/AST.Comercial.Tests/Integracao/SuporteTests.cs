using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// 3.12: acesso do suporte da plataforma. O Administrador libera por N horas (com motivo e modo) e revoga quando quiser;
/// o servidor confere a liberação a cada requisição, aplica o somente leitura e registra tudo na trilha e na auditoria.
/// </summary>
public class SuporteTests(ApiFixture api) : TesteApi(api)
{
    private static object Entrada(string? chave = null, long? empresa = null, string nome = "Sueli Suporte")
        => new { empresaId = empresa ?? 0, chave = chave ?? ApiFixture.ChavePlataformaTeste, nome, email = "sueli@plataforma.teste" };

    private async Task<HttpResponseMessage> EntrarAsync(string? chave = null, string nome = "Sueli Suporte")
    {
        using var anonimo = Api.ClienteAnonimo();
        return await anonimo.PostAsJsonAsync("/api/suporte/entrar", Entrada(chave, C.EmpresaA, nome));
    }

    /// <summary>Entra como suporte e devolve um cliente HTTP com o token da sessão.</summary>
    private async Task<(HttpClient Http, JsonElement Sessao)> SessaoAsync()
    {
        var resp = await EntrarAsync();
        await EsperarAsync(resp, HttpStatusCode.OK);
        var sessao = await LerJsonAsync(resp);
        var http = Api.ClienteAnonimo();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Prop(sessao, "token").GetString());
        return (http, sessao);
    }

    private static async Task<long> LiberarAsync(HttpClient admin, string modo, int horas = 2, string motivo = "Investigar problema nas propostas")
    {
        var resp = await admin.PostAsJsonAsync("/api/suporte/liberacoes", new { horas, motivo, modo });
        await EsperarAsync(resp, HttpStatusCode.OK);
        return Prop(await LerJsonAsync(resp), "id").GetInt64();
    }

    private async Task LimparAsync(HttpClient admin)
    {
        foreach (var l in await ListaAsync(admin, "/api/suporte/liberacoes"))
            if (Prop(l, "situacao").GetString() == "Vigente")
                await admin.PostAsync($"/api/suporte/liberacoes/{Prop(l, "id").GetInt64()}/revogar", null);
        await admin.PutAsJsonAsync("/api/suporte/politica", new { politica = "PedirLiberacao" });
    }

    private async Task<List<(string Tipo, string Autor, string? Detalhe)>> EventosAsync(HttpClient admin, long? liberacao = null)
        => (await ListaAsync(admin, $"/api/suporte/eventos?top=500{(liberacao is null ? "" : $"&liberacaoId={liberacao}")}"))
            .Select(e => (Prop(e, "tipo").GetString()!, Prop(e, "autor").GetString()!, Prop(e, "detalhe").GetString())).ToList();

    [Fact]
    public async Task Sem_liberacao_o_suporte_nao_entra_e_chave_errada_nao_abre_nada()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await LimparAsync(admin);
        await EsperarAsync(await EntrarAsync("chave-errada-qualquer-0123456789"), HttpStatusCode.Unauthorized);
        var msg = await EsperarAsync(await EntrarAsync(), HttpStatusCode.Forbidden);
        Assert.Contains("não liberou", msg);
        Assert.Contains(await EventosAsync(admin), e => e.Tipo == "Negada" && e.Autor.StartsWith("Sueli Suporte"));
        // Empresa inexistente.
        using var anonimo = Api.ClienteAnonimo();
        await EsperarAsync(await anonimo.PostAsJsonAsync("/api/suporte/entrar", Entrada(null, 987654321)), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Somente_leitura_e_aplicado_no_servidor_e_tudo_fica_registrado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await LimparAsync(admin);
        var liberacao = await LiberarAsync(admin, "SomenteLeitura");
        try
        {
            var (suporte, sessao) = await SessaoAsync();
            using var _ = suporte;
            Assert.Equal("SomenteLeitura", Prop(sessao, "modo").GetString());
            Assert.StartsWith("Suporte: ", Prop(sessao, "nome").GetString());

            // Lê tudo o que o administrador lê.
            await EsperarAsync(await suporte.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);
            var minhas = await LerJsonAsync(await suporte.GetAsync("/api/permissoes/minhas"));
            Assert.Equal("SomenteLeitura", Prop(Prop(minhas, "suporte"), "modo").GetString());

            // Qualquer escrita é recusada, pela API e pelo OData.
            var corpo = await EsperarAsync(await PatchAsync(suporte, $"/odata/Clientes({C.ClienteA})", new { Observacoes = "alterado pelo suporte" }), HttpStatusCode.Forbidden);
            Assert.Contains("somente leitura", corpo);
            await EsperarAsync(await suporte.PostAsJsonAsync("/odata/Etiquetas", new { Nome = Unico("Etiqueta"), Cor = "#22c55e" }), HttpStatusCode.Forbidden);
            await EsperarAsync(await suporte.PutAsJsonAsync("/api/aparencia", new { corPrincipal = "#000000" }), HttpStatusCode.Forbidden);
            Assert.NotEqual("alterado pelo suporte", await Api.NoBancoAsync(C.EmpresaA, db => db.Clientes.Where(c => c.Id == C.ClienteA).Select(c => c.Observacoes).SingleAsync()));

            // O suporte nunca mexe nas liberações.
            await EsperarAsync(await suporte.PostAsync($"/api/suporte/liberacoes/{liberacao}/revogar", null), HttpStatusCode.Forbidden);
            await EsperarAsync(await suporte.GetAsync("/api/suporte/liberacoes"), HttpStatusCode.Forbidden);

            var trilha = await EventosAsync(admin, liberacao);
            Assert.Contains(trilha, e => e.Tipo == "Liberada" && e.Detalhe!.Contains("Investigar"));
            Assert.Contains(trilha, e => e.Tipo == "Entrada" && e.Autor.Contains("sueli@plataforma.teste"));
            Assert.Contains(trilha, e => e.Tipo == "Requisicao" && e.Detalhe!.StartsWith("GET /odata/Clientes") && e.Detalhe.EndsWith("200"));
            Assert.Contains(trilha, e => e.Tipo == "Bloqueada" && e.Detalhe!.StartsWith("PATCH /odata/Clientes") && e.Detalhe.Contains("somente leitura"));
            Assert.Contains(trilha, e => e.Tipo == "Bloqueada" && e.Detalhe!.Contains("área restrita"));
        }
        finally { await LimparAsync(admin); }
    }

    [Fact]
    public async Task Leitura_e_escrita_altera_e_a_auditoria_mostra_quem_foi()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await LimparAsync(admin);
        await LiberarAsync(admin, "LeituraEscrita", 1);
        try
        {
            var (suporte, _) = await SessaoAsync();
            using var _ = suporte;
            var observacao = Unico("Ajustado pelo suporte");
            await EsperarAsync(await PatchAsync(suporte, $"/odata/Clientes({C.ClienteA})", new { Observacoes = observacao }), HttpStatusCode.OK);
            Assert.Equal(observacao, await Api.NoBancoAsync(C.EmpresaA, db => db.Clientes.Where(c => c.Id == C.ClienteA).Select(c => c.Observacoes).SingleAsync()));
            var autor = await Api.NoBancoAsync(C.EmpresaA, db => db.RegistrosAlteracao.AsNoTracking()
                .Where(r => r.Usuario.StartsWith("Suporte: ")).OrderByDescending(r => r.Id).Select(r => r.Usuario).FirstOrDefaultAsync());
            Assert.Equal("Suporte: Sueli Suporte", autor);
            // Mesmo com escrita, a gestão das liberações e do MFA continua fora do alcance.
            await EsperarAsync(await suporte.PutAsJsonAsync("/api/suporte/politica", new { politica = "Permitir" }), HttpStatusCode.Forbidden);
            await EsperarAsync(await suporte.GetAsync("/api/mfa/status"), HttpStatusCode.Forbidden);
        }
        finally { await LimparAsync(admin); }
    }

    [Fact]
    public async Task Revogar_encerra_a_sessao_na_hora_e_expirar_tambem()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await LimparAsync(admin);
        var liberacao = await LiberarAsync(admin, "SomenteLeitura");
        try
        {
            var (suporte, _) = await SessaoAsync();
            using var _ = suporte;
            await EsperarAsync(await suporte.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);
            var revogada = await admin.PostAsync($"/api/suporte/liberacoes/{liberacao}/revogar", null);
            await EsperarAsync(revogada, HttpStatusCode.OK);
            Assert.Equal("Revogada", Prop(await LerJsonAsync(revogada), "situacao").GetString());
            var encerrada = await suporte.GetAsync("/odata/Clientes?$top=1");
            await EsperarAsync(encerrada, HttpStatusCode.Unauthorized);
            Assert.Equal("suporte_encerrado", Prop(await LerJsonAsync(encerrada), "codigo").GetString());
            await EsperarAsync(await EntrarAsync(), HttpStatusCode.Forbidden); // sem nova liberação, não volta a entrar
            Assert.Contains(await EventosAsync(admin, liberacao), e => e.Tipo == "Revogada");

            // Expiração: o prazo vence com o token ainda válido.
            var segunda = await LiberarAsync(admin, "SomenteLeitura", 1);
            var (suporte2, _) = await SessaoAsync();
            using var _2 = suporte2;
            await EsperarAsync(await suporte2.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);
            await Api.NoBancoAsync(C.EmpresaA, async db =>
            {
                (await db.LiberacoesSuporte.SingleAsync(l => l.Id == segunda)).ExpiraEm = DateTime.UtcNow.AddMinutes(-1);
                await db.SaveChangesAsync();
            });
            await EsperarAsync(await suporte2.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.Unauthorized);
            var lista = await ListaAsync(admin, "/api/suporte/liberacoes");
            Assert.Equal("Expirada", lista.Single(l => Prop(l, "id").GetInt64() == segunda).GetProperty("situacao").GetString());
        }
        finally { await LimparAsync(admin); }
    }

    [Fact]
    public async Task Liberacao_exige_administrador_motivo_prazo_valido_e_nao_se_sobrepoe()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        await LimparAsync(admin);
        try
        {
            await EsperarAsync(await ana.PostAsJsonAsync("/api/suporte/liberacoes", new { horas = 2, motivo = "Preciso de ajuda", modo = "SomenteLeitura" }), HttpStatusCode.Forbidden);
            await EsperarAsync(await admin.PostAsJsonAsync("/api/suporte/liberacoes", new { horas = 2, motivo = "", modo = "SomenteLeitura" }), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await admin.PostAsJsonAsync("/api/suporte/liberacoes", new { horas = 0, motivo = "Motivo válido", modo = "SomenteLeitura" }), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await admin.PostAsJsonAsync("/api/suporte/liberacoes", new { horas = 100, motivo = "Motivo válido", modo = "SomenteLeitura" }), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await admin.PostAsJsonAsync("/api/suporte/liberacoes", new { horas = 2, motivo = "Motivo válido", modo = "Tudo" }), HttpStatusCode.UnprocessableEntity);
            await LiberarAsync(admin, "SomenteLeitura");
            await EsperarAsync(await admin.PostAsJsonAsync("/api/suporte/liberacoes", new { horas = 2, motivo = "Outra liberação", modo = "SomenteLeitura" }), HttpStatusCode.Conflict);
            // Outra empresa não vê nem revoga a liberação desta.
            using var adminB = await Api.ClienteAsync(Cenario.EmailAdminB);
            Assert.Empty(await ListaAsync(adminB, "/api/suporte/liberacoes"));
        }
        finally { await LimparAsync(admin); }
    }

    [Fact]
    public async Task Politica_permitir_libera_somente_leitura_sem_pedido_e_o_padrao_e_pedir()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await LimparAsync(admin);
        try
        {
            Assert.Equal("PedirLiberacao", Prop(await LerJsonAsync(await admin.GetAsync("/api/suporte/politica")), "politica").GetString());
            await EsperarAsync(await admin.PutAsJsonAsync("/api/suporte/politica", new { politica = "Qualquer" }), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await admin.PutAsJsonAsync("/api/suporte/politica", new { politica = "Permitir" }), HttpStatusCode.OK);
            var (suporte, sessao) = await SessaoAsync();
            using var _ = suporte;
            Assert.Equal("SomenteLeitura", Prop(sessao, "modo").GetString());
            await EsperarAsync(await suporte.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);
            await EsperarAsync(await PatchAsync(suporte, $"/odata/Clientes({C.ClienteA})", new { Observacoes = "x" }), HttpStatusCode.Forbidden);
            var liberacao = (await ListaAsync(admin, "/api/suporte/liberacoes")).First(l => Prop(l, "situacao").GetString() == "Vigente");
            Assert.True(Prop(liberacao, "porPolitica").GetBoolean());
        }
        finally { await LimparAsync(admin); }
    }

    [Fact]
    public async Task Token_comum_nao_ganha_poder_de_suporte_e_a_entrada_exige_a_chave_do_servidor()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        // O token do administrador não carrega a claim de suporte: nada de "modo suporte" em /minhas.
        var minhas = await LerJsonAsync(await admin.GetAsync("/api/permissoes/minhas"));
        Assert.Equal(JsonValueKind.Null, Prop(minhas, "suporte").ValueKind);
        // Corpo vazio ou sem nome: recusado (a chave vale, o nome é obrigatório).
        using var anonimo = Api.ClienteAnonimo();
        await EsperarAsync(await anonimo.PostAsJsonAsync("/api/suporte/entrar", new { empresaId = C.EmpresaA, chave = ApiFixture.ChavePlataformaTeste, nome = "" }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await anonimo.PostAsJsonAsync("/api/suporte/entrar", new { empresaId = C.EmpresaA, chave = "", nome = "Alguém" }), HttpStatusCode.Unauthorized);
    }
}
