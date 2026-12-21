using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Roteiro de aceite das automações (docs/aceite/04-automacoes-integracoes.md): o que os outros arquivos de teste
/// ainda não exercitavam. Blocos E/OU sem fórmula, gatilho "Editado", limite de profundidade da cascata, webhook
/// interno na execução, "Proposta visualizada", "Periodicamente" sem registro, histórico por status e a fila.
/// Cada automação filtra pela marca no título, para não pegar registros dos outros testes.
/// </summary>
public class AceiteAutomacoesTests(ApiFixture api) : TesteApi(api)
{
    private static string Marca() => Guid.NewGuid().ToString("N")[..10];

    private static object Acao(string tipo, object? configuracao = null) => new { tipo, configuracao = configuracao ?? new { } };

    private static object Titulo(string marca, string operador = "Contem") => new { grupo = 0, campoReferencia = "Titulo", operador, valor = marca };

    private static async Task<long> AutomacaoAsync(HttpClient admin, string nome, string entidade, string gatilho, object[] filtros, object[] acoes, bool impedirCascata = false)
    {
        var resp = await admin.PostAsJsonAsync("/api/automacoes", new { nome, entidadeAlvo = entidade, gatilho, ativo = true, impedirCascata, filtros, acoes });
        await EsperarAsync(resp, HttpStatusCode.Created);
        return IdDe(await LerJsonAsync(resp));
    }

    private async Task<long> NegocioPelaApiAsync(HttpClient http, string titulo, decimal valor = 1000m)
        => IdDe(await CriarAsync(http, "/odata/Negocios", new { Titulo = titulo, ClienteId = C.ClienteA, FunilId = C.FunilPadrao, EtapaId = C.EtapaPadrao, Valor = valor }));

    private async Task<long> NovaEtiquetaAsync(HttpClient admin, string nome)
        => IdDe(await CriarAsync(admin, "/odata/Etiquetas", new { Nome = nome, Cor = "#112233", ValePara = Array.Empty<string>() }));

    private Task<int> TarefasDoNegocioAsync(long negocio, string titulo)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.IgnoreQueryFilters().CountAsync(a => a.NegocioId == negocio && a.Titulo == titulo));

    private Task<bool> TemEtiquetaAsync(EntidadeAlvo entidade, long registro, long etiqueta)
        => Api.NoBancoAsync(C.EmpresaA, db => db.EtiquetasRegistro.IgnoreQueryFilters()
            .AnyAsync(e => e.EntidadeAlvo == entidade && e.RegistroId == registro && e.EtiquetaId == etiqueta && e.Ativo));

    private Task<List<ExecucaoAutomacao>> ExecucoesAsync(long automacao)
        => Api.NoBancoAsync(C.EmpresaA, db => db.ExecucoesAutomacao.IgnoreQueryFilters().AsNoTracking().Where(e => e.AutomacaoId == automacao).OrderBy(e => e.Id).ToListAsync());

    // ---------------------------------------------------------------- AUT: filtros em blocos

    [Fact]
    public async Task Filtros_em_blocos_sao_E_dentro_do_bloco_e_OU_entre_blocos()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await AutomacaoAsync(admin, $"Blocos {marca}", "Negocio", "Criado",
        [
            // Bloco 1: título com a marca E valor acima de 10.000.
            new { grupo = 0, campoReferencia = "Titulo", operador = "Contem", valor = marca },
            new { grupo = 0, campoReferencia = "Valor", operador = "Maior", valor = "10000" },
            // Bloco 2 (OU): título com a marca E com "VIP".
            new { grupo = 1, campoReferencia = "Titulo", operador = "Contem", valor = marca },
            new { grupo = 1, campoReferencia = "Titulo", operador = "Contem", valor = "VIP" },
        ],
        [Acao("CriarTarefa", new { titulo = $"Passou {marca}" })]);

        var grande = await NegocioPelaApiAsync(admin, $"Grande {marca}", 20000);
        var vip = await NegocioPelaApiAsync(admin, $"Pequeno VIP {marca}", 100);
        var comum = await NegocioPelaApiAsync(admin, $"Pequeno {marca}", 100);
        foreach (var n in new[] { grande, vip, comum }) await Api.ProcessarFilaAsync(n);

        Assert.Equal(1, await TarefasDoNegocioAsync(grande, $"Passou {marca}"));   // só o bloco 1 vale
        Assert.Equal(1, await TarefasDoNegocioAsync(vip, $"Passou {marca}"));      // só o bloco 2 vale
        Assert.Equal(0, await TarefasDoNegocioAsync(comum, $"Passou {marca}"));    // nenhum bloco vale
    }

    // ---------------------------------------------------------------- AUT: gatilho Editado

    [Fact]
    public async Task Editado_dispara_a_cada_edicao_e_nao_na_criacao_sem_passar_pela_tela()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await AutomacaoAsync(admin, $"Editado {marca}", "Negocio", "Editado", [Titulo(marca)], [Acao("CriarTarefa", new { titulo = $"Revisar {marca}" })]);
        var id = await NovoNegocioAsync(C.Ana, titulo: $"Edita {marca}");

        Assert.Equal(0, await Api.ProcessarFilaAsync(id));                         // criado direto no banco: nada a executar

        await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({id})", new { Valor = 2500m }), HttpStatusCode.OK);
        Assert.True(await Api.ProcessarFilaAsync(id) >= 1);
        Assert.Equal(1, await TarefasDoNegocioAsync(id, $"Revisar {marca}"));

        await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({id})", new { Valor = 3500m }), HttpStatusCode.OK);
        await Api.ProcessarFilaAsync(id);
        Assert.Equal(2, await TarefasDoNegocioAsync(id, $"Revisar {marca}"));      // cada edição dispara de novo
    }

    // ---------------------------------------------------------------- AUT: limite de profundidade da cascata

    [Fact]
    public async Task Cadeia_de_automacoes_para_no_limite_de_profundidade()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var etiquetas = new List<long>();
        for (var i = 0; i < 5; i++) etiquetas.Add(await NovaEtiquetaAsync(admin, Unico($"Elo {i}")));

        // Elo 0: negócio criado aplica a etiqueta 0. Elo n: etiqueta n-1 aplicada aplica a etiqueta n.
        await AutomacaoAsync(admin, $"Elo 0 {marca}", "Negocio", "Criado", [Titulo(marca)], [Acao("AdicionarEtiqueta", new { etiquetaId = etiquetas[0] })]);
        var ultimo = 0L;
        for (var i = 1; i < 5; i++)
            ultimo = await AutomacaoAsync(admin, $"Elo {i} {marca}", "Negocio", "EtiquetaAdicionada",
                [Titulo(marca), new { grupo = 0, campoReferencia = "EtiquetaId", operador = "Igual", valor = etiquetas[i - 1].ToString() }],
                [Acao("AdicionarEtiqueta", new { etiquetaId = etiquetas[i] })]);

        var negocio = await NegocioPelaApiAsync(admin, $"Cadeia {marca}");
        for (var rodada = 0; rodada < 8; rodada++) await Api.ProcessarFilaAsync(negocio);

        // Quatro elos rodam (profundidade 0 a 3); o quinto não é nem enfileirado.
        for (var i = 0; i < 4; i++) Assert.True(await TemEtiquetaAsync(EntidadeAlvo.Negocio, negocio, etiquetas[i]), $"etiqueta {i} deveria estar aplicada");
        Assert.False(await TemEtiquetaAsync(EntidadeAlvo.Negocio, negocio, etiquetas[4]));
        Assert.DoesNotContain(await ExecucoesAsync(ultimo), e => e.Status == StatusExecucao.Sucesso);   // só viu eventos de outras etiquetas
    }

    // ---------------------------------------------------------------- AUT: webhook e SSRF na execução

    [Fact]
    public async Task Webhook_com_destino_interno_gravado_no_banco_e_bloqueado_na_execucao()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var automacao = await AutomacaoAsync(admin, $"Webhook {marca}", "Negocio", "Criado", [Titulo(marca)],
            [Acao("ExecutarWebhook", new { url = "https://hooks.exemplo.test/aceite", metodo = "POST", corpo = "{}" })]);
        // Simula um destino que passou a apontar para a rede interna depois de salvo (a validação ao salvar não vê o DNS).
        await Api.NoBancoAsync(C.EmpresaA, db => db.AcoesAutomacao.IgnoreQueryFilters().Where(a => a.AutomacaoId == automacao)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.Configuracao, "{\"url\":\"http://10.0.0.5/hook\"}")));

        var negocio = await NegocioPelaApiAsync(admin, $"Interno {marca}");
        await Assert.ThrowsAsync<InvalidOperationException>(() => Api.ProcessarFilaAsync(negocio));

        var execucao = Assert.Single(await ExecucoesAsync(automacao));
        Assert.Equal(StatusExecucao.Falha, execucao.Status);
        Assert.Contains("Webhook bloqueado", execucao.Erro);
    }

    // ---------------------------------------------------------------- AUT: proposta enviada e visualizada

    [Fact]
    public async Task Proposta_visualizada_dispara_so_na_primeira_abertura_do_link()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var aoEnviar = await NovaEtiquetaAsync(admin, Unico("Enviada"));
        var aoVer = await NovaEtiquetaAsync(admin, Unico("Visualizada"));
        await AutomacaoAsync(admin, $"Enviada {marca}", "Proposta", "PropostaEnviada", [Titulo(marca)], [Acao("AdicionarEtiqueta", new { etiquetaId = aoEnviar })]);
        await AutomacaoAsync(admin, $"Vista {marca}", "Proposta", "PropostaVisualizada", [Titulo(marca)], [Acao("AdicionarEtiqueta", new { etiquetaId = aoVer })]);

        var negocio = await NovoNegocioAsync(C.AdminA);
        var proposta = IdDe(await CriarAsync(admin, "/odata/Propostas", new { Titulo = $"Proposta {marca}", NegocioId = negocio, ClienteId = C.ClienteA }));
        var compartilhada = await admin.PostAsync($"/odata/Propostas({proposta})/Compartilhar", null);
        await EsperarAsync(compartilhada, HttpStatusCode.OK);
        var chave = Prop(await LerJsonAsync(compartilhada), "Chave").GetString()!;

        Assert.True(await Api.ProcessarFilaAsync(proposta) >= 1);
        Assert.True(await TemEtiquetaAsync(EntidadeAlvo.Proposta, proposta, aoEnviar));
        Assert.False(await TemEtiquetaAsync(EntidadeAlvo.Proposta, proposta, aoVer));  // ainda ninguém abriu o link

        using var anonimo = Api.ClienteAnonimo();
        await EsperarAsync(await anonimo.GetAsync($"/api/publico/propostas/{chave}"), HttpStatusCode.OK);
        Assert.True(await Api.ProcessarFilaAsync(proposta) >= 1);
        Assert.True(await TemEtiquetaAsync(EntidadeAlvo.Proposta, proposta, aoVer));

        await EsperarAsync(await anonimo.GetAsync($"/api/publico/propostas/{chave}"), HttpStatusCode.OK);
        Assert.Equal(0, await Api.ProcessarFilaAsync(proposta));                      // a segunda abertura não dispara de novo
    }

    // ---------------------------------------------------------------- AUT: gatilho periódico

    [Fact]
    public async Task Periodicamente_executa_sem_registro_e_cria_a_tarefa_no_nome_do_sistema()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var resp = await admin.PostAsJsonAsync("/api/automacoes", new
        {
            nome = $"Diária {marca}", entidadeAlvo = "Negocio", gatilho = "Periodicamente", horarioExecucao = "07:30", ativo = true,
            acoes = new[] { Acao("CriarTarefa", new { titulo = $"Rotina {marca}", tipoAtividadeId = C.TipoTarefa, prazo = 1 }) },
        });
        await EsperarAsync(resp, HttpStatusCode.Created);
        var criada = await LerJsonAsync(resp);
        var automacao = IdDe(criada);
        Assert.Equal("07:30", Prop(criada, "horarioExecucao").GetString()![..5]);
        Assert.NotEqual(JsonValueKind.Null, Prop(criada, "proximaExecucao").ValueKind);   // o agendador sabe quando rodar

        // O agendador (desligado nos testes) põe na fila um item sem registro; o motor executa como no uso real.
        var item = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var f = new FilaAutomacao
            {
                EmpresaId = C.EmpresaA, AutomacaoId = automacao, EntidadeAlvo = EntidadeAlvo.Negocio,
                Gatilho = TipoGatilho.Periodicamente, DisparadoPor = "Sistema (Agendador)",
            };
            db.FilaAutomacao.Add(f);
            await db.SaveChangesAsync();
            return f.Id;
        });
        await Api.NoEscopoAsync(sp => sp.GetRequiredService<IMotorAutomacao>().ProcessarItemFilaAsync(item));

        var tarefas = await Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.IgnoreQueryFilters().AsNoTracking().Where(a => a.Titulo == $"Rotina {marca}").ToListAsync());
        var tarefa = Assert.Single(tarefas);
        Assert.Null(tarefa.NegocioId);
        Assert.Null(tarefa.ClienteId);
        Assert.Equal(StatusExecucao.Sucesso, Assert.Single(await ExecucoesAsync(automacao)).Status);
    }

    // ---------------------------------------------------------------- AUT: histórico de execuções

    [Fact]
    public async Task Historico_filtra_por_status_e_so_vale_para_automacao_da_propria_empresa()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var automacao = await AutomacaoAsync(admin, $"Histórico {marca}", "Negocio", "Criado",
            [Titulo(marca), new { grupo = 0, campoReferencia = "Valor", operador = "Maior", valor = "5000" }],
            [Acao("CriarTarefa", new { titulo = $"Hist {marca}" })]);
        var passa = await NegocioPelaApiAsync(admin, $"Passa {marca}", 9000);
        var barrado = await NegocioPelaApiAsync(admin, $"Barrado {marca}", 100);
        await Api.ProcessarFilaAsync(passa);
        await Api.ProcessarFilaAsync(barrado);

        async Task<JsonElement> Historico(string? status)
            => await LerJsonAsync(await admin.GetAsync($"/api/automacoes/{automacao}/execucoes" + (status is null ? "" : $"?status={status}")));

        Assert.Equal(2, Prop(await Historico(null), "total").GetInt32());
        var sucesso = await Historico("Sucesso");
        Assert.Equal(1, Prop(sucesso, "total").GetInt32());
        Assert.Equal(passa, Prop(Prop(sucesso, "itens")[0], "registroId").GetInt64());
        var filtro = await Historico("FalhaFiltro");
        Assert.Equal(1, Prop(filtro, "total").GetInt32());
        Assert.Equal(barrado, Prop(Prop(filtro, "itens")[0], "registroId").GetInt64());
        Assert.Contains("Filtros não satisfeitos", Prop(Prop(filtro, "itens")[0], "detalhes").GetString());

        await EsperarAsync(await admin.GetAsync($"/api/automacoes/{automacao}/execucoes?status=Inexistente"), HttpStatusCode.UnprocessableEntity);

        using var adminB = await Api.ClienteAsync(Cenario.EmailAdminB);
        await EsperarAsync(await adminB.GetAsync($"/api/automacoes/{automacao}/execucoes"), HttpStatusCode.NotFound);
        await EsperarAsync(await adminB.GetAsync($"/api/automacoes/{automacao}"), HttpStatusCode.NotFound);
    }

    // ---------------------------------------------------------------- AUT: fila "Automações em execução"

    [Fact]
    public async Task Fila_lista_os_itens_com_status_e_gatilho_em_numero_como_a_tela_espera()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var automacao = await AutomacaoAsync(admin, $"Fila {marca}", "Negocio", "Criado", [Titulo(marca)], [Acao("CriarTarefa", new { titulo = $"Fila {marca}" })]);
        var negocio = await NegocioPelaApiAsync(admin, $"Na fila {marca}");

        var antes = await ListaAsync(admin, $"/odata/Automacoes@Fila?$filter=AutomacaoId eq {automacao}");
        var item = Assert.Single(antes);
        Assert.Equal(negocio, Prop(item, "RegistroId").GetInt64());
        // A tela (FilaProcessamento.vue) decodifica estes números pelos mesmos valores dos enums do servidor.
        Assert.Equal(JsonValueKind.Number, Prop(item, "Gatilho").ValueKind);
        Assert.Equal((int)TipoGatilho.Criado, Prop(item, "Gatilho").GetInt32());
        Assert.Equal((int)EntidadeAlvo.Negocio, Prop(item, "EntidadeAlvo").GetInt32());
        Assert.Equal((int)StatusFila.Pendente, Prop(item, "Status").GetInt32());

        await Api.ProcessarFilaAsync(negocio);
        var depois = Assert.Single(await ListaAsync(admin, $"/odata/Automacoes@Fila?$filter=AutomacaoId eq {automacao}"));
        Assert.Equal((int)StatusFila.Concluido, Prop(depois, "Status").GetInt32());
    }

    [Fact]
    public void Numeros_dos_enums_que_a_tela_da_fila_decodifica_nao_mudam()
    {
        // Contrato com AST.Comercial.Web/src/components/admin/automacoes/filaEnums.ts (e o vitest dele).
        Assert.Equal(
            ["Criado", "Editado", "CampoAlterado", "Removido", "EtapaMudou", "StatusMudou", "Concluido", "Vencido", "PropostaCriada", "PropostaAprovada",
             "PropostaEnviada", "PropostaExpirada", "EtiquetaAdicionada", "Periodicamente", "PropostaVisualizada", "PropostaVencendo", "EtiquetaRemovida"],
            Enum.GetValues<TipoGatilho>().OrderBy(g => (int)g).Select(g => g.ToString()));
        Assert.Equal(
            ["Cliente", "Negocio", "Funil", "EtapaFunil", "Atividade", "Produto", "Empresa", "Usuario", "Equipe", "Departamento", "Cargo",
             "Proposta", "ItemProposta", "SecaoProposta", "ParcelaProposta", "PessoaContato"],
            Enum.GetValues<EntidadeAlvo>().OrderBy(g => (int)g).Select(g => g.ToString()));
        Assert.Equal(
            ["Pendente", "EmExecucao", "Concluido", "Falha", "FalhaDefinitiva", "Cancelado"],
            Enum.GetValues<StatusFila>().OrderBy(g => (int)g).Select(g => g.ToString()));
    }

    // ---------------------------------------------------------------- AUT: permissão

    [Fact]
    public async Task Vendedor_nao_ve_fila_nem_historico_nem_catalogo_de_automacoes()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var automacao = await AutomacaoAsync(admin, $"Reservada {marca}", "Negocio", "Criado", [Titulo(marca)], [Acao("CriarTarefa", new { titulo = "x" })]);

        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.GetAsync($"/api/automacoes/{automacao}"), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.GetAsync($"/api/automacoes/{automacao}/execucoes"), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.GetAsync("/odata/Automacoes@Fila"), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.PostAsync($"/api/automacoes/{automacao}/desativar", null), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.DeleteAsync($"/api/automacoes/{automacao}"), HttpStatusCode.Forbidden);
    }
}
