using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AST.Comercial.Domain.Autorizacao;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Assinatura;
using AST.Comercial.Infrastructure.Automacoes;
using AST.Comercial.Infrastructure.Pdf;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Assinatura eletrônica de propostas (paridade 9.3), com provedores falsos (sem internet): configuração sem vazar segredo,
/// envio com o PDF, webhook com HMAC, aceite e recusa pelo mesmo caminho do link, idempotência e download.
/// </summary>
public class AssinaturaEletronicaTests(ApiFixture api) : TesteApi(api)
{
    private const string Token = "token-valido";
    private const string Segredo = "segredo-hmac-123";
    private const string Cripto = "crypt-key-d4sign-456";
    private static bool TemNavegador => GeradorPdf.AcharChromium(new ConfigurationBuilder().Build()) is not null;
    private ProvedorAssinaturaFalso Clicksign => Api.Assinatura.Clicksign;

    private async Task ConfigurarAsync(HttpClient admin, string provedor = "Clicksign", bool habilitado = true, string token = Token)
    {
        var resp = await admin.PutAsJsonAsync("/api/assinatura-eletronica/configuracao", new
        {
            habilitado, provedor, producao = false, token, segredoWebhook = Segredo, chaveSecreta = provedor == "D4Sign" ? Cripto : null,
        });
        await EsperarAsync(resp, HttpStatusCode.OK);
    }

    private async Task<long> PropostaAsync(HttpClient admin)
    {
        var modelo = IdDe(await CriarAsync(admin, "/odata/ModelosDocumento", new { Nome = Unico("Modelo assinatura"), EntidadeAlvo = "Proposta" }));
        await CriarAsync(admin, "/odata/SecoesModelo", new { ModeloDocumentoId = modelo, Nome = "Corpo", Ordem = 1, ConteudoHtml = "<h1>$proposta.Titulo</h1>" });
        var negocio = await NovoNegocioAsync(C.AdminA);
        return IdDe(await CriarAsync(admin, "/odata/Propostas", new
        {
            Titulo = Unico("Proposta p/ assinar"), NegocioId = negocio, ClienteId = C.ClienteA, ModeloDocumentoId = modelo,
            DataExpiracao = DateTime.UtcNow.AddDays(20).ToString("O"),
        }));
    }

    private static object[] DoisSignatarios(string a, string b)
        => [new { nome = "Maria Compradora", email = a, papel = "Contato" }, new { nome = "Responsável da Empresa", email = b, papel = "Responsavel" }];

    private static Task<HttpResponseMessage> EnviarAsync(HttpClient http, long id, object[]? signatarios, string? mensagem = null)
        => http.PostAsJsonAsync($"/odata/Propostas({id})/EnviarAssinatura", new { signatarios, mensagem });

    private async Task<(long Id, string EnvelopeId, string A, string B)> EnviadaAsync(HttpClient admin)
    {
        var id = await PropostaAsync(admin);
        var (a, b) = ($"{Guid.NewGuid():N}@cliente.teste", $"{Guid.NewGuid():N}@empresa.teste");
        await EsperarAsync(await EnviarAsync(admin, id, DoisSignatarios(a, b)), HttpStatusCode.OK);
        return (id, await EnvelopeIdAsync(id), a, b);
    }

    private Task<string> EnvelopeIdAsync(long propostaId)
        => Api.NoBancoAsync(C.EmpresaA, db => db.EnvelopesAssinatura.IgnoreQueryFilters().Where(e => e.PropostaId == propostaId)
            .OrderByDescending(e => e.Id).Select(e => e.EnvelopeIdExterno).FirstAsync());

    private Task<EnvelopeAssinatura> EnvelopeAsync(long propostaId)
        => Api.NoBancoAsync(C.EmpresaA, db => db.EnvelopesAssinatura.IgnoreQueryFilters().AsNoTracking().Include(e => e.Signatarios)
            .Where(e => e.PropostaId == propostaId).OrderByDescending(e => e.Id).FirstAsync());

    private Task<Proposta> LerAsync(long id)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Propostas.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Id == id));

    private static async Task<HttpResponseMessage> WebhookAsync(HttpClient http, string provedor, string envelopeId, string? segredo = Segredo, string? motivo = null)
    {
        var corpo = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { envelope = envelopeId, motivo }));
        var req = new HttpRequestMessage(HttpMethod.Post, $"/api/publico/assinatura/{provedor}") { Content = new ByteArrayContent(corpo) };
        req.Content.Headers.ContentType = new("application/json");
        if (segredo is not null) req.Headers.Add("Content-Hmac", "sha256=" + HmacAssinatura.Hex(segredo, corpo));
        return await http.SendAsync(req);
    }

    /// <summary>Automação ligada ao gatilho: cada evento publicado para a proposta vira uma linha na fila.</summary>
    private async Task AutomacaoAsync(TipoGatilho gatilho)
    {
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            if (await db.Automacoes.AnyAsync(a => a.EntidadeAlvo == EntidadeAlvo.Proposta && a.Gatilho == gatilho && a.Nome == "Teste assinatura")) return;
            db.Automacoes.Add(new Automacao { EmpresaId = C.EmpresaA, Nome = "Teste assinatura", EntidadeAlvo = EntidadeAlvo.Proposta, Gatilho = gatilho, Ativo = true });
            await db.SaveChangesAsync();
        });
    }

    private Task<int> EventosAsync(long propostaId, TipoGatilho gatilho)
        => Api.NoBancoAsync(C.EmpresaA, db => db.FilaAutomacao.IgnoreQueryFilters().CountAsync(f => f.RegistroId == propostaId && f.Gatilho == gatilho));

    // ------------------------------------------------------------------ configuração

    [Fact]
    public async Task Configuracao_guarda_cifrado_nunca_devolve_segredo_e_so_o_administrador_acessa()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var resp = await admin.PutAsJsonAsync("/api/assinatura-eletronica/configuracao",
            new { habilitado = true, provedor = "Clicksign", producao = false, token = Token, segredoWebhook = Segredo });
        var texto = await EsperarAsync(resp, HttpStatusCode.OK);
        var lido = await (await admin.GetAsync("/api/assinatura-eletronica/configuracao")).Content.ReadAsStringAsync();
        foreach (var json in new[] { texto, lido })
        {
            Assert.DoesNotContain(Token, json);
            Assert.DoesNotContain(Segredo, json);
            var raiz = JsonDocument.Parse(json).RootElement;
            Assert.True(raiz.GetProperty("tokenConfigurado").GetBoolean());
            Assert.True(raiz.GetProperty("segredoWebhookConfigurado").GetBoolean());
            Assert.EndsWith("/api/publico/assinatura/clicksign", raiz.GetProperty("urlWebhook").GetString());
        }
        // No banco, só o texto cifrado.
        var c = await Api.NoBancoAsync(C.EmpresaA, db => db.ConfiguracoesAssinatura.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.EmpresaId == C.EmpresaA));
        Assert.False(string.IsNullOrEmpty(c.TokenCifrado));
        Assert.DoesNotContain(Token, c.TokenCifrado);
        Assert.DoesNotContain(Segredo, c.SegredoWebhookCifrado);
        // Salvar sem token mantém o que estava guardado.
        await EsperarAsync(await admin.PutAsJsonAsync("/api/assinatura-eletronica/configuracao", new { habilitado = true, provedor = "Clicksign", producao = true }), HttpStatusCode.OK);
        var depois = await Api.NoBancoAsync(C.EmpresaA, db => db.ConfiguracoesAssinatura.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.EmpresaId == C.EmpresaA));
        Assert.Equal((c.TokenCifrado, true), (depois.TokenCifrado, depois.Producao));
        // Não é entity set do OData.
        Assert.NotEqual(HttpStatusCode.OK, (await admin.GetAsync("/odata/ConfiguracoesAssinatura")).StatusCode);

        using var ana = await ComoAsync(Cenario.EmailAna);
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.GetAsync("/api/assinatura-eletronica/configuracao")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.PutAsJsonAsync("/api/assinatura-eletronica/configuracao", new { habilitado = false, provedor = "Clicksign" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ana.PostAsync("/api/assinatura-eletronica/configuracao/testar", null)).StatusCode);
    }

    [Fact]
    public async Task Configuracao_valida_provedor_e_exige_token_para_ligar_e_testa_a_conexao()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await EsperarAsync(await admin.PutAsJsonAsync("/api/assinatura-eletronica/configuracao", new { habilitado = false, provedor = "Papiro" }), HttpStatusCode.UnprocessableEntity);
        // Trocar de provedor descarta as credenciais do anterior; ligar sem token é recusado.
        await EsperarAsync(await admin.PutAsJsonAsync("/api/assinatura-eletronica/configuracao", new { habilitado = false, provedor = "D4Sign" }), HttpStatusCode.OK);
        await EsperarAsync(await admin.PutAsJsonAsync("/api/assinatura-eletronica/configuracao", new { habilitado = true, provedor = "D4Sign" }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PutAsJsonAsync("/api/assinatura-eletronica/configuracao", new { habilitado = true, provedor = "D4Sign", token = Token }), HttpStatusCode.UnprocessableEntity); // falta a cryptKey

        await ConfigurarAsync(admin, "Clicksign", token: "token-errado");
        var ruim = await admin.PostAsync("/api/assinatura-eletronica/configuracao/testar", null);
        var corpo = await EsperarAsync(ruim, HttpStatusCode.BadGateway);
        Assert.DoesNotContain("token-errado", corpo);
        await ConfigurarAsync(admin, "Clicksign");
        await EsperarAsync(await admin.PostAsync("/api/assinatura-eletronica/configuracao/testar", null), HttpStatusCode.OK);
        // O token que o provedor recebeu é o que foi salvo (decifrado só em memória).
        var antes = Clicksign.Testes;
        await EsperarAsync(await admin.PostAsync("/api/assinatura-eletronica/configuracao/testar", null), HttpStatusCode.OK);
        Assert.Equal(antes + 1, Clicksign.Testes);
    }

    // ------------------------------------------------------------------ envio

    [Fact]
    public async Task Sem_configuracao_o_envio_e_recusado_e_a_proposta_informa_que_nao_ha_assinatura()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await EsperarAsync(await admin.PutAsJsonAsync("/api/assinatura-eletronica/configuracao", new { habilitado = false, provedor = "Clicksign" }), HttpStatusCode.OK);
        var id = await PropostaAsync(admin);
        var estado = await LerJsonAsync(await admin.GetAsync($"/odata/Propostas({id})/Assinatura"));
        Assert.False(Prop(estado, "disponivel").GetBoolean());
        // A tela oferece o responsável da empresa (e o contato, se a proposta tiver um) como signatário.
        Assert.Equal(Cenario.EmailAdminA, Prop(Prop(Prop(estado, "sugestoes"), "responsavel"), "email").GetString());
        Assert.Equal(JsonValueKind.Null, Prop(Prop(estado, "sugestoes"), "contato").ValueKind);
        await EsperarAsync(await EnviarAsync(admin, id, DoisSignatarios("a@cliente.teste", "b@empresa.teste")), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Envio_cria_o_envelope_com_o_pdf_atual_e_os_signatarios_e_guarda_o_vinculo()
    {
        if (!TemNavegador) return;
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await ConfigurarAsync(admin);
        var id = await PropostaAsync(admin);
        var (a, b) = ($"{Guid.NewGuid():N}@Cliente.teste", $"{Guid.NewGuid():N}@empresa.teste");
        var resp = await EnviarAsync(admin, id, [.. DoisSignatarios(a, b), new { nome = "Repetido", email = a.ToUpperInvariant(), papel = "Outro" }], "Favor assinar até sexta.");
        var r = await LerJsonAsync(resp);
        await EsperarAsync(resp, HttpStatusCode.OK);
        Assert.True(Prop(r, "disponivel").GetBoolean());
        var atual = Prop(r, "atual");
        Assert.Equal("Aguardando", Prop(atual, "status").GetString());
        Assert.Equal("Clicksign", Prop(atual, "provedor").GetString());
        var sigs = Prop(atual, "signatarios").EnumerateArray().ToList();
        Assert.Equal(2, sigs.Count); // o e-mail repetido (outra caixa) não duplica
        Assert.All(sigs, s => Assert.Equal("Aguardando", Prop(s, "status").GetString()));
        Assert.Equal(["Contato", "Responsavel"], sigs.Select(s => Prop(s, "papel").GetString()));

        var envelopeId = await EnvelopeIdAsync(id);
        var falso = Clicksign.Envelopes[envelopeId];
        Assert.Equal("%PDF", Encoding.ASCII.GetString(falso.Pedido.Pdf, 0, 4));
        Assert.False(falso.Credenciais.Producao);
        Assert.Equal(Token, falso.Credenciais.Token);
        Assert.Equal([a.ToLowerInvariant(), b], falso.Pedido.Signatarios.Select(s => s.Email));
        Assert.Equal("Favor assinar até sexta.", falso.Pedido.Mensagem);
        Assert.StartsWith("PRO-", falso.Pedido.Nome);
        Assert.EndsWith(".pdf", falso.Pedido.NomeArquivo);
        var env = await EnvelopeAsync(id);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(falso.Pedido.Pdf)).ToLowerInvariant(), env.DocumentoHash);
        // Não abre o link público: o cliente assina só pelo provedor.
        var p = await LerAsync(id);
        Assert.False(p.Compartilhada);
        Assert.Equal(StatusRespostaProposta.Aguardando, p.StatusResposta);
        // Já há um envio em andamento.
        await EsperarAsync(await EnviarAsync(admin, id, DoisSignatarios(a, b)), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Envio_recusa_signatario_invalido_e_falha_do_provedor_nao_deixa_vinculo()
    {
        if (!TemNavegador) return;
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await ConfigurarAsync(admin);
        var id = await PropostaAsync(admin);
        await EsperarAsync(await EnviarAsync(admin, id, null), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await EnviarAsync(admin, id, [new { nome = "X", email = "isso-nao-e-email" }]), HttpStatusCode.UnprocessableEntity);
        Clicksign.Falha = "A Clicksign recusou a requisição (422): documento inválido.";
        try
        {
            var corpo = await EsperarAsync(await EnviarAsync(admin, id, DoisSignatarios("a@cliente.teste", "b@empresa.teste")), HttpStatusCode.BadGateway);
            Assert.Contains("documento inválido", corpo);
        }
        finally { Clicksign.Falha = null; }
        Assert.Equal(0, await Api.NoBancoAsync(C.EmpresaA, db => db.EnvelopesAssinatura.IgnoreQueryFilters().CountAsync(e => e.PropostaId == id)));
    }

    [Fact]
    public async Task Proposta_ja_respondida_nao_vai_para_assinatura()
    {
        if (!TemNavegador) return;
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await ConfigurarAsync(admin);
        var id = await PropostaAsync(admin);
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            (await db.Propostas.IgnoreQueryFilters().SingleAsync(p => p.Id == id)).StatusResposta = StatusRespostaProposta.Aceita;
            await db.SaveChangesAsync();
        });
        await EsperarAsync(await EnviarAsync(admin, id, DoisSignatarios("a@cliente.teste", "b@empresa.teste")), HttpStatusCode.UnprocessableEntity);
    }

    // ------------------------------------------------------------------ webhook

    [Fact]
    public async Task Webhook_com_assinatura_invalida_ou_ausente_e_recusado_sem_consultar_o_provedor()
    {
        if (!TemNavegador) return;
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await ConfigurarAsync(admin);
        var (id, envelopeId, a, _) = await EnviadaAsync(admin);
        Clicksign.Assinar(envelopeId, a);
        Clicksign.Concluir(envelopeId);
        using var anonimo = Api.ClienteAnonimo();
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebhookAsync(anonimo, "clicksign", envelopeId, segredo: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebhookAsync(anonimo, "clicksign", envelopeId, segredo: "outro-segredo")).StatusCode);
        // Sem o segredo configurado a verificação falha de qualquer jeito.
        Assert.Equal(0, Clicksign.Envelopes[envelopeId].Consultas);
        Assert.Equal(StatusEnvelopeAssinatura.Aguardando, (await EnvelopeAsync(id)).Status);
        Assert.Equal(StatusRespostaProposta.Aguardando, (await LerAsync(id)).StatusResposta);
        // Provedor desconhecido, corpo ilegível e envelope que não é nosso.
        Assert.Equal(HttpStatusCode.NotFound, (await WebhookAsync(anonimo, "papiro", envelopeId)).StatusCode);
        var lixo = new HttpRequestMessage(HttpMethod.Post, "/api/publico/assinatura/clicksign") { Content = new StringContent("não é json") };
        Assert.Equal(HttpStatusCode.BadRequest, (await anonimo.SendAsync(lixo)).StatusCode);
        var desconhecido = await WebhookAsync(anonimo, "clicksign", "env-que-nao-existe");
        Assert.Equal(HttpStatusCode.OK, desconhecido.StatusCode);
        Assert.Contains("ignorado", await desconhecido.Content.ReadAsStringAsync());
        // O segredo é por empresa: o da empresa certa vale.
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(anonimo, "clicksign", envelopeId)).StatusCode);
        Assert.Equal(StatusEnvelopeAssinatura.Concluido, (await EnvelopeAsync(id)).Status);
    }

    [Fact]
    public async Task Todos_assinaram_aceita_a_proposta_guarda_o_pdf_assinado_e_dispara_o_evento()
    {
        if (!TemNavegador) return;
        await AutomacaoAsync(TipoGatilho.PropostaAprovada);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await ConfigurarAsync(admin);
        var (id, envelopeId, a, b) = await EnviadaAsync(admin);
        using var anonimo = Api.ClienteAnonimo();

        // Só uma pessoa assinou: o status por signatário muda, a proposta continua aguardando.
        Clicksign.Assinar(envelopeId, a);
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(anonimo, "clicksign", envelopeId)).StatusCode);
        var parcial = Prop(await LerJsonAsync(await admin.GetAsync($"/odata/Propostas({id})/Assinatura")), "atual");
        Assert.Equal("Aguardando", Prop(parcial, "status").GetString());
        Assert.Equal(["Assinado", "Aguardando"], Prop(parcial, "signatarios").EnumerateArray().Select(s => Prop(s, "status").GetString()));
        Assert.Equal(StatusRespostaProposta.Aguardando, (await LerAsync(id)).StatusResposta);
        Assert.Equal(0, await EventosAsync(id, TipoGatilho.PropostaAprovada));

        Clicksign.Concluir(envelopeId);
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(anonimo, "clicksign", envelopeId)).StatusCode);
        var p = await LerAsync(id);
        Assert.Equal(StatusRespostaProposta.Aceita, p.StatusResposta);
        Assert.Equal(StatusAprovacaoProposta.Aprovada, p.StatusAprovacao);
        Assert.NotNull(p.RespondidaEm);
        Assert.Contains("Maria Compradora", p.RespondidaPorNome);
        Assert.Equal(a, p.RespondidaPorEmail);
        Assert.Equal("Assinatura eletrônica (Clicksign)", p.RespondidaIp);
        var env = await EnvelopeAsync(id);
        Assert.Equal(env.DocumentoHash, p.AceiteDocumentoHash);
        Assert.Equal(StatusEnvelopeAssinatura.Concluido, env.Status);
        Assert.All(env.Signatarios, s => Assert.Equal(StatusSignatario.Assinado, s.Status));
        Assert.Equal(1, await EventosAsync(id, TipoGatilho.PropostaAprovada));

        // O PDF assinado ficou guardado e é o que o provedor entregou.
        Assert.NotNull(env.PdfAssinadoChave);
        var guardado = await Api.NoEscopoAsync(async sp =>
        {
            await using var s = (await sp.GetRequiredService<Infrastructure.Arquivos.IArmazenamentoArquivos>().AbrirAsync(env.PdfAssinadoChave!))!;
            using var ms = new MemoryStream();
            await s.CopyToAsync(ms);
            return ms.ToArray();
        });
        Assert.Contains("%ASSINADO-PELO-FALSO", Encoding.ASCII.GetString(guardado));
        Assert.Equal(Clicksign.Envelopes[envelopeId].Pedido.Pdf.Length + "\n%ASSINADO-PELO-FALSO\n".Length, guardado.Length);
        // A proposta aceita aparece como aceita para a equipe (o histórico de alterações registra a mudança).
        var pagina = await LerJsonAsync(await admin.GetAsync($"/odata/Propostas({id})?$select=StatusResposta"));
        Assert.Equal("Aceita", Prop(pagina, "StatusResposta").GetString());
    }

    [Fact]
    public async Task Recusa_no_provedor_recusa_a_proposta_com_o_motivo()
    {
        if (!TemNavegador) return;
        await AutomacaoAsync(TipoGatilho.StatusMudou);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await ConfigurarAsync(admin);
        var (id, envelopeId, a, _) = await EnviadaAsync(admin);
        var falso = Clicksign.Envelopes[envelopeId];
        Clicksign.Assinar(envelopeId, a, StatusSignatario.Recusado);
        falso.Status = StatusEnvelopeAssinatura.Recusado;
        using var anonimo = Api.ClienteAnonimo();
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(anonimo, "clicksign", envelopeId, motivo: "Valor acima do orçamento")).StatusCode);
        var p = await LerAsync(id);
        Assert.Equal(StatusRespostaProposta.Recusada, p.StatusResposta);
        Assert.Contains("Valor acima do orçamento", p.MotivoRecusa);
        Assert.Equal(StatusAprovacaoProposta.Rejeitada, p.StatusAprovacao);
        var env = await EnvelopeAsync(id);
        Assert.Equal(StatusEnvelopeAssinatura.Recusado, env.Status);
        Assert.Equal("Valor acima do orçamento", env.MotivoRecusa);
        Assert.Equal([StatusSignatario.Recusado, StatusSignatario.Cancelado], env.Signatarios.OrderBy(s => s.Id).Select(s => s.Status));
        Assert.Equal(1, await EventosAsync(id, TipoGatilho.StatusMudou));
        Assert.Null(env.PdfAssinadoChave);
        // Sem PDF assinado, o download não existe.
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/odata/Propostas({id})/AssinaturaPdf")).StatusCode);
    }

    [Fact]
    public async Task Aviso_repetido_ou_simultaneo_e_a_consulta_periodica_aplicam_uma_vez_so()
    {
        if (!TemNavegador) return;
        await AutomacaoAsync(TipoGatilho.PropostaAprovada);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await ConfigurarAsync(admin);
        var (id, envelopeId, _, _) = await EnviadaAsync(admin);
        Clicksign.Concluir(envelopeId);
        using var anonimo = Api.ClienteAnonimo();
        var respostas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => WebhookAsync(anonimo, "clicksign", envelopeId)));
        Assert.All(respostas, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        var primeiro = await LerAsync(id);
        Assert.Equal(StatusRespostaProposta.Aceita, primeiro.StatusResposta);
        Assert.Equal(1, await EventosAsync(id, TipoGatilho.PropostaAprovada));

        // Mais um aviso e a consulta periódica: nada muda nem é baixado de novo.
        var downloads = Clicksign.Envelopes[envelopeId].Downloads;
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(anonimo, "clicksign", envelopeId)).StatusCode);
        var consultas = Clicksign.Envelopes[envelopeId].Consultas;
        await Api.NoEscopoAsync(sp => SincronizacaoAssinaturas.ExecutarAsync(sp.GetRequiredService<IServiceScopeFactory>(), NullLogger.Instance, CancellationToken.None));
        Assert.Equal(consultas, Clicksign.Envelopes[envelopeId].Consultas); // concluído: nem é consultado de novo
        var depois = await LerAsync(id);
        Assert.Equal(primeiro.RespondidaEm, depois.RespondidaEm);
        Assert.Equal(downloads, Clicksign.Envelopes[envelopeId].Downloads);
        Assert.Equal(1, await EventosAsync(id, TipoGatilho.PropostaAprovada));
        Assert.Equal(1, await Api.NoBancoAsync(C.EmpresaA, db => db.EnvelopesAssinatura.IgnoreQueryFilters().CountAsync(e => e.PropostaId == id && e.PdfAssinadoChave != null)));
    }

    [Fact]
    public async Task Consulta_periodica_de_reserva_conclui_sem_webhook_e_nao_repete()
    {
        if (!TemNavegador) return;
        await AutomacaoAsync(TipoGatilho.PropostaAprovada);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await ConfigurarAsync(admin);
        var (id, envelopeId, a, _) = await EnviadaAsync(admin);
        var fabrica = await Api.NoEscopoAsync(sp => Task.FromResult(sp.GetRequiredService<IServiceScopeFactory>()));

        // Ainda faltam assinaturas: a consulta atualiza o status e não conclui.
        Clicksign.Assinar(envelopeId, a);
        await SincronizacaoAssinaturas.ExecutarAsync(fabrica, NullLogger.Instance, CancellationToken.None);
        Assert.Equal(StatusSignatario.Assinado, (await EnvelopeAsync(id)).Signatarios.Single(s => s.Email == a).Status);
        Assert.Equal(StatusRespostaProposta.Aguardando, (await LerAsync(id)).StatusResposta);

        Clicksign.Concluir(envelopeId);
        Assert.True(await SincronizacaoAssinaturas.ExecutarAsync(fabrica, NullLogger.Instance, CancellationToken.None) >= 1);
        Assert.Equal(StatusRespostaProposta.Aceita, (await LerAsync(id)).StatusResposta);
        Assert.Equal(1, await EventosAsync(id, TipoGatilho.PropostaAprovada));
        var consultas = Clicksign.Envelopes[envelopeId].Consultas;
        await SincronizacaoAssinaturas.ExecutarAsync(fabrica, NullLogger.Instance, CancellationToken.None);
        Assert.Equal(consultas, Clicksign.Envelopes[envelopeId].Consultas); // concluído não é consultado de novo
        Assert.Equal(1, await EventosAsync(id, TipoGatilho.PropostaAprovada));
    }

    [Fact]
    public async Task Provedor_fora_do_ar_na_consulta_periodica_nao_derruba_nem_muda_nada()
    {
        if (!TemNavegador) return;
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await ConfigurarAsync(admin);
        var (id, envelopeId, _, _) = await EnviadaAsync(admin);
        Clicksign.Concluir(envelopeId);
        var fabrica = await Api.NoEscopoAsync(sp => Task.FromResult(sp.GetRequiredService<IServiceScopeFactory>()));
        Clicksign.Falha = "A Clicksign demorou demais para responder. Tente de novo.";
        try { await SincronizacaoAssinaturas.ExecutarAsync(fabrica, NullLogger.Instance, CancellationToken.None); }
        finally { Clicksign.Falha = null; }
        Assert.Equal(StatusEnvelopeAssinatura.Aguardando, (await EnvelopeAsync(id)).Status);
        await SincronizacaoAssinaturas.ExecutarAsync(fabrica, NullLogger.Instance, CancellationToken.None);
        Assert.Equal(StatusRespostaProposta.Aceita, (await LerAsync(id)).StatusResposta);
    }

    [Fact]
    public async Task Proposta_ja_aceita_pelo_link_nao_e_aceita_de_novo_mas_o_envelope_conclui_com_o_pdf()
    {
        if (!TemNavegador) return;
        await AutomacaoAsync(TipoGatilho.PropostaAprovada);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await ConfigurarAsync(admin);
        var (id, envelopeId, _, _) = await EnviadaAsync(admin);
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var p = await db.Propostas.IgnoreQueryFilters().SingleAsync(x => x.Id == id);
            (p.StatusResposta, p.RespondidaPorNome, p.RespondidaEm) = (StatusRespostaProposta.Aceita, "Aceite pelo link", DateTime.UtcNow.AddMinutes(-5));
            await db.SaveChangesAsync();
        });
        Clicksign.Concluir(envelopeId);
        using var anonimo = Api.ClienteAnonimo();
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(anonimo, "clicksign", envelopeId)).StatusCode);
        Assert.Equal("Aceite pelo link", (await LerAsync(id)).RespondidaPorNome);
        Assert.Equal(0, await EventosAsync(id, TipoGatilho.PropostaAprovada));
        Assert.NotNull((await EnvelopeAsync(id)).PdfAssinadoChave);
    }

    // ------------------------------------------------------------------ cancelar

    [Fact]
    public async Task Cancelar_envio_cancela_no_provedor_marca_os_signatarios_e_permite_enviar_de_novo()
    {
        if (!TemNavegador) return;
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await ConfigurarAsync(admin);
        var (id, envelopeId, a, b) = await EnviadaAsync(admin);
        var resp = await admin.PostAsync($"/odata/Propostas({id})/CancelarAssinatura", null);
        var r = await LerJsonAsync(resp);
        await EsperarAsync(resp, HttpStatusCode.OK);
        Assert.True(Clicksign.Envelopes[envelopeId].Cancelado);
        Assert.Equal("Cancelado", Prop(Prop(r, "atual"), "status").GetString());
        Assert.All(Prop(Prop(r, "atual"), "signatarios").EnumerateArray(), s => Assert.Equal("Cancelado", Prop(s, "status").GetString()));
        Assert.Equal(StatusRespostaProposta.Aguardando, (await LerAsync(id)).StatusResposta);
        // Sem envio em andamento não há o que cancelar; e um novo envio é permitido.
        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({id})/CancelarAssinatura", null), HttpStatusCode.UnprocessableEntity);
        var novo = await LerJsonAsync(await EnviarAsync(admin, id, DoisSignatarios(a, b)));
        Assert.Equal("Aguardando", Prop(Prop(novo, "atual"), "status").GetString());
        Assert.Single(Prop(novo, "anteriores").EnumerateArray());
    }

    // ------------------------------------------------------------------ download

    private async Task<string> UsuarioSemVerPropostaAsync()
    {
        var email = $"{Guid.NewGuid():N}@semproposta.teste";
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var origem = await db.PerfisAcesso.SingleAsync(p => p.Id == C.PerfilVendedor);
            var perfil = new PerfilAcesso { EmpresaId = C.EmpresaA, Nome = Unico("Sem propostas"), Base = origem.Base, Ordem = 10 };
            db.PerfisAcesso.Add(perfil);
            await db.SaveChangesAsync();
            foreach (var o in await db.PermissoesPerfil.AsNoTracking().Where(p => p.PerfilAcessoId == origem.Id).ToListAsync())
                db.PermissoesPerfil.Add(new PermissaoPerfil
                {
                    EmpresaId = C.EmpresaA, Perfil = origem.Base, PerfilAcessoId = perfil.Id, Entidade = o.Entidade,
                    PodeVer = o.Entidade != CatalogoEntidades.Proposta && o.PodeVer, PodeCriar = o.PodeCriar, PodeEditar = o.PodeEditar, PodeExcluir = o.PodeExcluir,
                    Escopo = o.Escopo, EscopoEditar = o.EscopoEditar, EscopoExcluir = o.EscopoExcluir,
                });
            db.Usuarios.Add(new Usuario
            {
                EmpresaId = C.EmpresaA, Nome = "Sem propostas", Email = email, SenhaHash = BCrypt.Net.BCrypt.HashPassword(ApiFixture.SenhaPadrao),
                Tipo = TipoUsuario.Normal, Perfil = origem.Base, PerfilAcessoId = perfil.Id, EmailConfirmado = true, Ativo = true,
            });
            await db.SaveChangesAsync();
        });
        return email;
    }

    [Fact]
    public async Task Download_do_pdf_assinado_exige_a_permissao_de_ver_a_proposta_e_respeita_a_empresa()
    {
        if (!TemNavegador) return;
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await ConfigurarAsync(admin);
        var (id, envelopeId, _, _) = await EnviadaAsync(admin);
        // Antes de todos assinarem não há PDF assinado.
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/odata/Propostas({id})/AssinaturaPdf")).StatusCode);
        Clicksign.Concluir(envelopeId);
        using var anonimo = Api.ClienteAnonimo();
        await EsperarAsync(await WebhookAsync(anonimo, "clicksign", envelopeId), HttpStatusCode.OK);

        var resp = await admin.GetAsync($"/odata/Propostas({id})/AssinaturaPdf");
        await EsperarAsync(resp, HttpStatusCode.OK);
        Assert.Equal("application/pdf", resp.Content.Headers.ContentType?.MediaType);
        var bytes = await resp.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
        Assert.Contains("%ASSINADO-PELO-FALSO", Encoding.ASCII.GetString(bytes));
        var nome = resp.Content.Headers.ContentDisposition?.FileNameStar ?? resp.Content.Headers.ContentDisposition?.FileName;
        Assert.Contains("(assinada).pdf", nome);

        using var ana = await ComoAsync(Cenario.EmailAna); // vendedor: vê propostas
        Assert.Equal(HttpStatusCode.OK, (await ana.GetAsync($"/odata/Propostas({id})/AssinaturaPdf")).StatusCode);
        using var semPermissao = await ComoAsync(await UsuarioSemVerPropostaAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await semPermissao.GetAsync($"/odata/Propostas({id})/AssinaturaPdf")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await semPermissao.GetAsync($"/odata/Propostas({id})/Assinatura")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await semPermissao.PostAsync($"/odata/Propostas({id})/CancelarAssinatura", null)).StatusCode);
        using var outraEmpresa = await ComoAsync(Cenario.EmailAdminB);
        Assert.Equal(HttpStatusCode.NotFound, (await outraEmpresa.GetAsync($"/odata/Propostas({id})/AssinaturaPdf")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await outraEmpresa.GetAsync($"/odata/Propostas({id})/Assinatura")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonimo.GetAsync($"/odata/Propostas({id})/AssinaturaPdf")).StatusCode);
    }

    [Fact]
    public async Task Atualizar_consulta_o_provedor_na_hora()
    {
        if (!TemNavegador) return;
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await ConfigurarAsync(admin);
        var (id, envelopeId, a, _) = await EnviadaAsync(admin);
        Clicksign.Assinar(envelopeId, a);
        var r = await LerJsonAsync(await admin.PostAsync($"/odata/Propostas({id})/AtualizarAssinatura", null));
        Assert.Equal("Assinado", Prop(Prop(Prop(r, "atual"), "signatarios")[0], "status").GetString());
    }

    [Fact]
    public async Task Provedor_trocado_depois_do_envio_nao_confunde_credenciais()
    {
        if (!TemNavegador) return;
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await ConfigurarAsync(admin);
        var (id, envelopeId, _, _) = await EnviadaAsync(admin);
        await ConfigurarAsync(admin, "D4Sign");
        Clicksign.Concluir(envelopeId);
        // O envelope é da Clicksign e a configuração agora é da D4Sign: a consulta recusa, sem mexer em nada.
        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({id})/AtualizarAssinatura", null), HttpStatusCode.BadGateway);
        Assert.Equal(StatusEnvelopeAssinatura.Aguardando, (await EnvelopeAsync(id)).Status);
        // Arruma o cenário: volta ao provedor do envio e o cancela, para não sobrar pendência para a consulta periódica de outros testes.
        await ConfigurarAsync(admin);
        Clicksign.Envelopes[envelopeId].Status = StatusEnvelopeAssinatura.Aguardando;
        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({id})/CancelarAssinatura", null), HttpStatusCode.OK);
    }
}
