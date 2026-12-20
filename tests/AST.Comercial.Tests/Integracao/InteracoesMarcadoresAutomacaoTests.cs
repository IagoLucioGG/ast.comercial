using System.Net;
using System.Net.Http.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Condição por fórmula nos filtros da automação, gatilho "Etiqueta adicionada", marcadores por entidade (descrição e
/// "Vale para") e tipos de registro de interação (paridade 5.3, 5.4, 7.3 e 7.4).
/// Cada automação filtra pela marca no título, para não pegar negócios dos outros testes.
/// </summary>
public class InteracoesMarcadoresAutomacaoTests(ApiFixture api) : TesteApi(api)
{
    private static string Marca() => Guid.NewGuid().ToString("N")[..10];

    private static object Acao(string tipo, object? configuracao = null) => new { tipo, configuracao = configuracao ?? new { } };

    private static object Marcador(string marca) => new { grupo = 0, campoReferencia = "Titulo", operador = "Contem", valor = marca };

    private static async Task<HttpResponseMessage> CriarAutomacaoAsync(HttpClient admin, string nome, string entidade, string gatilho, object[] filtros, object[] acoes, bool impedirCascata = false)
        => await admin.PostAsJsonAsync("/api/automacoes", new { nome, entidadeAlvo = entidade, gatilho, ativo = true, impedirCascata, filtros, acoes });

    private static async Task<long> AutomacaoAsync(HttpClient admin, string marca, string gatilho, object[] filtros, object[] acoes, bool impedirCascata = false)
    {
        var resp = await CriarAutomacaoAsync(admin, $"Interações {marca} {gatilho}", "Negocio", gatilho, filtros, acoes, impedirCascata);
        await EsperarAsync(resp, HttpStatusCode.Created);
        return IdDe(await LerJsonAsync(resp));
    }

    private async Task<long> NegocioPelaApiAsync(HttpClient http, string titulo, decimal valor = 1000m)
        => IdDe(await CriarAsync(http, "/odata/Negocios", new { Titulo = titulo, ClienteId = C.ClienteA, FunilId = C.FunilPadrao, EtapaId = C.EtapaPadrao, Valor = valor }));

    private Task<List<Atividade>> TarefasAsync(string titulo)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.IgnoreQueryFilters().AsNoTracking().Where(a => a.Titulo == titulo).ToListAsync());

    private Task<List<ExecucaoAutomacao>> ExecucoesAsync(long automacao)
        => Api.NoBancoAsync(C.EmpresaA, db => db.ExecucoesAutomacao.IgnoreQueryFilters().AsNoTracking().Where(e => e.AutomacaoId == automacao).OrderBy(e => e.Id).ToListAsync());

    private async Task<long> NovaEtiquetaAsync(HttpClient admin, string nome, params string[] valePara)
        => IdDe(await CriarAsync(admin, "/odata/Etiquetas", new { Nome = nome, Cor = "#112233", ValePara = valePara }));

    // ---------------------------------------------------------------- 5.3 condição por fórmula

    [Fact]
    public async Task Condicao_por_formula_verdadeira_executa_e_falsa_nao_executa()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await AutomacaoAsync(admin, marca, "Criado",
            [Marcador(marca), new { grupo = 0, campoReferencia = "Formula", operador = "Formula", valor = "$registro.Valor > 5000 && $cliente.Nome.length > 0" }],
            [Acao("CriarTarefa", new { titulo = $"Fórmula {marca}" })]);

        var grande = await NegocioPelaApiAsync(admin, $"Grande {marca}", 9000);
        var pequeno = await NegocioPelaApiAsync(admin, $"Pequeno {marca}", 100);
        await Api.ProcessarFilaAsync(grande);
        await Api.ProcessarFilaAsync(pequeno);

        var tarefa = Assert.Single(await TarefasAsync($"Fórmula {marca}"));
        Assert.Equal(grande, tarefa.NegocioId);
    }

    [Fact]
    public async Task Condicao_por_formula_mistura_com_filtro_comum_em_outro_bloco_por_OU()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        // Bloco 0: título contém a marca E fórmula falsa. Bloco 1: título contém a marca E valor > 50 (passa).
        await AutomacaoAsync(admin, marca, "Criado",
            [Marcador(marca), new { grupo = 0, campoReferencia = "Formula", operador = "Formula", valor = "false" },
             new { grupo = 1, campoReferencia = "Titulo", operador = "Contem", valor = marca },
             new { grupo = 1, campoReferencia = "Valor", operador = "Maior", valor = "50" }],
            [Acao("CriarTarefa", new { titulo = $"OU {marca}" })]);
        var id = await NegocioPelaApiAsync(admin, $"Negócio {marca}", 100);
        await Api.ProcessarFilaAsync(id);
        Assert.Single(await TarefasAsync($"OU {marca}"));
    }

    [Fact]
    public async Task Condicao_por_formula_com_erro_conta_como_falsa_e_registra_a_mensagem()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var automacao = await AutomacaoAsync(admin, marca, "Criado",
            [Marcador(marca), new { grupo = 0, campoReferencia = "Formula", operador = "Formula", valor = "$registro.NaoExisteMesmo.Valor > 1" }],
            [Acao("CriarTarefa", new { titulo = $"Erro {marca}" })]);

        var id = await NegocioPelaApiAsync(admin, $"Negócio {marca}", 100);
        await Api.ProcessarFilaAsync(id);

        Assert.Empty(await TarefasAsync($"Erro {marca}"));
        var execucao = Assert.Single(await ExecucoesAsync(automacao));
        Assert.Equal(StatusExecucao.FalhaFiltro, execucao.Status);
        Assert.Contains("fórmula", execucao.Erro ?? "", StringComparison.OrdinalIgnoreCase);
        Assert.Contains("errosFormula", execucao.Detalhes ?? "");
    }

    [Fact]
    public async Task Condicao_por_formula_com_repeticao_sem_fim_estoura_o_tempo_e_conta_como_falsa()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var automacao = await AutomacaoAsync(admin, marca, "Criado",
            [Marcador(marca), new { grupo = 0, campoReferencia = "Formula", operador = "Formula", valor = "while (true) {} return true" }],
            [Acao("CriarTarefa", new { titulo = $"Laço {marca}" })]);
        var id = await NegocioPelaApiAsync(admin, $"Negócio {marca}", 100);
        await Api.ProcessarFilaAsync(id);
        Assert.Empty(await TarefasAsync($"Laço {marca}"));
        Assert.Equal(StatusExecucao.FalhaFiltro, Assert.Single(await ExecucoesAsync(automacao)).Status);
    }

    [Fact]
    public async Task Formula_de_condicao_com_sintaxe_invalida_ou_vazia_e_recusada_ao_salvar()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        foreach (var formula in new[] { "$registro.Valor >", "", "(((" })
        {
            var resp = await CriarAutomacaoAsync(admin, "Fórmula ruim", "Negocio", "Criado",
                [new { grupo = 0, campoReferencia = "Formula", operador = "Formula", valor = formula }],
                [Acao("CriarTarefa", new { titulo = "x" })]);
            var erro = await EsperarAsync(resp, HttpStatusCode.UnprocessableEntity);
            Assert.Contains("Filtro 1", erro);
        }
    }

    [Fact]
    public async Task Formula_de_condicao_aparece_no_catalogo_como_operador()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var texto = await (await admin.GetAsync("/api/automacoes/catalogo")).Content.ReadAsStringAsync();
        Assert.Contains("\"Formula\"", texto);
        Assert.Contains("EtiquetaAdicionada", texto);
        Assert.Contains("EtiquetaRemovida", texto);
        Assert.Contains("EtiquetaId", texto);
    }

    // ---------------------------------------------------------------- 5.4 etiqueta adicionada / removida

    [Fact]
    public async Task Etiqueta_adicionada_pela_tela_dispara_so_para_a_etiqueta_do_filtro()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var alvo = await NovaEtiquetaAsync(admin, Unico("Alvo"));
        var outra = await NovaEtiquetaAsync(admin, Unico("Outra"));
        var automacao = await AutomacaoAsync(admin, marca, "EtiquetaAdicionada",
            [Marcador(marca), new { grupo = 0, campoReferencia = "EtiquetaId", operador = "Igual", valor = alvo.ToString() }],
            [Acao("CriarTarefa", new { titulo = $"Etiquetado {marca}" })]);
        var negocio = await NegocioPelaApiAsync(admin, $"Negócio {marca}");
        await Api.ProcessarFilaAsync(negocio);

        // Outra etiqueta: o evento entra na fila, mas o filtro barra.
        await EsperarAsync(await admin.PutAsJsonAsync($"/api/negocios/{negocio}/etiquetas", new { etiquetaIds = new[] { outra } }), HttpStatusCode.OK);
        await Api.ProcessarFilaAsync(negocio);
        Assert.Empty(await TarefasAsync($"Etiquetado {marca}"));

        // A etiqueta do filtro (junto da outra, que já estava): dispara uma vez, só pela nova.
        await EsperarAsync(await admin.PutAsJsonAsync($"/api/negocios/{negocio}/etiquetas", new { etiquetaIds = new[] { outra, alvo } }), HttpStatusCode.OK);
        await Api.ProcessarFilaAsync(negocio);
        Assert.Single(await TarefasAsync($"Etiquetado {marca}"));

        // Repetir o mesmo conjunto não é adicionar de novo.
        await EsperarAsync(await admin.PutAsJsonAsync($"/api/negocios/{negocio}/etiquetas", new { etiquetaIds = new[] { outra, alvo } }), HttpStatusCode.OK);
        Assert.Equal(0, await Api.ProcessarFilaAsync(negocio));
        var execucoes = await ExecucoesAsync(automacao);
        Assert.Equal(2, execucoes.Count);
        Assert.Equal(StatusExecucao.Sucesso, execucoes[1].Status);
    }

    [Fact]
    public async Task Etiqueta_removida_pela_tela_dispara_o_gatilho_de_remocao()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var etiqueta = await NovaEtiquetaAsync(admin, Unico("Sai"));
        await AutomacaoAsync(admin, marca, "EtiquetaRemovida",
            [Marcador(marca), new { grupo = 0, campoReferencia = "EtiquetaId", operador = "Igual", valor = etiqueta.ToString() }],
            [Acao("CriarTarefa", new { titulo = $"Retirada {marca}" })]);
        var negocio = await NegocioPelaApiAsync(admin, $"Negócio {marca}");
        await EsperarAsync(await admin.PutAsJsonAsync($"/api/negocios/{negocio}/etiquetas", new { etiquetaIds = new[] { etiqueta } }), HttpStatusCode.OK);
        await Api.ProcessarFilaAsync(negocio);
        Assert.Empty(await TarefasAsync($"Retirada {marca}"));

        await EsperarAsync(await admin.PutAsJsonAsync($"/api/negocios/{negocio}/etiquetas", new { etiquetaIds = Array.Empty<long>() }), HttpStatusCode.OK);
        await Api.ProcessarFilaAsync(negocio);
        Assert.Single(await TarefasAsync($"Retirada {marca}"));
    }

    [Fact]
    public async Task Etiqueta_adicionada_pela_automacao_dispara_outra_e_respeita_impedir_cascata()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var etiqueta = await NovaEtiquetaAsync(admin, Unico("Cascata"));
        await AutomacaoAsync(admin, marca, "Criado", [Marcador(marca)], [Acao("AdicionarEtiqueta", new { etiquetaId = etiqueta })]);
        var filtros = new object[] { Marcador(marca), new { grupo = 0, campoReferencia = "EtiquetaId", operador = "Igual", valor = etiqueta.ToString() } };
        var livre = await AutomacaoAsync(admin, marca + "a", "EtiquetaAdicionada", filtros, [Acao("CriarTarefa", new { titulo = $"Livre {marca}" })]);
        var bloqueada = await AutomacaoAsync(admin, marca + "b", "EtiquetaAdicionada", filtros, [Acao("CriarTarefa", new { titulo = $"Bloqueada {marca}" })], impedirCascata: true);

        var negocio = await NegocioPelaApiAsync(admin, $"Negócio {marca}");
        Assert.True(await Api.ProcessarFilaAsync(negocio) >= 1);   // "Criado": a automação aplica a etiqueta
        await Api.ProcessarFilaAsync(negocio);                      // "Etiqueta adicionada" (origem: automação)

        Assert.Single(await TarefasAsync($"Livre {marca}"));
        Assert.Empty(await TarefasAsync($"Bloqueada {marca}"));
        Assert.Empty(await ExecucoesAsync(bloqueada));
        Assert.Single(await ExecucoesAsync(livre));
    }

    [Fact]
    public async Task Automacao_de_etiqueta_adicionada_nao_dispara_a_si_mesma()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var gatilho = await NovaEtiquetaAsync(admin, Unico("Gatilho"));
        var efeito = await NovaEtiquetaAsync(admin, Unico("Efeito"));
        var automacao = await AutomacaoAsync(admin, marca, "EtiquetaAdicionada", [Marcador(marca)], [Acao("AdicionarEtiqueta", new { etiquetaId = efeito })]);

        var negocio = await NegocioPelaApiAsync(admin, $"Negócio {marca}");
        await EsperarAsync(await admin.PutAsJsonAsync($"/api/negocios/{negocio}/etiquetas", new { etiquetaIds = new[] { gatilho } }), HttpStatusCode.OK);
        Assert.True(await Api.ProcessarFilaAsync(negocio) >= 1);
        await Api.ProcessarFilaAsync(negocio);
        Assert.Single(await ExecucoesAsync(automacao));   // o evento gerado por ela mesma não a dispara de novo
        Assert.True(await Api.NoBancoAsync(C.EmpresaA, db => db.EtiquetasRegistro.AnyAsync(e => e.RegistroId == negocio && e.EtiquetaId == efeito)));
    }

    // ---------------------------------------------------------------- 7.4 marcadores por entidade

    [Fact]
    public async Task Etiqueta_guarda_descricao_e_vale_para_e_recusa_entidade_invalida()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var criada = await CriarAsync(admin, "/odata/Etiquetas",
            new { Nome = Unico("Descrita"), Cor = "#abcdef", Descricao = "  Clientes quentes  ", ValePara = new[] { "Cliente", "cliente", "Negocio" } });
        var id = IdDe(criada);
        var gravada = await Api.NoBancoAsync(C.EmpresaA, db => db.Etiquetas.AsNoTracking().SingleAsync(e => e.Id == id));
        Assert.Equal("Clientes quentes", gravada.Descricao);
        Assert.Equal(["Cliente", "Negocio"], gravada.ValePara);

        // Vazio = todas (as existentes não mudam).
        var vip = await Api.NoBancoAsync(C.EmpresaA, db => db.Etiquetas.AsNoTracking().SingleAsync(e => e.Id == C.EtiquetaVip));
        Assert.Empty(vip.ValePara);

        await EsperarAsync(await PatchAsync(admin, $"/odata/Etiquetas({id})", new { ValePara = new[] { "Funil" } }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Etiquetas({id})", new { ValePara = Array.Empty<string>() }), HttpStatusCode.OK);
        Assert.Empty((await Api.NoBancoAsync(C.EmpresaA, db => db.Etiquetas.AsNoTracking().SingleAsync(e => e.Id == id))).ValePara);
    }

    [Fact]
    public async Task Etiqueta_fora_da_entidade_e_recusada_pela_tela()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var soCliente = await NovaEtiquetaAsync(admin, Unico("SoCliente"), "Cliente");
        var negocio = await NegocioPelaApiAsync(admin, "Etiqueta fora da entidade");

        var erro = await EsperarAsync(await admin.PutAsJsonAsync($"/api/negocios/{negocio}/etiquetas", new { etiquetaIds = new[] { soCliente } }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("não vale para", erro);
        Assert.False(await Api.NoBancoAsync(C.EmpresaA, db => db.EtiquetasRegistro.AnyAsync(e => e.RegistroId == negocio)));

        var doNegocio = await NovaEtiquetaAsync(admin, Unico("DoNegocio"), "Negocio");
        await EsperarAsync(await admin.PutAsJsonAsync($"/api/negocios/{negocio}/etiquetas", new { etiquetaIds = new[] { doNegocio, C.EtiquetaVip } }), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Etiqueta_fora_da_entidade_e_recusada_ao_salvar_e_ao_executar_a_automacao()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var soCliente = await NovaEtiquetaAsync(admin, Unico("SoCliente"), "Cliente");
        var recusada = await CriarAutomacaoAsync(admin, $"Recusada {marca}", "Negocio", "Criado", [Marcador(marca)], [Acao("AdicionarEtiqueta", new { etiquetaId = soCliente })]);
        Assert.Contains("não vale para", await EsperarAsync(recusada, HttpStatusCode.UnprocessableEntity));

        // A etiqueta valia para o negócio quando a automação foi salva; o administrador restringiu depois.
        var etiqueta = await NovaEtiquetaAsync(admin, Unico("Restringida"), "Negocio");
        var automacao = await AutomacaoAsync(admin, marca, "Criado", [Marcador(marca)], [Acao("AdicionarEtiqueta", new { etiquetaId = etiqueta })]);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Etiquetas({etiqueta})", new { ValePara = new[] { "Cliente" } }), HttpStatusCode.OK);

        var negocio = await NegocioPelaApiAsync(admin, $"Negócio {marca}");
        await Api.ProcessarFilaAsync(negocio);

        Assert.False(await Api.NoBancoAsync(C.EmpresaA, db => db.EtiquetasRegistro.AnyAsync(e => e.RegistroId == negocio && e.EtiquetaId == etiqueta)));
        var execucao = Assert.Single(await ExecucoesAsync(automacao));
        Assert.Equal(StatusExecucao.Falha, execucao.Status);
        Assert.Contains("não vale para", execucao.Erro);
    }

    // ---------------------------------------------------------------- 7.3 tipos de registro de interação

    [Fact]
    public async Task Empresa_tem_os_tipos_iniciais_de_interacao_com_nota_como_padrao()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var tipos = await ListaAsync(admin, "/odata/TiposInteracao");
        var nomes = tipos.Select(t => Prop(t, "Nome").GetString()).ToList();
        Assert.Contains("Ligação feita", nomes);
        Assert.Contains("Visita", nomes);
        Assert.Contains("WhatsApp", nomes);
        var padrao = Assert.Single(tipos, t => Prop(t, "Padrao").GetBoolean());
        Assert.Equal("Nota", Prop(padrao, "Nome").GetString());

        // Leitura liberada para quem usa o sistema (a timeline mostra o tipo).
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.GetAsync("/odata/TiposInteracao"), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Acao_criar_registro_de_interacao_grava_o_tipo_configurado_ou_o_padrao()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var visita = await Api.NoBancoAsync(C.EmpresaA, db => db.TiposInteracao.AsNoTracking().Where(t => t.Nome == "Visita").Select(t => t.Id).SingleAsync());
        var padrao = await Api.NoBancoAsync(C.EmpresaA, db => db.TiposInteracao.AsNoTracking().Where(t => t.Padrao).Select(t => t.Id).SingleAsync());
        await AutomacaoAsync(admin, marca, "Criado", [Marcador(marca)],
            [Acao("CriarRegistroInteracao", new { descricao = $"Visita agendada {marca}", tipoInteracaoId = visita }),
             Acao("CriarRegistroInteracao", new { descricao = $"Sem tipo {marca}" })]);
        var negocio = await NegocioPelaApiAsync(admin, $"Negócio {marca}");
        await Api.ProcessarFilaAsync(negocio);

        var registros = await Api.NoBancoAsync(C.EmpresaA, db => db.RegistrosAlteracao.AsNoTracking()
            .Where(r => r.Acao == "AutomacaoExecutada" && r.RegistroId == negocio).ToListAsync());
        Assert.Equal(visita, Assert.Single(registros, r => r.Titulo == $"Visita agendada {marca}").TipoInteracaoId);
        Assert.Equal(padrao, Assert.Single(registros, r => r.Titulo == $"Sem tipo {marca}").TipoInteracaoId);

        // A timeline lê o tipo pelo OData do histórico.
        var linhas = await ListaAsync(admin, $"/odata/RegistrosAlteracao?$filter=EntidadeAlvo eq 'Negocio' and RegistroId eq {negocio} and TipoInteracaoId eq {visita}");
        Assert.Single(linhas);
    }

    [Fact]
    public async Task Acao_de_interacao_recusa_tipo_de_outra_empresa()
    {
        var marca = Marca();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var deOutraEmpresa = await Api.NoBancoAsync(C.EmpresaB, db => db.TiposInteracao.AsNoTracking().Where(t => t.EmpresaId == C.EmpresaB).Select(t => t.Id).FirstAsync());
        var resp = await CriarAutomacaoAsync(admin, $"Tipo alheio {marca}", "Negocio", "Criado", [Marcador(marca)],
            [Acao("CriarRegistroInteracao", new { descricao = "x", tipoInteracaoId = deOutraEmpresa })]);
        await EsperarAsync(resp, HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Migracao_converte_os_registros_existentes_para_o_tipo_padrao_sem_duplicar_tipos()
    {
        var titulo = $"Antigo {Marca()}";
        long idRegistro = 0;
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var r = new RegistroAlteracao
            {
                EmpresaId = C.EmpresaA, Usuario = "Automação", Acao = "AutomacaoExecutada", EntidadeAlvo = EntidadeAlvo.Negocio, RegistroId = 1, Titulo = titulo,
            };
            db.RegistrosAlteracao.Add(r);
            await db.SaveChangesAsync();
            idRegistro = r.Id;
            Assert.Null(r.TipoInteracaoId);
        });
        var antes = await Api.NoBancoAsync(C.EmpresaA, db => db.TiposInteracao.IgnoreQueryFilters().CountAsync());

        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            await db.Database.ExecuteSqlRawAsync(Infrastructure.Data.Migrations.InteracoesMarcadoresAutomacao.SqlTiposIniciais);
            await db.Database.ExecuteSqlRawAsync(Infrastructure.Data.Migrations.InteracoesMarcadoresAutomacao.SqlConverterRegistros);
        });

        Assert.Equal(antes, await Api.NoBancoAsync(C.EmpresaA, db => db.TiposInteracao.IgnoreQueryFilters().CountAsync()));
        var padrao = await Api.NoBancoAsync(C.EmpresaA, db => db.TiposInteracao.AsNoTracking().Where(t => t.Padrao).Select(t => t.Id).SingleAsync());
        var convertido = await Api.NoBancoAsync(C.EmpresaA, db => db.RegistrosAlteracao.AsNoTracking().Where(r => r.Id == idRegistro).Select(r => r.TipoInteracaoId).SingleAsync());
        Assert.Equal(padrao, convertido);
    }

    [Fact]
    public async Task Migracao_cria_os_tipos_para_empresa_sem_nenhum_e_converte_a_acao_com_tipo_em_texto()
    {
        long empresa = 0;
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var e = new Empresa { Nome = Unico("Empresa sem tipos"), RazaoSocial = "Sem tipos Ltda", Email = $"{Marca()}@semtipos.teste", Ativo = true };
            db.Empresas.Add(e);
            await db.SaveChangesAsync();
            empresa = e.Id;
        });
        long acaoId = 0;
        await Api.NoBancoAsync(empresa, async db =>
        {
            var auto = new Automacao { EmpresaId = empresa, Nome = "Antiga", EntidadeAlvo = EntidadeAlvo.Negocio, Gatilho = TipoGatilho.Criado, Ativo = true };
            auto.Acoes.Add(new AcaoAutomacao { EmpresaId = empresa, Ordem = 0, Tipo = TipoAcao.CriarRegistroInteracao, Configuracao = "{\"descricao\":\"x\",\"tipo\":\"visita\"}" });
            db.Automacoes.Add(auto);
            await db.SaveChangesAsync();
            acaoId = auto.Acoes.Single().Id;
        });

        await Api.NoBancoAsync(empresa, async db =>
        {
            await db.Database.ExecuteSqlRawAsync(Infrastructure.Data.Migrations.InteracoesMarcadoresAutomacao.SqlTiposIniciais);
            await db.Database.ExecuteSqlRawAsync(Infrastructure.Data.Migrations.InteracoesMarcadoresAutomacao.SqlConverterAcoes);
        });

        await Api.NoBancoAsync(empresa, async db =>
        {
            var tipos = await db.TiposInteracao.IgnoreQueryFilters().Where(t => t.EmpresaId == empresa).ToListAsync();
            Assert.Equal(6, tipos.Count);
            Assert.Equal("Nota", Assert.Single(tipos, t => t.Padrao).Nome);
            var visita = tipos.Single(t => t.Nome == "Visita").Id;
            var config = await db.AcoesAutomacao.IgnoreQueryFilters().Where(a => a.Id == acaoId).Select(a => a.Configuracao).SingleAsync();
            Assert.Contains($"\"tipoInteracaoId\": {visita}", config);
            Assert.DoesNotContain("\"tipo\":", config);
        });
    }

    [Fact]
    public async Task Cadastro_de_tipos_de_interacao_cria_edita_troca_o_padrao_e_exclui_movendo_os_registros()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var criado = await CriarAsync(admin, "/odata/AdminCadastros/tipos-interacao", new { nome = Unico("Pós-venda"), icone = "mdi-phone-outline", cor = "#123456", ordem = 9 }, HttpStatusCode.OK);
        var id = Prop(criado, "id").GetInt64();
        Assert.Equal("mdi-phone-outline", Prop(criado, "icone").GetString());
        await EsperarAsync(await PatchAsync(admin, $"/odata/AdminCadastros/tipos-interacao/{id}", new { nome = "Pós-venda 2", cor = "#654321" }), HttpStatusCode.OK);
        await EsperarAsync(await admin.PostAsync("/odata/AdminCadastros/tipos-interacao", Json(new { nome = "Ícone ruim", icone = "x" })), HttpStatusCode.UnprocessableEntity);

        // Tipo em uso: ao excluir, os registros passam para o padrão.
        long registro = 0;
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var r = new RegistroAlteracao { EmpresaId = C.EmpresaA, Usuario = "Automação", Acao = "AutomacaoExecutada", EntidadeAlvo = EntidadeAlvo.Negocio, RegistroId = 1, TipoInteracaoId = id };
            db.RegistrosAlteracao.Add(r);
            await db.SaveChangesAsync();
            registro = r.Id;
        });
        await EsperarAsync(await admin.DeleteAsync($"/odata/AdminCadastros/tipos-interacao/{id}"), HttpStatusCode.NoContent);
        var padrao = await Api.NoBancoAsync(C.EmpresaA, db => db.TiposInteracao.AsNoTracking().Where(t => t.Padrao).Select(t => t.Id).SingleAsync());
        Assert.Equal(padrao, await Api.NoBancoAsync(C.EmpresaA, db => db.RegistrosAlteracao.AsNoTracking().Where(r => r.Id == registro).Select(r => r.TipoInteracaoId).SingleAsync()));

        // O padrão não se exclui.
        await EsperarAsync(await admin.DeleteAsync($"/odata/AdminCadastros/tipos-interacao/{padrao}"), HttpStatusCode.UnprocessableEntity);
    }
}
