using System.Net;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Metas personalizadas (paridade 9.5): entidade, agregação, campo de data, filtros e período no fuso da conta.</summary>
public class MetasPersonalizadasTests(ApiFixture api) : TesteApi(api)
{
    // Período fixo no passado (a série só tem pontos até hoje): dados de outros testes não entram, e cada teste usa um funil só dele.
    private const string Inicio = "2025-03-01T00:00:00Z";
    private const string Fim = "2025-03-31T23:59:59.999Z";

    private static DateTime Em(string iso) => DateTime.Parse(iso, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);

    private Task<(long Funil, long Etapa)> NovoFunilAsync()
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var funil = new Funil { EmpresaId = C.EmpresaA, Nome = Unico("Funil meta"), Ordem = 90 };
            db.Funis.Add(funil);
            await db.SaveChangesAsync();
            var etapa = new EtapaFunil { EmpresaId = C.EmpresaA, FunilId = funil.Id, Nome = "Única", Ordem = 1 };
            db.EtapasFunil.Add(etapa);
            await db.SaveChangesAsync();
            return (funil.Id, etapa.Id);
        });

    private Task<long> GanhoAsync((long Funil, long Etapa) f, string fechadoEm, decimal? valor, long? moeda = null, long? responsavel = null)
        => NovoNegocioAsync(responsavel ?? C.Fabio, valor, "Meta personalizada", f.Funil, moeda, n =>
        {
            n.EtapaId = f.Etapa;
            n.StatusId = C.StatusGanho;
            n.FechadoEm = Em(fechadoEm);
        });

    private static string Filtros(params object[] filtros) => JsonSerializer.Serialize(filtros);

    private async Task<JsonElement> MetaAsync(Dictionary<string, object?> definicao)
    {
        var corpo = new Dictionary<string, object?>
        {
            ["Nome"] = Unico("Meta"), ["Metrica"] = "Personalizada", ["Alvo"] = 100, ["Inicio"] = Inicio, ["Fim"] = Fim,
        };
        foreach (var (k, v) in definicao) corpo[k] = v;
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var criada = await admin.PostAsync("/odata/Metas", Json(corpo));
        await EsperarAsync(criada, HttpStatusCode.Created);
        var id = IdDe(await LerJsonAsync(criada));
        var resp = await admin.GetAsync($"/api/metas/progresso?inicio={Inicio}&fim={Fim}");
        await EsperarAsync(resp, HttpStatusCode.OK);
        return (await LerJsonAsync(resp)).EnumerateArray().Single(m => m.GetProperty("id").GetInt64() == id);
    }

    private static decimal Realizado(JsonElement meta) => meta.GetProperty("realizado").GetDecimal();

    [Fact]
    public async Task Contagem_filtra_por_situacao_e_etiqueta()
    {
        var f = await NovoFunilAsync();
        var a = await GanhoAsync(f, "2025-03-10T12:00:00Z", 100m);
        await GanhoAsync(f, "2025-03-11T12:00:00Z", 100m);
        await GanhoAsync(f, "2025-03-12T12:00:00Z", 100m);
        await NovoNegocioAsync(C.Fabio, 100m, "Aberto", f.Funil, ajuste: n => n.EtapaId = f.Etapa); // aberto: fora do filtro de situação
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            db.EtiquetasRegistro.Add(new EtiquetaRegistro { EmpresaId = C.EmpresaA, EtiquetaId = C.EtiquetaVip, RegistroId = a, EntidadeAlvo = EntidadeAlvo.Negocio });
            await db.SaveChangesAsync();
        });
        var ganhos = Filtros(new { campo = "Situacao", operador = "eq", valor = "Ganho" });
        var todos = await MetaAsync(new() { ["Entidade"] = "Negocio", ["Agregacao"] = "Contagem", ["CampoData"] = "FechadoEm", ["FunilId"] = f.Funil, ["FiltrosJson"] = ganhos, ["Cor"] = "#22C55E" });
        Assert.Equal(3m, Realizado(todos));
        Assert.Equal("#22c55e", todos.GetProperty("cor").GetString());
        Assert.Equal("Personalizada", todos.GetProperty("metrica").GetString());
        var vip = await MetaAsync(new()
        {
            ["Entidade"] = "Negocio", ["Agregacao"] = "Contagem", ["CampoData"] = "FechadoEm", ["FunilId"] = f.Funil,
            ["FiltrosJson"] = Filtros(new { campo = "Situacao", operador = "eq", valor = "Ganho" }, new { campo = "Etiqueta", operador = "eq", valor = C.EtiquetaVip }),
        });
        Assert.Equal(1m, Realizado(vip));
        var semVip = await MetaAsync(new()
        {
            ["Entidade"] = "Negocio", ["Agregacao"] = "Contagem", ["CampoData"] = "FechadoEm", ["FunilId"] = f.Funil,
            ["FiltrosJson"] = Filtros(new { campo = "Situacao", operador = "eq", valor = "Ganho" }, new { campo = "Etiqueta", operador = "ne", valor = C.EtiquetaVip }),
        });
        Assert.Equal(2m, Realizado(semVip));
    }

    [Fact]
    public async Task Soma_de_valor_respeita_a_moeda_da_meta()
    {
        var f = await NovoFunilAsync();
        await GanhoAsync(f, "2025-03-10T12:00:00Z", 3000m);                       // sem moeda: conta na moeda padrão (BRL)
        await GanhoAsync(f, "2025-03-11T12:00:00Z", 2000m, C.MoedaBrl);
        await GanhoAsync(f, "2025-03-12T12:00:00Z", 7000m, C.MoedaUsd);           // outra moeda: fora
        await NovoNegocioAsync(C.Fabio, 9000m, "Aberto", f.Funil, C.MoedaBrl, n => n.EtapaId = f.Etapa);
        var meta = await MetaAsync(new()
        {
            ["Entidade"] = "Negocio", ["Agregacao"] = "Soma", ["CampoValor"] = "Valor", ["CampoData"] = "FechadoEm", ["FunilId"] = f.Funil,
            ["MoedaId"] = C.MoedaBrl, ["Alvo"] = 10000,
            ["FiltrosJson"] = Filtros(new { campo = "Situacao", operador = "eq", valor = "Ganho" }),
        });
        Assert.Equal(5000m, Realizado(meta));
        Assert.Equal(50m, meta.GetProperty("percentual").GetDecimal());
        Assert.Equal(C.MoedaBrl, meta.GetProperty("moedaId").GetInt64());
        var usd = await MetaAsync(new()
        {
            ["Entidade"] = "Negocio", ["Agregacao"] = "Soma", ["CampoValor"] = "Valor", ["CampoData"] = "FechadoEm", ["FunilId"] = f.Funil,
            ["MoedaId"] = C.MoedaUsd, ["FiltrosJson"] = Filtros(new { campo = "Situacao", operador = "eq", valor = "Ganho" }),
        });
        Assert.Equal(7000m, Realizado(usd));
    }

    [Fact]
    public async Task Media_ignora_registros_sem_valor()
    {
        var f = await NovoFunilAsync();
        await GanhoAsync(f, "2025-03-05T12:00:00Z", 1000m, C.MoedaBrl);
        await GanhoAsync(f, "2025-03-06T12:00:00Z", 2000m, C.MoedaBrl);
        await GanhoAsync(f, "2025-03-20T12:00:00Z", 6000m, C.MoedaBrl);
        await GanhoAsync(f, "2025-03-21T12:00:00Z", null, C.MoedaBrl);
        var meta = await MetaAsync(new()
        {
            ["Entidade"] = "Negocio", ["Agregacao"] = "Media", ["CampoValor"] = "Valor", ["CampoData"] = "FechadoEm", ["FunilId"] = f.Funil,
            ["MoedaId"] = C.MoedaBrl, ["Alvo"] = 3000,
        });
        Assert.Equal(3000m, Realizado(meta));
        Assert.Equal(100m, meta.GetProperty("percentual").GetDecimal());
        var serie = meta.GetProperty("serie").EnumerateArray().ToList();
        Assert.Equal(1000m, serie[4].GetProperty("acumulado").GetDecimal());   // dia 5: média de 1000
        Assert.Equal(1500m, serie[5].GetProperty("acumulado").GetDecimal());   // dia 6: média de 1000 e 2000
    }

    [Fact]
    public async Task Campo_personalizado_monetario_soma_e_filtra()
    {
        var f = await NovoFunilAsync();
        var campoId = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var campo = new Campo { EmpresaId = C.EmpresaA, Nome = Unico("Comissão meta"), Tipo = TipoCampo.Moeda, EntidadeAlvo = EntidadeAlvo.Negocio, Visivel = true, Ativo = true };
            campo.GerarChave();
            db.Campos.Add(campo);
            await db.SaveChangesAsync();
            return campo.Id;
        });
        var ids = new[]
        {
            await GanhoAsync(f, "2025-03-10T12:00:00Z", 100m, C.MoedaBrl),
            await GanhoAsync(f, "2025-03-11T12:00:00Z", 100m, C.MoedaBrl),
            await GanhoAsync(f, "2025-03-12T12:00:00Z", 100m, C.MoedaBrl),
            await GanhoAsync(f, "2025-03-13T12:00:00Z", 100m, C.MoedaUsd),
        };
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var comissoes = new[] { 50m, 150m, 300m, 999m };
            for (var i = 0; i < ids.Length; i++)
                db.ValoresCampo.Add(new ValorCampo { EmpresaId = C.EmpresaA, CampoId = campoId, CampoChave = $"c{campoId}", RegistroId = ids[i], EntidadeAlvo = EntidadeAlvo.Negocio, ValorDecimal = comissoes[i] });
            await db.SaveChangesAsync();
        });
        var chave = $"Campo:{campoId}";
        var soma = await MetaAsync(new()
        {
            ["Entidade"] = "Negocio", ["Agregacao"] = "Soma", ["CampoValor"] = chave, ["CampoData"] = "FechadoEm", ["FunilId"] = f.Funil, ["MoedaId"] = C.MoedaBrl,
        });
        Assert.Equal(500m, Realizado(soma)); // 50 + 150 + 300; a de USD fica fora
        var filtrada = await MetaAsync(new()
        {
            ["Entidade"] = "Negocio", ["Agregacao"] = "Contagem", ["CampoData"] = "FechadoEm", ["FunilId"] = f.Funil,
            ["FiltrosJson"] = Filtros(new { campo = chave, operador = "gte", valor = 100 }),
        });
        Assert.Equal(3m, Realizado(filtrada)); // 150, 300 e 999
    }

    [Fact]
    public async Task Periodo_usa_o_fuso_da_conta()
    {
        var f = await NovoFunilAsync();
        // Conta em America/Sao_Paulo (-03:00): março vai de 01/03 03:00Z até 01/04 02:59:59Z.
        await GanhoAsync(f, "2025-03-01T02:59:59Z", 10m); // 28/02 23:59 local: fora
        await GanhoAsync(f, "2025-03-01T03:00:00Z", 10m); // 01/03 00:00 local: dentro
        await GanhoAsync(f, "2025-04-01T02:59:59Z", 10m); // 31/03 23:59 local: dentro
        await GanhoAsync(f, "2025-04-01T03:00:00Z", 10m); // 01/04 00:00 local: fora
        var meta = await MetaAsync(new() { ["Entidade"] = "Negocio", ["Agregacao"] = "Contagem", ["CampoData"] = "FechadoEm", ["FunilId"] = f.Funil });
        Assert.Equal(2m, Realizado(meta));
        var serie = meta.GetProperty("serie").EnumerateArray().ToList();
        Assert.Equal(31, serie.Count);
        Assert.Equal(1m, serie[0].GetProperty("acumulado").GetDecimal());   // o ganho das 03:00Z cai no dia 1 local
        Assert.Equal(2m, serie[30].GetProperty("acumulado").GetDecimal());  // o das 02:59:59Z de abril ainda é dia 31
    }

    [Fact]
    public async Task Atividades_concluidas_filtradas_por_tipo()
    {
        var f = await NovoFunilAsync();
        var negocio = await NovoNegocioAsync(C.Fabio, 10m, "Com atividades", f.Funil, ajuste: n => n.EtapaId = f.Etapa);
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            Atividade Nova(long tipo, string quando, long? responsavel) => new()
            {
                EmpresaId = C.EmpresaA, Titulo = "Meta", TipoAtividadeId = tipo, NegocioId = negocio, ResponsavelId = responsavel,
                Concluida = true, ConcluidaEm = Em(quando),
            };
            db.Atividades.AddRange(Nova(C.TipoLigacao, "2025-03-10T12:00:00Z", C.Fabio), Nova(C.TipoLigacao, "2025-03-11T12:00:00Z", C.Caio),
                Nova(C.TipoTarefa, "2025-03-12T12:00:00Z", C.Fabio), Nova(C.TipoLigacao, "2025-05-01T12:00:00Z", C.Fabio));
            await db.SaveChangesAsync();
        });
        var ligacoes = await MetaAsync(new()
        {
            ["Entidade"] = "Atividade", ["Agregacao"] = "Contagem", ["CampoData"] = "ConcluidaEm", ["FunilId"] = f.Funil,
            ["FiltrosJson"] = Filtros(new { campo = "Tipo", operador = "eq", valor = C.TipoLigacao }),
        });
        Assert.Equal(2m, Realizado(ligacoes));
        var doFabio = await MetaAsync(new()
        {
            ["Entidade"] = "Atividade", ["Agregacao"] = "Contagem", ["CampoData"] = "ConcluidaEm", ["FunilId"] = f.Funil, ["UsuarioId"] = C.Fabio,
            ["FiltrosJson"] = Filtros(new { campo = "Tipo", operador = "eq", valor = C.TipoLigacao }),
        });
        Assert.Equal(1m, Realizado(doFabio));
    }

    [Fact]
    public async Task Metas_antigas_continuam_sem_definicao_personalizada()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var criada = await admin.PostAsync("/odata/Metas", Json(new
        {
            Nome = Unico("Antiga"), Metrica = "QuantidadeGanhos", Alvo = 5, Inicio, Fim,
            Entidade = "Negocio", Agregacao = "Soma", CampoData = "CriadoEm", // ignorados: não é personalizada
        }));
        await EsperarAsync(criada, HttpStatusCode.Created);
        var resp = await admin.GetAsync($"/api/metas/progresso?inicio={Inicio}&fim={Fim}");
        var id = IdDe(await LerJsonAsync(criada));
        var meta = (await LerJsonAsync(resp)).EnumerateArray().Single(m => m.GetProperty("id").GetInt64() == id);
        Assert.Equal(JsonValueKind.Null, meta.GetProperty("entidade").ValueKind);
        Assert.Equal("QuantidadeGanhos", meta.GetProperty("metrica").GetString());
    }

    [Fact]
    public async Task Definicao_invalida_e_recusada()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        async Task<string> RecusaAsync(object corpo)
            => await EsperarAsync(await admin.PostAsync("/odata/Metas", Json(corpo)), HttpStatusCode.UnprocessableEntity);
        var basico = new Dictionary<string, object?> { ["Nome"] = "x", ["Metrica"] = "Personalizada", ["Alvo"] = 10, ["Inicio"] = Inicio, ["Fim"] = Fim };
        Dictionary<string, object?> Com(params (string, object?)[] extra)
        {
            var d = new Dictionary<string, object?>(basico);
            foreach (var (k, v) in extra) d[k] = v;
            return d;
        }
        Assert.Contains("o que a meta conta", await RecusaAsync(Com()));
        Assert.Contains("campo de data", await RecusaAsync(Com(("Entidade", "Negocio"), ("Agregacao", "Contagem"))));
        Assert.Contains("campo numérico", await RecusaAsync(Com(("Entidade", "Negocio"), ("Agregacao", "Soma"), ("CampoData", "FechadoEm"))));
        Assert.Contains("Moeda", await RecusaAsync(Com(("Entidade", "Negocio"), ("Agregacao", "Soma"), ("CampoValor", "Valor"), ("CampoData", "FechadoEm"))), StringComparison.OrdinalIgnoreCase);
        await RecusaAsync(Com(("Entidade", "Cliente"), ("Agregacao", "Contagem"), ("CampoData", "CriadoEm"), ("FunilId", C.FunilPadrao)));
        await RecusaAsync(Com(("Entidade", "Negocio"), ("Agregacao", "Contagem"), ("CampoData", "Titulo")));
        await RecusaAsync(Com(("Entidade", "Negocio"), ("Agregacao", "Contagem"), ("CampoData", "CriadoEm"), ("Cor", "verde")));
        await RecusaAsync(Com(("Entidade", "Negocio"), ("Agregacao", "Contagem"), ("CampoData", "CriadoEm"),
            ("FiltrosJson", Filtros(new { campo = "Inexistente", operador = "eq", valor = 1 }))));
        await RecusaAsync(Com(("Entidade", "Negocio"), ("Agregacao", "Contagem"), ("CampoData", "CriadoEm"),
            ("FiltrosJson", Filtros(new { campo = "Campo:999999999", operador = "eq", valor = 1 }))));
    }

    [Fact]
    public async Task Previa_calcula_o_realizado_sem_salvar_e_catalogo_lista_campos()
    {
        var f = await NovoFunilAsync();
        await GanhoAsync(f, "2025-03-10T12:00:00Z", 400m, C.MoedaBrl);
        await GanhoAsync(f, "2025-03-11T12:00:00Z", 600m, C.MoedaBrl);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var antes = await Api.NoBancoAsync(C.EmpresaA, db => db.Metas.CountAsync());
        var resp = await admin.PostAsync("/api/metas/previa", Json(new
        {
            Alvo = 2000, MoedaId = C.MoedaBrl, FunilId = f.Funil, Inicio, Fim, Entidade = "Negocio", Agregacao = "Soma", CampoValor = "Valor", CampoData = "FechadoEm",
        }));
        await EsperarAsync(resp, HttpStatusCode.OK);
        var previa = await LerJsonAsync(resp);
        Assert.Equal(1000m, previa.GetProperty("realizado").GetDecimal());
        Assert.Equal(50m, previa.GetProperty("percentual").GetDecimal());
        Assert.Equal(antes, await Api.NoBancoAsync(C.EmpresaA, db => db.Metas.CountAsync()));

        var catalogo = await ListaAsync(admin, "/api/metas/catalogo");
        Assert.Equal(["Negocio", "Atividade", "Proposta", "Cliente"], catalogo.Select(e => e.GetProperty("chave").GetString()!).ToArray());
        var negocio = catalogo[0];
        Assert.True(negocio.GetProperty("aceitaFunil").GetBoolean());
        Assert.False(catalogo[3].GetProperty("aceitaFunil").GetBoolean());
        Assert.Contains(negocio.GetProperty("camposFiltro").EnumerateArray(), c => c.GetProperty("chave").GetString() == "Etiqueta");
        Assert.Contains(negocio.GetProperty("camposPeriodo").EnumerateArray(), c => c.GetProperty("chave").GetString() == "FechadoEm");
    }
}
