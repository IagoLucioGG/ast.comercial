using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Email;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// E-mail nas automações (ação "Enviar e-mail": variáveis, escape de HTML, destinatários, tudo ou nada) e nas
/// regras de aprovação (aviso aos aprovadores e a quem pediu, mensagem com variáveis, duplicar regra).
/// </summary>
public class EmailAutomacaoEAprovacaoTests(ApiFixture api) : TesteApi(api)
{
    private static string Marca() => Guid.NewGuid().ToString("N")[..10];

    private static object Acao(string tipo, object? configuracao = null) => new { tipo, configuracao = configuracao ?? new { } };

    private static object CfgEmail(string[] para, string assunto, string corpo, string[]? copia = null)
        => new { destinatario = new { tipo = "emails", emails = para }, copia, assunto, corpo };

    private static async Task<long> AutomacaoAsync(HttpClient admin, string marca, params object[] acoes)
    {
        var resp = await admin.PostAsJsonAsync("/api/automacoes", new
        {
            nome = $"E-mail {marca}", entidadeAlvo = "Negocio", gatilho = "Criado", ativo = true,
            filtros = new[] { new { grupo = 0, campoReferencia = "Titulo", operador = "Contem", valor = marca } },
            acoes,
        });
        await EsperarAsync(resp, HttpStatusCode.Created);
        return IdDe(await LerJsonAsync(resp));
    }

    private Task<List<ExecucaoAutomacao>> ExecucoesAsync(long automacao)
        => Api.NoBancoAsync(C.EmpresaA, db => db.ExecucoesAutomacao.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.AutomacaoId == automacao && e.Status != StatusExecucao.FalhaFiltro).OrderBy(e => e.Id).ToListAsync());

    private async Task<long> NegocioPelaApiAsync(HttpClient http, string titulo, long? clienteId = null, long? funil = null, long? etapa = null, long? contato = null)
        => IdDe(await CriarAsync(http, "/odata/Negocios", new
        {
            Titulo = titulo, ClienteId = clienteId ?? C.ClienteA, FunilId = funil ?? C.FunilPadrao, EtapaId = etapa ?? C.EtapaPadrao,
            Valor = 1000m, ResponsavelId = C.Ana, PessoaContatoId = contato,
        }));

    private Task<long> ClienteAsync(string nome, string? email)
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var c = new Cliente { EmpresaId = C.EmpresaA, Nome = nome, Email = email };
            db.Clientes.Add(c);
            await db.SaveChangesAsync();
            return c.Id;
        });

    private MensagemEmail? Enviada(string para, string trechoDoAssunto)
        => Api.Emails.Mensagens.LastOrDefault(m => m.Para.Contains(para, StringComparer.OrdinalIgnoreCase) && m.Assunto.Contains(trechoDoAssunto));

    // ---------------- Ação "Enviar e-mail" ----------------

    [Fact]
    public async Task Enviar_email_troca_as_variaveis_e_escapa_o_html_dos_valores()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var cliente = await ClienteAsync($"Cia <i>Forte</i> & Filhos {marca}", null);
        var para = $"destino-{marca}@teste.local";
        var copia = $"copia-{marca}@teste.local";
        var automacao = await AutomacaoAsync(admin, marca, Acao("EnviarEmail", CfgEmail([para],
            "Novo negócio $negocio.Titulo",
            "Olá $cliente.Nome,\nvalor $negocio.Valor, responsável $usuario.Nome.\n<b>Atenção</b>",
            [copia])));

        var titulo = $"Venda <b>x</b> {marca}";
        var id = await NegocioPelaApiAsync(admin, titulo, cliente);
        await Api.ProcessarFilaAsync(id);

        var m = Enviada(para, marca) ?? throw new Xunit.Sdk.XunitException("E-mail não enviado.");
        Assert.Equal($"Novo negócio {titulo}", m.Assunto); // assunto é texto puro, sem escape
        Assert.Contains(copia, m.Copia);
        Assert.Contains("Cia &lt;i&gt;Forte&lt;/i&gt; &amp; Filhos", m.Html); // valor do registro escapado
        Assert.DoesNotContain("<i>Forte</i>", m.Html);
        Assert.Contains("<b>Atenção</b>", m.Html); // o HTML escrito pelo administrador da regra vale
        Assert.Contains("R$ 1.000,00", m.Html);
        Assert.Contains("Cia <i>Forte</i> & Filhos", m.Texto);
        var exec = Assert.Single(await ExecucoesAsync(automacao));
        Assert.Equal(StatusExecucao.Sucesso, exec.Status);
        // 6.9: o envio fica registrado, com a origem.
        var registro = Assert.Single(await Api.NoBancoAsync(C.EmpresaA, db => db.RegistrosEmail.AsNoTracking().Where(r => r.Para == para).ToListAsync()));
        Assert.Equal(("Automacao", SituacaoRegistroEmail.Enviado), (registro.Origem, registro.Situacao));
    }

    [Fact]
    public async Task Enviar_email_escolhe_responsavel_cliente_e_contato_do_registro()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var emailCliente = $"cliente-{marca}@teste.local";
        var emailContato = $"contato-{marca}@teste.local";
        var cliente = await ClienteAsync($"Cliente {marca}", emailCliente);
        var contato = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var p = new PessoaContato { EmpresaId = C.EmpresaA, Nome = "Contato", Email = emailContato, ClienteId = cliente };
            db.PessoasContato.Add(p);
            await db.SaveChangesAsync();
            return p.Id;
        });
        object Para(string tipo) => Acao("EnviarEmail", new { destinatario = new { tipo }, assunto = $"Para {tipo} {marca}", corpo = "Oi $contato.Nome" });
        var automacao = await AutomacaoAsync(admin, marca, Para("responsavel"), Para("cliente"), Para("contato"));

        var id = await NegocioPelaApiAsync(admin, $"Destinos {marca}", cliente, contato: contato);
        await Api.ProcessarFilaAsync(id);

        Assert.NotNull(Enviada(Cenario.EmailAna, $"Para responsavel {marca}"));
        Assert.NotNull(Enviada(emailCliente, $"Para cliente {marca}"));
        var paraContato = Enviada(emailContato, $"Para contato {marca}") ?? throw new Xunit.Sdk.XunitException("O contato não recebeu.");
        Assert.Contains("Oi Contato", paraContato.Texto);
        Assert.Equal(StatusExecucao.Sucesso, (await ExecucoesAsync(automacao)).Single().Status);
    }

    [Fact]
    public async Task Enviar_email_sem_endereco_do_cliente_e_ignorado_sem_falhar()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var cliente = await ClienteAsync($"Sem e-mail {marca}", null);
        var antes = Api.Emails.Mensagens.Count;
        var automacao = await AutomacaoAsync(admin, marca, Acao("EnviarEmail",
            new { destinatario = new { tipo = "cliente" }, assunto = "x", corpo = "y" }));

        var id = await NegocioPelaApiAsync(admin, $"Sem endereço {marca}", cliente);
        await Api.ProcessarFilaAsync(id);

        var exec = Assert.Single(await ExecucoesAsync(automacao));
        Assert.Equal(StatusExecucao.Sucesso, exec.Status);
        Assert.Contains("ignorada (sem destinatário válido)", exec.Detalhes);
        Assert.Equal(antes, Api.Emails.Mensagens.Count);
    }

    [Fact]
    public async Task Enviar_email_para_usuario_fixo()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await AutomacaoAsync(admin, marca, Acao("EnviarEmail", new { destinatario = new { tipo = "usuario", usuarioId = C.Gil }, assunto = $"Para o Gil {marca}", corpo = "Oi" }));

        var id = await NegocioPelaApiAsync(admin, $"Usuário fixo {marca}");
        await Api.ProcessarFilaAsync(id);

        Assert.NotNull(Enviada(Cenario.EmailGil, $"Para o Gil {marca}"));
    }

    [Fact]
    public async Task Falha_de_outra_acao_desfaz_tudo_e_nenhum_email_sai()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var para = $"nao-sai-{marca}@teste.local";
        // Perder no funil rígido sem motivo é recusado pela regra: a tarefa é desfeita e o e-mail (só enviado após o commit) não sai.
        var automacao = await AutomacaoAsync(admin, marca,
            Acao("CriarTarefa", new { titulo = $"Tarefa {marca}" }),
            Acao("EnviarEmail", CfgEmail([para], $"Aviso {marca}", "corpo")),
            Acao("PerderNegocio"));

        var id = await NegocioPelaApiAsync(admin, $"Recusado {marca}", funil: C.FunilRigido, etapa: C.EtapaRigida);
        await Api.ProcessarFilaAsync(id);

        Assert.Equal(StatusExecucao.Falha, Assert.Single(await ExecucoesAsync(automacao)).Status);
        Assert.False(await Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.AnyAsync(a => a.Titulo == $"Tarefa {marca}")));
        Assert.Null(Enviada(para, marca));
    }

    [Fact]
    public async Task Email_recusado_pelo_servidor_registra_a_falha_sem_repetir_as_acoes()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var automacao = await AutomacaoAsync(admin, marca,
            Acao("CriarTarefa", new { titulo = $"Tarefa {marca}" }),
            Acao("EnviarEmail", CfgEmail([$"recusa@{marca}.teste"], $"Aviso {marca}", "corpo")));

        var id = await NegocioPelaApiAsync(admin, $"Servidor recusa {marca}");
        await Api.ProcessarFilaAsync(id);

        var exec = Assert.Single(await ExecucoesAsync(automacao));
        Assert.Equal(StatusExecucao.Falha, exec.Status);
        Assert.Contains("e-mail não foi enviado", exec.Erro);
        Assert.Contains("falhou", exec.Detalhes);
        // As ações já gravadas ficam; a fila não tenta de novo (repetir duplicaria a tarefa).
        Assert.True(await Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.AnyAsync(a => a.Titulo == $"Tarefa {marca}")));
        Assert.True(await Api.NoBancoAsync(C.EmpresaA, db => db.FilaAutomacao.AnyAsync(f => f.AutomacaoId == automacao && f.Status == StatusFila.FalhaDefinitiva)));
    }

    [Fact]
    public async Task Validacao_do_email_e_do_gatilho_periodico()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        async Task Recusa(object acao, string gatilho = "Criado", string? horario = null)
        {
            var resp = await admin.PostAsJsonAsync("/api/automacoes", new
            {
                nome = "Inválida", entidadeAlvo = "Negocio", gatilho, horarioExecucao = horario, acoes = new[] { acao },
            });
            await EsperarAsync(resp, HttpStatusCode.UnprocessableEntity);
        }
        await Recusa(Acao("EnviarEmail", new { assunto = "a", corpo = "b" }));
        await Recusa(Acao("EnviarEmail", CfgEmail(["sem-arroba"], "a", "b")));
        await Recusa(Acao("EnviarEmail", CfgEmail(["a@teste.local"], "", "b")));
        await Recusa(Acao("EnviarEmail", new { destinatario = new { tipo = "usuario", usuarioId = 999999999L }, assunto = "a", corpo = "b" }));
        await Recusa(Acao("EnviarEmail", new { destinatario = new { tipo = "responsavel" }, assunto = "a", corpo = "b" }), "Periodicamente", "08:00");

        var ok = await admin.PostAsJsonAsync("/api/automacoes", new
        {
            nome = Unico("Periódica com e-mail"), entidadeAlvo = "Negocio", gatilho = "Periodicamente", horarioExecucao = "08:00", ativo = false,
            acoes = new[] { Acao("EnviarEmail", new { destinatario = new { tipo = "usuario", usuarioId = C.Gil }, assunto = "Resumo", corpo = "Bom dia" }) },
        });
        await EsperarAsync(ok, HttpStatusCode.Created);
    }

    [Fact]
    public async Task Catalogo_marca_a_acao_como_implementada_e_lista_as_variaveis()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var catalogo = await LerJsonAsync(await admin.GetAsync("/api/automacoes/catalogo"));
        var acao = catalogo.GetProperty("acoes").EnumerateArray().Single(a => a.GetProperty("valor").GetString() == "EnviarEmail");
        Assert.True(acao.GetProperty("implementado").GetBoolean());

        var grupos = await LerJsonAsync(await admin.GetAsync("/api/automacoes/variaveis-email?entidadeAlvo=Negocio"));
        var caminhos = grupos.EnumerateArray().SelectMany(g => g.GetProperty("campos").EnumerateArray()).Select(c => c.GetProperty("caminho").GetString()).ToList();
        Assert.Contains("$negocio.Titulo", caminhos);
        Assert.Contains("$cliente.Nome", caminhos);
        Assert.Contains("$usuario.Nome", caminhos);
        await EsperarAsync(await admin.GetAsync("/api/automacoes/variaveis-email?entidadeAlvo=Nada"), HttpStatusCode.UnprocessableEntity);
    }

    // ---------------- Regras de aprovação ----------------

    private sealed record Aprov(long Usuario, bool Notificar = true);

    private static async Task<long> NovoClienteAsync(HttpClient admin)
        => IdDe(await CriarAsync(admin, "/odata/Clientes", new { Nome = Unico("Cliente aprovação e-mail") }));

    private static async Task<long> FluxoAsync(HttpClient admin, long cliente, bool notificarAprovadores, bool notificarSolicitante,
        string? mensagem, params Aprov[][] niveis)
    {
        var resp = await admin.PostAsJsonAsync("/api/fluxos-aprovacao", new
        {
            nome = Unico("Regra e-mail"), entidade = "Negocio", tipo = "ControleAlcada", mensagem, ordem = 0, ativo = true,
            notificarAprovadores, notificarSolicitante,
            filtros = new[] { new { grupo = 0, campoReferencia = "ClienteId", operador = "Igual", valor = cliente.ToString() } },
            niveis = niveis.Select((n, i) => new
            {
                descricao = $"Nível {i + 1}", aprovadores = n.Select(a => new { usuarioId = a.Usuario, notificar = a.Notificar }),
            }),
        });
        await EsperarAsync(resp, HttpStatusCode.Created);
        return (await LerJsonAsync(resp)).GetProperty("id").GetInt64();
    }

    private static Task DesativarAsync(HttpClient admin, long fluxo) => admin.DeleteAsync($"/odata/FluxosAprovacao({fluxo})");

    private Task<long> NegocioDoClienteAsync(long cliente, string titulo)
        => NovoNegocioAsync(C.Ana, valor: 7500m, titulo: titulo, ajuste: n => n.ClienteId = cliente);

    [Fact]
    public async Task Aprovadores_marcados_recebem_o_email_ao_pedir_e_ao_passar_de_nivel()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var bruno = await ComoAsync(Cenario.EmailBruno);
        var cliente = await NovoClienteAsync(admin);
        var fluxo = await FluxoAsync(admin, cliente, notificarAprovadores: true, notificarSolicitante: true, mensagem: null,
            [new Aprov(C.Bruno), new Aprov(C.Caio, Notificar: false)], [new Aprov(C.Gil)]);
        try
        {
            var marca = Marca();
            var titulo = $"Contrato <b>grande</b> {marca}";
            var negocio = await NegocioDoClienteAsync(cliente, titulo);
            await EsperarAsync(await admin.PostAsJsonAsync($"/odata/Negocios({negocio})/SolicitarAprovacao", new { observacao = "Urgente & importante" }), HttpStatusCode.OK);

            var paraBruno = Enviada(Cenario.EmailBruno, marca) ?? throw new Xunit.Sdk.XunitException("Bruno não foi avisado.");
            Assert.Contains("Aprovação pendente", paraBruno.Assunto);
            Assert.Equal("Aprovacao", await Api.NoBancoAsync(C.EmpresaA, db =>
                db.RegistrosEmail.AsNoTracking().Where(r => r.Para == Cenario.EmailBruno && r.Assunto.Contains(marca)).Select(r => r.Origem).SingleAsync()));
            Assert.Contains("Contrato &lt;b&gt;grande&lt;/b&gt;", paraBruno.Html); // escapado
            Assert.Contains("Urgente &amp; importante", paraBruno.Html);
            Assert.Contains("http://localhost:5173/aprovacoes", paraBruno.Html);
            Assert.Contains("R$ 7.500,00", paraBruno.Texto);
            var nomeAdmin = await Api.NoBancoAsync(C.EmpresaA, db => db.Usuarios.IgnoreQueryFilters().Where(u => u.Email == Cenario.EmailAdminA).Select(u => u.Nome).SingleAsync());
            Assert.Contains(nomeAdmin, paraBruno.Texto);
            Assert.Null(Enviada("caio@teste.local", marca)); // desmarcado
            Assert.Null(Enviada(Cenario.EmailGil, marca)); // ainda não é o nível dele
            Assert.Null(Enviada(Cenario.EmailAdminA, marca)); // quem pediu não é avisado do próprio pedido

            var solicitacao = (await ListaMinhasAsync(bruno, negocio)).GetProperty("id").GetInt64();
            await EsperarAsync(await bruno.PostAsJsonAsync($"/api/aprovacoes/{solicitacao}/aprovar", new { comentario = "ok" }), HttpStatusCode.OK);
            Assert.NotNull(Enviada(Cenario.EmailGil, marca)); // segundo nível

            using var gil = await ComoAsync(Cenario.EmailGil);
            await EsperarAsync(await gil.PostAsJsonAsync($"/api/aprovacoes/{solicitacao}/rejeitar", new { comentario = "Fora da política" }), HttpStatusCode.OK);
            var aviso = Enviada(Cenario.EmailAdminA, marca) ?? throw new Xunit.Sdk.XunitException("Quem pediu não foi avisado.");
            Assert.Contains("rejeitada", aviso.Assunto);
            Assert.Contains("Fora da política", aviso.Texto);
        }
        finally { await DesativarAsync(admin, fluxo); }
    }

    private static async Task<JsonElement> ListaMinhasAsync(HttpClient http, long negocio)
    {
        var resp = await http.GetAsync("/api/aprovacoes/minhas");
        await EsperarAsync(resp, HttpStatusCode.OK);
        return (await LerJsonAsync(resp)).EnumerateArray().Single(s => s.GetProperty("registroId").GetInt64() == negocio);
    }

    [Fact]
    public async Task Sem_a_opcao_ligada_ninguem_e_avisado_e_falha_de_email_nao_impede_o_pedido()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var marca = Marca();

        var cliente1 = await NovoClienteAsync(admin);
        var desligada = await FluxoAsync(admin, cliente1, false, false, null, [new Aprov(C.Bruno)]);
        var cliente2 = await NovoClienteAsync(admin);
        // Aprovador com e-mail que o servidor recusa: o pedido segue normalmente.
        var recusa = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var u = new Usuario { EmpresaId = C.EmpresaA, Nome = "Recusa", Email = $"recusa@{marca}.teste", Tipo = TipoUsuario.Normal, Perfil = PerfilUsuario.Vendedor };
            db.Usuarios.Add(u);
            await db.SaveChangesAsync();
            return u.Id;
        });
        var ligada = await FluxoAsync(admin, cliente2, true, false, null, [new Aprov(recusa)]);
        try
        {
            var n1 = await NegocioDoClienteAsync(cliente1, $"Sem aviso {marca}");
            await EsperarAsync(await admin.PostAsync($"/odata/Negocios({n1})/SolicitarAprovacao", null), HttpStatusCode.OK);
            Assert.Null(Enviada(Cenario.EmailBruno, marca));

            var n2 = await NegocioDoClienteAsync(cliente2, $"Servidor recusa {marca}");
            await EsperarAsync(await admin.PostAsync($"/odata/Negocios({n2})/SolicitarAprovacao", null), HttpStatusCode.OK);
            Assert.Equal(StatusAprovacaoProposta.Pendente, (await LerNegocioAsync(n2)).StatusAprovacao);
        }
        finally { await DesativarAsync(admin, desligada); await DesativarAsync(admin, ligada); }
    }

    [Fact]
    public async Task Mensagem_da_regra_aceita_variaveis_do_registro()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var marca = Marca();
        var cliente = await NovoClienteAsync(admin);
        var fluxo = await FluxoAsync(admin, cliente, false, false, "Fale com a diretoria sobre \"$negocio.Titulo\" ($negocio.Valor).", [new Aprov(C.Bruno)]);
        try
        {
            var negocio = await NegocioDoClienteAsync(cliente, $"Obra grande {marca}");
            var resp = await ana.GetAsync($"/odata/Negocios({negocio})/PendenciasGanho");
            await EsperarAsync(resp, HttpStatusCode.OK);
            var pendencias = (await LerJsonAsync(resp)).EnumerateObject().First().Value.EnumerateArray().Select(e => e.GetString()!).ToArray();
            Assert.Contains(pendencias, p => p.Contains($"Fale com a diretoria sobre \"Obra grande {marca}\" (R$ 7.500,00)."));
        }
        finally { await DesativarAsync(admin, fluxo); }
    }

    [Fact]
    public async Task Duplicar_regra_cria_copia_inativa_com_niveis_e_opcoes()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var cliente = await NovoClienteAsync(admin);
        var original = await FluxoAsync(admin, cliente, true, true, "Aviso", [new Aprov(C.Bruno), new Aprov(C.Caio, Notificar: false)], [new Aprov(C.Dora)]);
        long? copiaId = null;
        try
        {
            var resp = await admin.PostAsync($"/api/fluxos-aprovacao/{original}/duplicar", null);
            await EsperarAsync(resp, HttpStatusCode.Created);
            var copia = await LerJsonAsync(resp);
            copiaId = copia.GetProperty("id").GetInt64();

            Assert.NotEqual(original, copiaId);
            Assert.StartsWith("Cópia de Regra e-mail", copia.GetProperty("nome").GetString());
            Assert.False(copia.GetProperty("ativo").GetBoolean());
            Assert.Equal("Negocio", copia.GetProperty("entidade").GetString());
            Assert.Equal("Aviso", copia.GetProperty("mensagem").GetString());
            Assert.True(copia.GetProperty("notificarAprovadores").GetBoolean());
            Assert.True(copia.GetProperty("notificarSolicitante").GetBoolean());
            Assert.Single(copia.GetProperty("filtros").EnumerateArray());
            var niveis = copia.GetProperty("niveis").EnumerateArray().ToList();
            Assert.Equal(2, niveis.Count);
            var primeiro = niveis[0].GetProperty("aprovadores").EnumerateArray().ToList();
            Assert.Equal(2, primeiro.Count);
            Assert.Contains(primeiro, a => a.GetProperty("usuarioId").GetInt64() == C.Caio && !a.GetProperty("notificar").GetBoolean());

            // A original segue ativa e intacta.
            var o = await LerJsonAsync(await admin.GetAsync($"/api/fluxos-aprovacao/{original}"));
            Assert.True(o.GetProperty("ativo").GetBoolean());
            Assert.StartsWith("Regra e-mail", o.GetProperty("nome").GetString());

            await EsperarAsync(await admin.PostAsync("/api/fluxos-aprovacao/999999999/duplicar", null), HttpStatusCode.NotFound);
        }
        finally
        {
            await DesativarAsync(admin, original);
            if (copiaId is { } c) await DesativarAsync(admin, c);
        }
    }
}
