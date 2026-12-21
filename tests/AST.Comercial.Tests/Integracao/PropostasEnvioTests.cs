using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Propostas, fase P5a: envio por e-mail e WhatsApp, código por envio no link, aberturas e link vencido.</summary>
public class PropostasEnvioTests(ApiFixture api) : TesteApi(api)
{
    private const string Origem = "http://localhost:5173";

    private async Task<long> PropostaAsync(HttpClient admin, string? titulo = null)
    {
        var negocio = await NovoNegocioAsync(C.AdminA);
        var id = IdDe(await CriarAsync(admin, "/odata/Propostas", new
        {
            Titulo = titulo ?? Unico("Proposta enviada"), NegocioId = negocio, ClienteId = C.ClienteA, DataExpiracao = DateTime.UtcNow.AddDays(20).ToString("O"),
        }));
        await CriarAsync(admin, "/odata/Propostas@Produtos", new { PropostaId = id, ProdutoNome = "Licença", Quantidade = 1, PrecoUnitario = 500m });
        return id;
    }

    private Task<Proposta> LerAsync(long id)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Propostas.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Id == id));

    private static Task<HttpResponseMessage> EnviarAsync(HttpClient http, long id, object corpo)
        => http.PostAsJsonAsync($"/odata/Propostas({id})/EnviarEmail", corpo);

    private static string ChaveDoLink(string link) => link.Split("/p/")[1].Split('?')[0];
    private static string TokenDoLink(string link) => link.Split("?e=")[1];

    [Fact]
    public async Task Envia_por_email_com_link_proprio_pdf_e_resposta_para_o_responsavel()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await PropostaAsync(admin);
        var destino = $"{Guid.NewGuid():N}@cliente.teste";

        var resp = await EnviarAsync(admin, id, new
        {
            para = new[] { destino }, copia = new[] { "socio@cliente.teste" }, assunto = "Proposta\r\nBcc: invasor@x.com",
            mensagem = "Olá,\n\nSegue a proposta <b>atualizada</b>.", anexarPdf = false, origem = Origem,
        });
        await EsperarAsync(resp, HttpStatusCode.OK);
        var r = await LerJsonAsync(resp);
        var link = Prop(r, "Link").GetString()!;
        Assert.StartsWith($"{Origem}/p/", link);
        Assert.Equal("Enviado", Prop(r, "Situacao").GetString());

        var m = Api.Emails.Para(destino)!;
        Assert.Equal("Proposta  Bcc: invasor@x.com", m.Assunto); // quebra de linha não vira cabeçalho
        Assert.Equal(["socio@cliente.teste"], m.Copia);
        Assert.Contains(System.Net.WebUtility.HtmlEncode(link), m.Html);
        Assert.Contains("&lt;b&gt;atualizada&lt;/b&gt;", m.Html); // a mensagem entra como texto
        Assert.Equal(Cenario.EmailAdminA, m.ResponderPara);
        Assert.Empty(m.Anexos);

        // Enviar = compartilhar: a proposta fica com link e o envio aparece no histórico.
        var p = await LerAsync(id);
        Assert.True(p.Compartilhada);
        Assert.Equal(p.Chave, ChaveDoLink(link));
        var envios = await LerJsonAsync(await admin.GetAsync($"/odata/Propostas({id})/Envios"));
        var envio = Prop(envios, "Envios").EnumerateArray().Single();
        Assert.Equal(("Email", destino), (Prop(envio, "Canal").GetString(), Prop(envio, "Destinatarios").GetString()));
    }

    [Fact]
    public async Task Email_invalido_ou_sem_destinatario_e_recusado_e_falha_do_servidor_fica_registrada()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await PropostaAsync(admin);
        await EsperarAsync(await EnviarAsync(admin, id, new { para = Array.Empty<string>(), assunto = "A", origem = Origem }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await EnviarAsync(admin, id, new { para = new[] { "nao-e-email" }, assunto = "A", origem = Origem }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await EnviarAsync(admin, id, new { para = new[] { "a@b.com" }, assunto = "", origem = Origem }), HttpStatusCode.UnprocessableEntity);
        var muitos = Enumerable.Range(0, 11).Select(i => $"p{i}@cliente.teste").ToArray();
        await EsperarAsync(await EnviarAsync(admin, id, new { para = muitos, assunto = "A", origem = Origem }), HttpStatusCode.UnprocessableEntity);

        var falha = await EnviarAsync(admin, id, new { para = new[] { "recusa@cliente.teste" }, assunto = "Proposta", origem = Origem });
        Assert.Equal(HttpStatusCode.BadGateway, falha.StatusCode);
        Assert.Contains("550", await falha.Content.ReadAsStringAsync());
        var envios = Prop(await LerJsonAsync(await admin.GetAsync($"/odata/Propostas({id})/Envios")), "Envios").EnumerateArray().ToList();
        Assert.Equal("Falhou", Prop(envios.Single(), "Situacao").GetString());
    }

    [Fact]
    public async Task Reenviar_tenta_de_novo_so_o_email_que_falhou_com_os_mesmos_dados()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await PropostaAsync(admin);
        var ok = await LerJsonAsync(await EnviarAsync(admin, id, new { para = new[] { "chega@cliente.teste" }, assunto = "Proposta", origem = Origem }));
        Assert.Equal(HttpStatusCode.BadGateway, (await EnviarAsync(admin, id, new { para = new[] { "recusa@cliente.teste" }, assunto = "Assunto original", mensagem = "Texto", origem = Origem })).StatusCode);
        var falhou = Prop(await LerJsonAsync(await admin.GetAsync($"/odata/Propostas({id})/Envios")), "Envios").EnumerateArray()
            .Single(e => Prop(e, "Situacao").GetString() == "Falhou");

        var reenvio = await admin.PostAsJsonAsync($"/odata/Propostas({id})/Reenviar", new { envioId = Prop(falhou, "Id").GetInt64(), origem = Origem });
        Assert.Equal(HttpStatusCode.BadGateway, reenvio.StatusCode); // o servidor de teste continua recusando esse endereço
        var envios = Prop(await LerJsonAsync(await admin.GetAsync($"/odata/Propostas({id})/Envios")), "Envios").EnumerateArray().ToList();
        Assert.Equal(3, envios.Count);
        var novo = envios.First(); // mais recente primeiro
        Assert.Equal(("recusa@cliente.teste", "Assunto original"), (Prop(novo, "Destinatarios").GetString(), Prop(novo, "Assunto").GetString()));

        // E-mail que saiu, envio de outra proposta e envio inexistente não são reenviados.
        await EsperarAsync(await admin.PostAsJsonAsync($"/odata/Propostas({id})/Reenviar", new { envioId = Prop(ok, "EnvioId").GetInt64(), origem = Origem }), HttpStatusCode.UnprocessableEntity);
        var outra = await PropostaAsync(admin);
        await EsperarAsync(await admin.PostAsJsonAsync($"/odata/Propostas({outra})/Reenviar", new { envioId = Prop(falhou, "Id").GetInt64(), origem = Origem }), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Whatsapp_monta_o_link_com_o_celular_e_a_mensagem()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await PropostaAsync(admin);
        await EsperarAsync(await admin.PostAsJsonAsync($"/odata/Propostas({id})/RegistrarEnvio",
            new { canal = "WhatsApp", destinatario = "123", origem = Origem }), HttpStatusCode.UnprocessableEntity);

        var resp = await admin.PostAsJsonAsync($"/odata/Propostas({id})/RegistrarEnvio",
            new { canal = "WhatsApp", destinatario = "(11) 98765-4321", mensagem = "Segue a proposta", origem = Origem });
        await EsperarAsync(resp, HttpStatusCode.OK);
        var r = await LerJsonAsync(resp);
        var whatsapp = Prop(r, "WhatsApp").GetString()!;
        Assert.StartsWith("https://wa.me/5511987654321?text=", whatsapp);
        Assert.Contains(Uri.EscapeDataString(Prop(r, "Link").GetString()!), whatsapp);
        Assert.Contains(Uri.EscapeDataString("Segue a proposta"), whatsapp);
    }

    [Fact]
    public async Task Aberturas_contam_por_envio_sem_repetir_a_mesma_visita()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await PropostaAsync(admin);
        var r = await LerJsonAsync(await EnviarAsync(admin, id, new { para = new[] { "abre@cliente.teste" }, assunto = "Proposta", origem = Origem }));
        var link = Prop(r, "Link").GetString()!;
        var (chave, token) = (ChaveDoLink(link), TokenDoLink(link));

        async Task AbrirAsync(string navegador, string? codigo)
        {
            using var anonimo = Api.ClienteAnonimo();
            anonimo.DefaultRequestHeaders.UserAgent.ParseAdd(navegador);
            await EsperarAsync(await anonimo.GetAsync($"/api/publico/propostas/{chave}{(codigo is null ? "" : $"?e={codigo}")}"), HttpStatusCode.OK);
        }
        await AbrirAsync("Navegador-A/1.0", token);
        await AbrirAsync("Navegador-A/1.0", token); // mesma visita: não conta de novo
        await AbrirAsync("Navegador-B/2.0", token);
        await AbrirAsync("Navegador-C/3.0", null);   // link sem código: conta na proposta, não no envio
        await AbrirAsync("Navegador-D/4.0", "codigo-de-outro-envio");

        var envios = await LerJsonAsync(await admin.GetAsync($"/odata/Propostas({id})/Envios"));
        Assert.Equal(4, Prop(envios, "Aberturas").GetInt32());
        var envio = Prop(envios, "Envios").EnumerateArray().Single();
        Assert.Equal(2, Prop(envio, "Aberturas").GetInt32());
        Assert.Equal(JsonValueKind.String, Prop(envio, "PrimeiraAberturaEm").ValueKind);
        Assert.Equal(4, (await LerAsync(id)).AberturasExternas);

        // O contador não muda por PATCH.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({id})", new { AberturasExternas = 0 }), HttpStatusCode.OK);
        Assert.Equal(4, (await LerAsync(id)).AberturasExternas);
    }

    [Fact]
    public async Task Link_vencido_abre_com_aviso_e_nao_aceita_resposta()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await PropostaAsync(admin);
        var r = await LerJsonAsync(await EnviarAsync(admin, id, new { para = new[] { "vence@cliente.teste" }, assunto = "Proposta", origem = Origem }));
        var chave = ChaveDoLink(Prop(r, "Link").GetString()!);
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var p = await db.Propostas.IgnoreQueryFilters().SingleAsync(x => x.Id == id);
            p.DataExpiracao = DateTime.UtcNow.AddDays(-1);
            await db.SaveChangesAsync();
            return true;
        });

        using var anonimo = Api.ClienteAnonimo();
        var publica = await LerJsonAsync(await anonimo.GetAsync($"/api/publico/propostas/{chave}"));
        Assert.True(Prop(publica, "Vencida").GetBoolean());
        Assert.False(Prop(publica, "PodeResponder").GetBoolean());
        var aceite = await anonimo.PostAsJsonAsync($"/api/publico/propostas/{chave}/aceitar", new { nome = "Fulano" });
        Assert.Equal(HttpStatusCode.Forbidden, aceite.StatusCode);
        Assert.Contains("prazo", await aceite.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Revisao_antiga_nao_e_enviada()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await PropostaAsync(admin);
        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({id})/Revisar", null), HttpStatusCode.Created);
        await EsperarAsync(await EnviarAsync(admin, id, new { para = new[] { "a@cliente.teste" }, assunto = "Proposta", origem = Origem }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsJsonAsync($"/odata/Propostas({id})/RegistrarEnvio", new { canal = "Link", origem = Origem }), HttpStatusCode.UnprocessableEntity);
    }
}
