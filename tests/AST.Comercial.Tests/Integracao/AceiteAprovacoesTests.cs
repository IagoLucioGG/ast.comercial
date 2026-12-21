using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Email;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Roteiro de aceite (PRO-xx), lacunas de aprovações: regra de alerta, aprovador por perfil, administrador fora da
/// alçada, grupos E/OU e ordem das regras, desativar e excluir regra, aviso a quem pediu, validações do cadastro,
/// reabertura da proposta aprovada e bloqueio de envio por e-mail. Cada teste filtra pelo próprio cliente.
/// </summary>
public class AceiteAprovacoesTests(ApiFixture api) : TesteApi(api)
{
    private sealed record Filtro(string Campo, string Operador, string? Valor, int Grupo = 0);

    private static async Task<long> NovoClienteAsync(HttpClient admin)
        => IdDe(await CriarAsync(admin, "/odata/Clientes", new { Nome = Unico("Cliente aceite aprovação") }));

    private static async Task<long> FluxoAsync(HttpClient admin, string entidade, string tipo, IEnumerable<Filtro> filtros,
        object[][] niveis, int ordem = 0, string? mensagem = "Fale com a diretoria.", bool notificarSolicitante = false)
    {
        var resp = await admin.PostAsJsonAsync("/api/fluxos-aprovacao", new
        {
            nome = Unico("Regra aceite"), entidade, tipo, mensagem, ordem, ativo = true,
            notificarAprovadores = notificarSolicitante, notificarSolicitante,
            filtros = filtros.Select(f => new { grupo = f.Grupo, campoReferencia = f.Campo, operador = f.Operador, valor = f.Valor }),
            niveis = niveis.Select((n, i) => new { descricao = $"Nível {i + 1}", aprovadores = n }),
        });
        await EsperarAsync(resp, HttpStatusCode.Created);
        return (await LerJsonAsync(resp)).GetProperty("id").GetInt64();
    }

    private static object[] Usuarios(params long[] ids) => ids.Select(i => (object)new { usuarioId = i }).ToArray();

    private static Task DesativarAsync(HttpClient admin, long fluxo) => admin.DeleteAsync($"/odata/FluxosAprovacao({fluxo})");

    private static async Task<List<JsonElement>> ListaAsync2(HttpClient http, string rota)
    {
        var resp = await http.GetAsync(rota);
        await EsperarAsync(resp, HttpStatusCode.OK);
        return (await LerJsonAsync(resp)).EnumerateArray().ToList();
    }

    private static async Task<long> SolicitacaoDoRegistroAsync(HttpClient http, string rota, long registro)
        => (await ListaAsync2(http, rota)).Single(s => s.GetProperty("registroId").GetInt64() == registro).GetProperty("id").GetInt64();

    private static Task<HttpResponseMessage> DecidirAsync(HttpClient http, long solicitacao, bool aprovar, string? comentario = null)
        => http.PostAsJsonAsync($"/api/aprovacoes/{solicitacao}/{(aprovar ? "aprovar" : "rejeitar")}", new { comentario });

    private async Task<string[]> PendenciasAsync(HttpClient http, long negocio)
    {
        var resp = await http.GetAsync($"/odata/Negocios({negocio})/PendenciasGanho");
        await EsperarAsync(resp, HttpStatusCode.OK);
        return (await LerJsonAsync(resp)).EnumerateObject().First().Value.EnumerateArray().Select(e => e.GetString()!).ToArray();
    }

    private Task<long> NegocioAsync(long cliente, decimal valor = 5000m)
        => NovoNegocioAsync(C.Ana, valor: valor, ajuste: n => n.ClienteId = cliente);

    private MensagemEmail? Enviada(string para, string trechoDoAssunto)
        => Api.Emails.Mensagens.LastOrDefault(m => m.Para.Contains(para, StringComparer.OrdinalIgnoreCase) && m.Assunto.Contains(trechoDoAssunto));

    // ---------------- Regras ----------------

    [Fact]
    public async Task Regra_de_alerta_nunca_gera_solicitacao_e_nao_exige_nivel()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var cliente = await NovoClienteAsync(admin);
        var alerta = await FluxoAsync(admin, "Negocio", "Alerta", [new("ClienteId", "Igual", cliente.ToString())], []);
        try
        {
            var negocio = await NegocioAsync(cliente);
            Assert.DoesNotContain(await PendenciasAsync(ana, negocio), p => p.Contains("aprovação"));
            var resp = await ana.PostAsJsonAsync($"/odata/Negocios({negocio})/SolicitarAprovacao", new { });
            var corpo = await EsperarAsync(resp, HttpStatusCode.UnprocessableEntity);
            Assert.Contains("Nenhuma regra de aprovação ativa", corpo);
            Assert.Null((await LerNegocioAsync(negocio)).StatusAprovacao);
            await EsperarAsync(await ana.PostAsync($"/odata/Negocios({negocio})/Ganhar", null), HttpStatusCode.NoContent);
        }
        finally { await DesativarAsync(admin, alerta); }
    }

    [Fact]
    public async Task Aprovador_por_perfil_decide_e_administrador_decide_fora_da_alcada()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var gil = await ComoAsync(Cenario.EmailGil); // perfil Gerente
        using var caio = await ComoAsync(Cenario.EmailCaio);
        var cliente = await NovoClienteAsync(admin);
        var porPerfil = await FluxoAsync(admin, "Negocio", "ControleAlcada", [new("ClienteId", "Igual", cliente.ToString())],
            [[new { perfil = "Gerente" }]]);
        try
        {
            var n1 = await NegocioAsync(cliente);
            await EsperarAsync(await ana.PostAsJsonAsync($"/odata/Negocios({n1})/SolicitarAprovacao", new { }), HttpStatusCode.OK);
            var sol = await SolicitacaoDoRegistroAsync(gil, "/api/aprovacoes/minhas", n1);
            Assert.DoesNotContain(await ListaAsync2(caio, "/api/aprovacoes/minhas"), s => s.GetProperty("registroId").GetInt64() == n1);
            var proibido = await EsperarAsync(await DecidirAsync(caio, sol, true), HttpStatusCode.Forbidden);
            Assert.Contains("não é aprovador", proibido);
            await EsperarAsync(await DecidirAsync(gil, sol, true, "Pelo perfil"), HttpStatusCode.OK);
            Assert.Equal(StatusAprovacaoProposta.Aprovada, (await LerNegocioAsync(n1)).StatusAprovacao);
            // Decisão concluída não se repete.
            var repetida = await EsperarAsync(await DecidirAsync(gil, sol, true), HttpStatusCode.UnprocessableEntity);
            Assert.Contains("já foi concluída", repetida);
        }
        finally { await DesativarAsync(admin, porPerfil); }

        var soBruno = await FluxoAsync(admin, "Negocio", "ControleAlcada", [new("ClienteId", "Igual", cliente.ToString())], [Usuarios(C.Bruno)]);
        try
        {
            var n2 = await NegocioAsync(cliente);
            await EsperarAsync(await ana.PostAsJsonAsync($"/odata/Negocios({n2})/SolicitarAprovacao", new { }), HttpStatusCode.OK);
            var sol = await SolicitacaoDoRegistroAsync(ana, "/api/aprovacoes/solicitadas", n2);
            // Administrador não está no nível, mas decide, e o passo registra que foi fora da alçada.
            await EsperarAsync(await DecidirAsync(admin, sol, true), HttpStatusCode.OK);
            Assert.Equal(StatusAprovacaoProposta.Aprovada, (await LerNegocioAsync(n2)).StatusAprovacao);
            var historico = await ListaAsync2(ana, $"/api/aprovacoes/historico?entidade=Negocio&id={n2}");
            var passo = historico.First().GetProperty("passos").EnumerateArray().First();
            Assert.True(passo.GetProperty("foraDaAlcada").GetBoolean());
        }
        finally { await DesativarAsync(admin, soBruno); }
    }

    [Fact]
    public async Task Grupos_sao_OU_filtros_do_grupo_sao_E_e_a_primeira_regra_por_ordem_vale()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var (c1, c2, c3) = (await NovoClienteAsync(admin), await NovoClienteAsync(admin), await NovoClienteAsync(admin));
        // Grupo 0: cliente 1 E valor > 1000. Grupo 1: cliente 2 (qualquer valor).
        var composta = await FluxoAsync(admin, "Negocio", "ControleAlcada",
            [new("ClienteId", "Igual", c1.ToString(), 0), new("Valor", "Maior", "1000", 0), new("ClienteId", "Igual", c2.ToString(), 1)],
            [Usuarios(C.Bruno)], ordem: 5, mensagem: "Regra composta");
        // Duas regras para o cliente 3: vale a de menor ordem.
        var depois = await FluxoAsync(admin, "Negocio", "ControleAlcada", [new("ClienteId", "Igual", c3.ToString())], [Usuarios(C.Bruno)], ordem: 9, mensagem: "Segunda");
        var primeira = await FluxoAsync(admin, "Negocio", "ControleAlcada", [new("ClienteId", "Igual", c3.ToString())], [Usuarios(C.Bruno)], ordem: 2, mensagem: "Primeira");
        try
        {
            Assert.Contains(await PendenciasAsync(ana, await NegocioAsync(c1, 5000m)), p => p.Contains("Regra composta"));
            Assert.DoesNotContain(await PendenciasAsync(ana, await NegocioAsync(c1, 500m)), p => p.Contains("aprovação")); // E: valor baixo
            Assert.Contains(await PendenciasAsync(ana, await NegocioAsync(c2, 10m)), p => p.Contains("Regra composta")); // OU: outro grupo
            var doTerceiro = await PendenciasAsync(ana, await NegocioAsync(c3));
            Assert.Contains(doTerceiro, p => p.Contains("Primeira"));
            Assert.DoesNotContain(doTerceiro, p => p.Contains("Segunda"));
        }
        finally { await DesativarAsync(admin, composta); await DesativarAsync(admin, depois); await DesativarAsync(admin, primeira); }
    }

    [Fact]
    public async Task Desativar_a_regra_cancela_o_pedido_em_andamento_e_excluir_com_historico_e_recusado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var bruno = await ComoAsync(Cenario.EmailBruno);
        var cliente = await NovoClienteAsync(admin);
        var fluxo = await FluxoAsync(admin, "Negocio", "ControleAlcada", [new("ClienteId", "Igual", cliente.ToString())], [Usuarios(C.Bruno)]);
        try
        {
            var negocio = await NegocioAsync(cliente);
            await EsperarAsync(await ana.PostAsJsonAsync($"/odata/Negocios({negocio})/SolicitarAprovacao", new { }), HttpStatusCode.OK);
            Assert.Equal(StatusAprovacaoProposta.Pendente, (await LerNegocioAsync(negocio)).StatusAprovacao);

            await EsperarAsync(await DesativarComRespostaAsync(admin, fluxo), HttpStatusCode.NoContent);
            Assert.Null((await LerNegocioAsync(negocio)).StatusAprovacao);
            Assert.DoesNotContain(await ListaAsync2(bruno, "/api/aprovacoes/minhas"), s => s.GetProperty("registroId").GetInt64() == negocio);
            var historico = await ListaAsync2(ana, $"/api/aprovacoes/historico?entidade=Negocio&id={negocio}");
            Assert.Equal("Cancelada", historico.First().GetProperty("situacao").GetString());
            // Sem regra ativa, o negócio deixa de depender de aprovação.
            Assert.DoesNotContain(await PendenciasAsync(ana, negocio), p => p.Contains("aprovação"));

            // Regra com solicitações no histórico não pode ser excluída (só desativada).
            var corpo = await EsperarAsync(await admin.DeleteAsync($"/api/fluxos-aprovacao/{fluxo}"), HttpStatusCode.UnprocessableEntity);
            Assert.Contains("já tem solicitações no histórico", corpo);
        }
        finally { await DesativarAsync(admin, fluxo); }

        // Regra sem histórico pode ser excluída de verdade.
        var limpa = await FluxoAsync(admin, "Negocio", "Bloqueio", [new("ClienteId", "Igual", cliente.ToString())], [Usuarios(C.Bruno)]);
        await EsperarAsync(await admin.DeleteAsync($"/api/fluxos-aprovacao/{limpa}"), HttpStatusCode.NoContent);
        await EsperarAsync(await admin.GetAsync($"/api/fluxos-aprovacao/{limpa}"), HttpStatusCode.NotFound);
    }

    private static Task<HttpResponseMessage> DesativarComRespostaAsync(HttpClient admin, long fluxo) => admin.DeleteAsync($"/odata/FluxosAprovacao({fluxo})");

    [Fact]
    public async Task Trocar_o_responsavel_do_negocio_aprovado_reabre_a_aprovacao()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var bruno = await ComoAsync(Cenario.EmailBruno);
        var cliente = await NovoClienteAsync(admin);
        var fluxo = await FluxoAsync(admin, "Negocio", "Bloqueio", [new("ClienteId", "Igual", cliente.ToString())], [Usuarios(C.Bruno)]);
        try
        {
            var id = await NegocioAsync(cliente);
            await EsperarAsync(await ana.PostAsJsonAsync($"/odata/Negocios({id})/SolicitarAprovacao", new { }), HttpStatusCode.OK);
            await EsperarAsync(await DecidirAsync(bruno, await SolicitacaoDoRegistroAsync(bruno, "/api/aprovacoes/minhas", id), true), HttpStatusCode.OK);
            Assert.Equal(StatusAprovacaoProposta.Aprovada, (await LerNegocioAsync(id)).StatusAprovacao);

            await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({id})", new { ResponsavelId = C.Caio }), HttpStatusCode.OK);
            Assert.Null((await LerNegocioAsync(id)).StatusAprovacao);
            Assert.Contains(await PendenciasAsync(admin, id), p => p.Contains("precisa de aprovação"));
            await EsperarAsync(await admin.PostAsync($"/odata/Negocios({id})/Ganhar", null), HttpStatusCode.UnprocessableEntity);
        }
        finally { await DesativarAsync(admin, fluxo); }
    }

    // ---------------- Caixa de aprovações ----------------

    [Fact]
    public async Task Abas_solicitadas_e_historico_mostram_o_pedido_e_a_decisao()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var bruno = await ComoAsync(Cenario.EmailBruno);
        var cliente = await NovoClienteAsync(admin);
        var fluxo = await FluxoAsync(admin, "Negocio", "ControleAlcada", [new("ClienteId", "Igual", cliente.ToString())], [Usuarios(C.Bruno)]);
        try
        {
            var id = await NegocioAsync(cliente);
            await EsperarAsync(await ana.PostAsJsonAsync($"/odata/Negocios({id})/SolicitarAprovacao", new { observacao = "Cliente estratégico" }), HttpStatusCode.OK);

            var solicitadaAna = (await ListaAsync2(ana, "/api/aprovacoes/solicitadas")).Single(s => s.GetProperty("registroId").GetInt64() == id);
            Assert.Equal("EmAndamento", solicitadaAna.GetProperty("situacao").GetString());
            Assert.Equal("Cliente estratégico", solicitadaAna.GetProperty("observacao").GetString());
            Assert.False(solicitadaAna.GetProperty("podeDecidir").GetBoolean());
            Assert.DoesNotContain(await ListaAsync2(bruno, "/api/aprovacoes/solicitadas"), s => s.GetProperty("registroId").GetInt64() == id);

            var daCaixa = (await ListaAsync2(bruno, "/api/aprovacoes/minhas")).Single(s => s.GetProperty("registroId").GetInt64() == id);
            Assert.True(daCaixa.GetProperty("podeDecidir").GetBoolean());
            await EsperarAsync(await DecidirAsync(bruno, daCaixa.GetProperty("id").GetInt64(), false, "Sem margem"), HttpStatusCode.OK);

            Assert.DoesNotContain(await ListaAsync2(bruno, "/api/aprovacoes/minhas"), s => s.GetProperty("registroId").GetInt64() == id);
            var historico = (await ListaAsync2(ana, $"/api/aprovacoes/historico?entidade=Negocio&id={id}")).Single();
            Assert.Equal("Rejeitada", historico.GetProperty("situacao").GetString());
            Assert.Equal("Sem margem", historico.GetProperty("comentarioDecisao").GetString());
        }
        finally { await DesativarAsync(admin, fluxo); }
    }

    // ---------------- E-mail a quem pediu ----------------

    [Fact]
    public async Task Quem_pediu_e_avisado_da_aprovacao_so_no_fim_e_nunca_de_decisao_propria()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var bruno = await ComoAsync(Cenario.EmailBruno);
        using var gil = await ComoAsync(Cenario.EmailGil);
        var cliente = await NovoClienteAsync(admin);
        var fluxo = await FluxoAsync(admin, "Negocio", "ControleAlcada", [new("ClienteId", "Igual", cliente.ToString())],
            [Usuarios(C.Bruno), Usuarios(C.Gil)], notificarSolicitante: true);
        try
        {
            var marca = Guid.NewGuid().ToString("N")[..10];
            var negocio = await NovoNegocioAsync(C.Ana, valor: 3000m, titulo: $"Aviso final {marca}", ajuste: n => n.ClienteId = cliente);
            await EsperarAsync(await admin.PostAsync($"/odata/Negocios({negocio})/SolicitarAprovacao", null), HttpStatusCode.OK);

            await EsperarAsync(await DecidirAsync(bruno, await SolicitacaoDoRegistroAsync(bruno, "/api/aprovacoes/minhas", negocio), true), HttpStatusCode.OK);
            Assert.Null(Enviada(Cenario.EmailAdminA, marca)); // nível 1 aprovado: ninguém avisa quem pediu ainda

            await EsperarAsync(await DecidirAsync(gil, await SolicitacaoDoRegistroAsync(gil, "/api/aprovacoes/minhas", negocio), true, "Pode seguir"), HttpStatusCode.OK);
            var aviso = Enviada(Cenario.EmailAdminA, marca) ?? throw new Xunit.Sdk.XunitException("Quem pediu não foi avisado.");
            Assert.Contains("aprovada", aviso.Assunto);
            Assert.Contains("Pode seguir", aviso.Texto);

            // Quando quem pediu é quem decide (administrador fora da alçada), não há e-mail para ele mesmo.
            var marca2 = Guid.NewGuid().ToString("N")[..10];
            var segundo = await NovoNegocioAsync(C.Ana, valor: 3000m, titulo: $"Decisão própria {marca2}", ajuste: n => n.ClienteId = cliente);
            await EsperarAsync(await admin.PostAsync($"/odata/Negocios({segundo})/SolicitarAprovacao", null), HttpStatusCode.OK);
            await EsperarAsync(await DecidirAsync(admin, await SolicitacaoDoRegistroAsync(admin, "/api/aprovacoes/solicitadas", segundo), false, "Eu mesmo"), HttpStatusCode.OK);
            Assert.Null(Enviada(Cenario.EmailAdminA, marca2));
        }
        finally { await DesativarAsync(admin, fluxo); }
    }

    // ---------------- Validação do cadastro ----------------

    [Fact]
    public async Task Cadastro_da_regra_recusa_dados_incompletos_com_mensagem_clara()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        async Task<string> TentarAsync(object corpo)
            => await EsperarAsync(await admin.PostAsJsonAsync("/api/fluxos-aprovacao", corpo), HttpStatusCode.UnprocessableEntity);

        var semNome = await TentarAsync(new { nome = " ", entidade = "Negocio", tipo = "Bloqueio", niveis = new[] { new { aprovadores = Usuarios(C.Bruno) } } });
        Assert.Contains("Informe o nome do fluxo.", semNome);

        var semNivel = await TentarAsync(new { nome = Unico("Sem nível"), entidade = "Negocio", tipo = "Bloqueio" });
        Assert.Contains("precisam de ao menos um nível", semNivel);

        var semAprovador = await TentarAsync(new { nome = Unico("Sem aprovador"), entidade = "Proposta", tipo = "ControleAlcada", niveis = new[] { new { aprovadores = Array.Empty<object>() } } });
        Assert.Contains("informe ao menos um aprovador", semAprovador);

        var fantasma = await TentarAsync(new { nome = Unico("Fantasma"), entidade = "Proposta", tipo = "Bloqueio", niveis = new[] { new { aprovadores = Usuarios(987654321) } } });
        Assert.Contains("não é um usuário ativo da empresa", fantasma);

        var onze = Enumerable.Range(0, 11).Select(_ => new { aprovadores = Usuarios(C.Bruno) }).ToArray();
        Assert.Contains("no máximo 10 níveis", await TentarAsync(new { nome = Unico("Onze níveis"), entidade = "Proposta", tipo = "Bloqueio", niveis = onze }));

        var tipoRuim = await TentarAsync(new { nome = Unico("Tipo ruim"), entidade = "Proposta", tipo = "Magico", niveis = new[] { new { aprovadores = Usuarios(C.Bruno) } } });
        Assert.Contains("Tipo inválido", tipoRuim);

        var semValor = await TentarAsync(new
        {
            nome = Unico("Sem valor"), entidade = "Proposta", tipo = "Bloqueio",
            filtros = new[] { new { grupo = 0, campoReferencia = "DescontoPercentual", operador = "Maior", valor = (string?)null } },
            niveis = new[] { new { aprovadores = Usuarios(C.Bruno) } },
        });
        Assert.Contains("informe o valor", semValor);

        var mensagemLonga = await TentarAsync(new { nome = Unico("Mensagem longa"), entidade = "Proposta", tipo = "Bloqueio", mensagem = new string('x', 501), niveis = new[] { new { aprovadores = Usuarios(C.Bruno) } } });
        Assert.Contains("até 500 caracteres", mensagemLonga);
    }

    [Fact]
    public async Task Vendedor_nao_cadastra_regra_de_aprovacao()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        var resp = await ana.PostAsJsonAsync("/api/fluxos-aprovacao", new
        {
            nome = Unico("Regra do vendedor"), entidade = "Negocio", tipo = "Bloqueio", niveis = new[] { new { aprovadores = Usuarios(C.Bruno) } },
        });
        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
    }

    // ---------------- Proposta ----------------

    private async Task<long> PropostaAsync(HttpClient admin, long cliente)
    {
        var negocio = await NovoNegocioAsync(C.AdminA, ajuste: n => n.ClienteId = cliente);
        return IdDe(await CriarAsync(admin, "/odata/Propostas", new
        {
            Titulo = Unico("Proposta aceite"), NegocioId = negocio, ClienteId = cliente, DataExpiracao = DateTime.UtcNow.AddDays(30).ToString("O"),
        }));
    }

    private Task<Proposta> LerPropostaAsync(long id)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Propostas.AsNoTracking().SingleAsync(p => p.Id == id));

    [Fact]
    public async Task Proposta_aprovada_volta_para_aprovacao_ao_mudar_o_valor_e_enquanto_nao_aprovar_nao_sai_por_email()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var bruno = await ComoAsync(Cenario.EmailBruno);
        var cliente = await NovoClienteAsync(admin);
        var fluxo = await FluxoAsync(admin, "Proposta", "Bloqueio", [new("ClienteId", "Igual", cliente.ToString())], [Usuarios(C.Bruno)]);
        try
        {
            var id = await PropostaAsync(admin, cliente);
            Assert.Equal(StatusAprovacaoProposta.Pendente, (await LerPropostaAsync(id)).StatusAprovacao);

            // Pendente: nem e-mail nem link saem.
            var email = new { para = new[] { "cliente@aceite.teste" }, assunto = "Proposta", mensagem = "Segue", anexarPdf = false, origem = "http://localhost:5173" };
            var barrado = await EsperarAsync(await admin.PostAsJsonAsync($"/odata/Propostas({id})/EnviarEmail", email), HttpStatusCode.UnprocessableEntity);
            Assert.Contains("aguardando aprovação", barrado);
            Assert.Null(Api.Emails.Para("cliente@aceite.teste"));

            await EsperarAsync(await DecidirAsync(bruno, await SolicitacaoDoRegistroAsync(bruno, "/api/aprovacoes/minhas", id), true), HttpStatusCode.OK);
            Assert.Equal(StatusAprovacaoProposta.Aprovada, (await LerPropostaAsync(id)).StatusAprovacao);
            await EsperarAsync(await admin.PostAsJsonAsync($"/odata/Propostas({id})/EnviarEmail", email), HttpStatusCode.OK);

            // Mudar o que a regra olha (frete) reabre a aprovação, mesmo depois de aprovada.
            await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({id})", new { CustoFrete = 45m }), HttpStatusCode.OK);
            Assert.Equal(StatusAprovacaoProposta.Pendente, (await LerPropostaAsync(id)).StatusAprovacao);
            Assert.Contains(await ListaAsync2(bruno, "/api/aprovacoes/minhas"), s => s.GetProperty("registroId").GetInt64() == id);
        }
        finally { await DesativarAsync(admin, fluxo); }
    }
}
