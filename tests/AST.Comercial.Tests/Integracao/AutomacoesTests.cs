using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Automações: cadastro, validação e execução de ponta a ponta (evento → fila → motor → efeito).
/// O processador em segundo plano fica desligado; o teste chama o motor real para os itens da fila.
/// </summary>
public class AutomacoesTests(ApiFixture api) : TesteApi(api)
{
    private static object Automacao(string marca, string gatilho, object[] acoes, decimal? valorMinimo = null) => new
    {
        nome = $"Automação {marca}",
        entidadeAlvo = "Negocio",
        gatilho,
        ativo = true,
        filtros = valorMinimo is null
            ? new object[] { new { grupo = 0, campoReferencia = "Titulo", operador = "Contem", valor = marca } }
            : [new { grupo = 0, campoReferencia = "Titulo", operador = "Contem", valor = marca },
               new { grupo = 0, campoReferencia = "Valor", operador = "Maior", valor = valorMinimo.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) }],
        acoes,
    };

    private async Task<long> CriarNegocioPelaApiAsync(HttpClient http, string titulo, decimal valor)
    {
        var json = await CriarAsync(http, "/odata/Negocios", new { Titulo = titulo, ClienteId = C.ClienteA, FunilId = C.FunilPadrao, EtapaId = C.EtapaPadrao, Valor = valor });
        return IdDe(json);
    }

    [Fact]
    public async Task Catalogo_lista_gatilhos_e_acoes_implementadas()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var texto = await (await admin.GetAsync("/api/automacoes/catalogo")).Content.ReadAsStringAsync();

        Assert.Contains("CriarTarefa", texto);
        Assert.Contains("Criado", texto);
    }

    [Fact]
    public async Task Negocio_criado_que_passa_no_filtro_gera_tarefa()
    {
        var marca = Guid.NewGuid().ToString("N")[..10];
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await EsperarAsync(await admin.PostAsJsonAsync("/api/automacoes", Automacao(marca, "Criado",
            [new { tipo = "CriarTarefa", configuracao = new { titulo = $"Ligar {marca}", tipoAtividadeId = C.TipoLigacao, prazo = 2 } }], valorMinimo: 10000)), HttpStatusCode.Created);

        var grande = await CriarNegocioPelaApiAsync(admin, $"Grande {marca}", 20000);
        var pequeno = await CriarNegocioPelaApiAsync(admin, $"Pequeno {marca}", 500);
        await Api.ProcessarFilaAsync(grande);
        await Api.ProcessarFilaAsync(pequeno);

        var tarefas = await Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.AsNoTracking().Where(a => a.Titulo == $"Ligar {marca}").ToListAsync());
        var tarefa = Assert.Single(tarefas);
        Assert.Equal(grande, tarefa.NegocioId);
        Assert.Equal(C.TipoLigacao, tarefa.TipoAtividadeId);
        Assert.InRange(tarefa.DataVencimento!.Value, DateTime.UtcNow.AddDays(1.9), DateTime.UtcNow.AddDays(2.1));
    }

    [Fact]
    public async Task Acao_de_etiqueta_e_execucao_fica_registrada()
    {
        var marca = Guid.NewGuid().ToString("N")[..10];
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var criada = await admin.PostAsJsonAsync("/api/automacoes", Automacao(marca, "Criado",
            [new { tipo = "AdicionarEtiqueta", configuracao = new { etiquetaId = C.EtiquetaVip } }]));
        await EsperarAsync(criada, HttpStatusCode.Created);
        var automacao = IdDe(await LerJsonAsync(criada));

        var negocio = await CriarNegocioPelaApiAsync(admin, $"Etiquetar {marca}", 100);
        // Entra um item por automação ativa de "negócio criado"; o filtro é avaliado na execução.
        Assert.True(await Api.ProcessarFilaAsync(negocio) >= 1);

        Assert.True(await Api.NoBancoAsync(C.EmpresaA, db => db.EtiquetasRegistro.AnyAsync(e => e.RegistroId == negocio && e.EtiquetaId == C.EtiquetaVip)));
        var execucoes = await LerJsonAsync(await admin.GetAsync($"/api/automacoes/{automacao}/execucoes"));
        Assert.Contains("Sucesso", execucoes.ToString());
    }

    [Fact]
    public async Task Automacao_desativada_nao_dispara()
    {
        var marca = Guid.NewGuid().ToString("N")[..10];
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var criada = await admin.PostAsJsonAsync("/api/automacoes", Automacao(marca, "Criado",
            [new { tipo = "CriarTarefa", configuracao = new { titulo = $"Nunca {marca}" } }]));
        var automacao = IdDe(await LerJsonAsync(criada));
        await EsperarAsync(await admin.PostAsync($"/api/automacoes/{automacao}/desativar", null), HttpStatusCode.OK);

        var negocio = await CriarNegocioPelaApiAsync(admin, $"Desligada {marca}", 100);
        await Api.ProcessarFilaAsync(negocio);

        Assert.False(await Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.AnyAsync(a => a.Titulo == $"Nunca {marca}")));
    }

    [Fact]
    public async Task Automacao_invalida_da_422_com_a_lista_de_erros()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        var resp = await admin.PostAsJsonAsync("/api/automacoes", new
        {
            nome = "", entidadeAlvo = "Negocio", gatilho = "Criado",
            acoes = new[] { new { tipo = "AlterarStatus", configuracao = new { } } },
        });
        await EsperarAsync(resp, HttpStatusCode.UnprocessableEntity);
        Assert.True((await LerJsonAsync(resp)).GetProperty("erros").GetArrayLength() > 0);
    }

    [Fact]
    public async Task Webhook_para_endereco_interno_e_recusado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        var resp = await admin.PostAsJsonAsync("/api/automacoes", Automacao("ssrf", "Criado",
            [new { tipo = "ExecutarWebhook", configuracao = new { url = "http://169.254.169.254/latest/meta-data" } }]));

        await EsperarAsync(resp, HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Vendedor_nao_cria_automacao()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.PostAsJsonAsync("/api/automacoes", Automacao("ana", "Criado",
            [new { tipo = "CriarTarefa", configuracao = new { titulo = "x" } }])), HttpStatusCode.Forbidden);
    }
}
