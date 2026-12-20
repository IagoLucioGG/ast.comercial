using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Application.Campos;
using AST.Comercial.Application.Documentos;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Tipos de campo duração, cor, data relativa, consentimento e assinatura, título em outros idiomas e campos
/// personalizados em usuário e equipe. Cada teste cria os campos que usa e os desativa no fim.
/// </summary>
public class CamposRarosIntegracaoTests(ApiFixture api) : TesteApi(api)
{
    private static readonly TimeZoneInfo Sp = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");
    private static readonly string PngDeUmPixel = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    private static string Valores(string entidade, long id) => $"/api/valores-campo/{entidade}/{id}";
    private static Task<HttpResponseMessage> GravarAsync(HttpClient http, string entidade, long registro, long campo, object? valor)
        => http.PutAsJsonAsync(Valores(entidade, registro), new { valores = new Dictionary<string, object?> { [campo.ToString()] = valor } });
    private static async Task<JsonElement> LerValoresAsync(HttpClient http, string entidade, long registro)
    {
        var resp = await http.GetAsync(Valores(entidade, registro));
        await EsperarAsync(resp, HttpStatusCode.OK);
        return await LerJsonAsync(resp);
    }
    private static async Task<(long Id, string Chave)> NovoCampoAsync(HttpClient admin, string entidade, string tipo, object? extras = null, string? nome = null)
    {
        var corpo = new Dictionary<string, object?> { ["Nome"] = nome ?? Unico(tipo), ["Tipo"] = tipo, ["EntidadeAlvo"] = entidade, ["Visivel"] = true };
        if (extras is not null) foreach (var p in extras.GetType().GetProperties()) corpo[p.Name] = p.GetValue(extras);
        var json = await CriarAsync(admin, "/odata/Campos", corpo);
        return (IdDe(json), Prop(json, "Chave").GetString()!);
    }
    private static string Apelido(string chave) => chave[(chave.IndexOf('_') + 1)..];
    private static Task<HttpResponseMessage> RemoverCampoAsync(HttpClient admin, long id) => admin.DeleteAsync($"/odata/Campos({id})");
    private static async Task<JsonElement> LerCampoAsync(HttpClient admin, long id)
    {
        var resp = await admin.GetAsync($"/odata/Campos({id})");
        await EsperarAsync(resp, HttpStatusCode.OK);
        return await LerJsonAsync(resp);
    }

    // ------------------------------------------------------------------ duração
    [Fact]
    public async Task Duracao_guarda_minutos_valida_no_servidor_e_chega_nas_formulas()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (campo, chave) = await NovoCampoAsync(admin, "Negocio", "Duracao");
        var (horas, _) = await NovoCampoAsync(admin, "Negocio", "Decimal", new { Formula = $"$campos.{Apelido(chave)} / 60" });
        try
        {
            var negocio = await NovoNegocioAsync(C.AdminA);
            await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, campo, "1h30"), HttpStatusCode.NoContent);
            var valores = await LerValoresAsync(admin, "Negocio", negocio);
            Assert.Equal(90, valores.GetProperty(campo.ToString()).GetInt32());
            // A fórmula enxerga os minutos.
            Assert.Equal(1.5m, valores.GetProperty(horas.ToString()).GetDecimal());

            await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, campo, 125), HttpStatusCode.NoContent);
            Assert.Equal(125, (await LerValoresAsync(admin, "Negocio", negocio)).GetProperty(campo.ToString()).GetInt32());

            Assert.Contains("duração válida", await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, campo, "abc"), HttpStatusCode.UnprocessableEntity));
            await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, campo, -5), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, campo, "1h75"), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, campo, null), HttpStatusCode.NoContent);
        }
        finally { await RemoverCampoAsync(admin, campo); await RemoverCampoAsync(admin, horas); }
    }

    [Fact]
    public async Task Duracao_entra_na_soma_e_na_media_de_metas_em_minutos_e_aparece_no_catalogo()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (campo, _) = await NovoCampoAsync(admin, "Negocio", "Duracao", nome: Unico("Tempo de implantação"));
        try
        {
            // Funil só deste teste, com três negócios ganhos em março de 2025 e 60, 90 e 30 minutos.
            var (funil, etapa) = await Api.NoBancoAsync(C.EmpresaA, async db =>
            {
                var f = new Funil { EmpresaId = C.EmpresaA, Nome = Unico("Funil duração"), Ordem = 91 };
                db.Funis.Add(f);
                await db.SaveChangesAsync();
                var e = new EtapaFunil { EmpresaId = C.EmpresaA, FunilId = f.Id, Nome = "Única", Ordem = 1 };
                db.EtapasFunil.Add(e);
                await db.SaveChangesAsync();
                return (f.Id, e.Id);
            });
            var minutos = new[] { 60, 90, 30 };
            for (var i = 0; i < minutos.Length; i++)
            {
                var dia = 10 + i;
                var negocio = await NovoNegocioAsync(C.Fabio, 10m, "Meta duração", funil, ajuste: n =>
                {
                    n.EtapaId = etapa; n.StatusId = C.StatusGanho; n.FechadoEm = new DateTime(2025, 3, dia, 12, 0, 0, DateTimeKind.Utc);
                });
                await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, campo, minutos[i]), HttpStatusCode.NoContent);
            }

            async Task<decimal> RealizadoAsync(string agregacao)
            {
                var corpo = new Dictionary<string, object?>
                {
                    ["Nome"] = Unico("Meta"), ["Metrica"] = "Personalizada", ["Alvo"] = 100, ["Inicio"] = "2025-03-01T00:00:00Z", ["Fim"] = "2025-03-31T23:59:59.999Z",
                    ["Entidade"] = "Negocio", ["Agregacao"] = agregacao, ["CampoValor"] = $"Campo:{campo}", ["CampoData"] = "FechadoEm", ["FunilId"] = funil,
                };
                var criada = await admin.PostAsync("/odata/Metas", Json(corpo));
                await EsperarAsync(criada, HttpStatusCode.Created);
                var id = IdDe(await LerJsonAsync(criada));
                var progresso = await LerJsonAsync(await admin.GetAsync("/api/metas/progresso?inicio=2025-03-01T00:00:00Z&fim=2025-03-31T23:59:59.999Z"));
                return progresso.EnumerateArray().Single(m => m.GetProperty("id").GetInt64() == id).GetProperty("realizado").GetDecimal();
            }
            Assert.Equal(180m, await RealizadoAsync("Soma"));
            Assert.Equal(60m, await RealizadoAsync("Media"));

            // O catálogo de metas oferece o campo para somar, com o aviso de que o total é em minutos.
            var catalogo = await ListaAsync(admin, "/api/metas/catalogo");
            var negocios = catalogo.Single(e => e.GetProperty("chave").GetString() == "Negocio");
            Assert.Contains(negocios.GetProperty("camposValor").EnumerateArray(),
                c => c.GetProperty("chave").GetString() == $"Campo:{campo}" && c.GetProperty("rotulo").GetString()!.EndsWith("(minutos)"));
        }
        finally { await RemoverCampoAsync(admin, campo); }
    }

    [Fact]
    public async Task Importacao_aceita_duracao_e_cor_e_avisa_dos_campos_que_ficam_de_fora()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (duracao, _) = await NovoCampoAsync(admin, "Cliente", "Duracao", nome: Unico("Tempo de contrato"));
        var (cor, _) = await NovoCampoAsync(admin, "Cliente", "Cor", nome: Unico("Cor da marca"));
        var nomeRelativa = Unico("Retorno em");
        var nomeAceite = Unico("Aceite LGPD");
        var nomeAssinatura = Unico("Assinatura do contrato");
        var (relativa, _) = await NovoCampoAsync(admin, "Cliente", "DataRelativa", new { DataRelativaBase = "criacao", DataRelativaQuantidade = 7, DataRelativaUnidade = "dias" }, nomeRelativa);
        var (aceite, _) = await NovoCampoAsync(admin, "Cliente", "Consentimento", new { ConsentimentoTexto = "Termo" }, nomeAceite);
        var (assinatura, _) = await NovoCampoAsync(admin, "Cliente", "Assinatura", nome: nomeAssinatura);
        try
        {
            MultipartFormDataContent Form(string csv, string? mapeamento = null)
            {
                var form = new MultipartFormDataContent { { new StringContent("clientes"), "entidade" } };
                form.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(csv)), "arquivo", "clientes.csv");
                if (mapeamento is not null) { form.Add(new StringContent(mapeamento), "mapeamento"); form.Add(new StringContent("Permitir"), "duplicidade"); }
                return form;
            }

            var analise = await LerJsonAsync(await admin.PostAsync("/api/importacoes/analisar", Form("Nome;Tempo;Cor\nMaria Import;1h30;#abc\n")));
            var campos = Prop(analise, "campos").EnumerateArray().Select(c => Prop(c, "chave").GetString()).ToList();
            Assert.Contains($"campo:{duracao}", campos);
            Assert.Contains($"campo:{cor}", campos);
            Assert.DoesNotContain($"campo:{relativa}", campos);
            Assert.DoesNotContain($"campo:{aceite}", campos);
            Assert.DoesNotContain($"campo:{assinatura}", campos);
            var avisos = Prop(analise, "avisos").EnumerateArray().Select(a => a.GetString()!).ToList();
            Assert.Contains(avisos, a => a.Contains(nomeRelativa) && a.Contains("calculado"));
            Assert.Contains(avisos, a => a.Contains(nomeAceite) && a.Contains("aceite"));
            Assert.Contains(avisos, a => a.Contains(nomeAssinatura) && a.Contains("desenhada"));

            var mapa = JsonSerializer.Serialize(new Dictionary<string, string> { ["0"] = "Nome", ["1"] = $"campo:{duracao}", ["2"] = $"campo:{cor}" });
            var boa = await LerJsonAsync(await admin.PostAsync("/api/importacoes/validar", Form("Nome;Tempo;Cor\nMaria Import;1h30;#abc\nJoão Import;90;#FF8800\n", mapa)));
            Assert.Equal(2, Prop(boa, "validas").GetInt32());
            Assert.Equal(0, Prop(boa, "invalidas").GetInt32());

            var ruim = await LerJsonAsync(await admin.PostAsync("/api/importacoes/validar", Form("Nome;Tempo;Cor\nAna Import;xx;#abc\nBia Import;1h;vermelho\n", mapa)));
            Assert.Equal(2, Prop(ruim, "invalidas").GetInt32());
            var mensagens = string.Join(" | ", Prop(ruim, "erros").EnumerateArray().Select(e => Prop(e, "mensagem").GetString()));
            Assert.Contains("Duração inválida", mensagens);
            Assert.Contains("Cor inválida", mensagens);
        }
        finally { foreach (var id in new[] { duracao, cor, relativa, aceite, assinatura }) await RemoverCampoAsync(admin, id); }
    }

    // ------------------------------------------------------------------ cor
    [Fact]
    public async Task Cor_aceita_RRGGBB_normaliza_e_recusa_o_resto()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (campo, _) = await NovoCampoAsync(admin, "Negocio", "Cor");
        try
        {
            var negocio = await NovoNegocioAsync(C.AdminA);
            await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, campo, "#0b3d91"), HttpStatusCode.NoContent);
            Assert.Equal("#0B3D91", (await LerValoresAsync(admin, "Negocio", negocio)).GetProperty(campo.ToString()).GetString());
            await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, campo, "#abc"), HttpStatusCode.NoContent);
            Assert.Equal("#AABBCC", (await LerValoresAsync(admin, "Negocio", negocio)).GetProperty(campo.ToString()).GetString());
            foreach (var ruim in new[] { "azul", "0B3D91", "#12345", "#GGGGGG" })
                Assert.Contains("#RRGGBB", await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, campo, ruim), HttpStatusCode.UnprocessableEntity));
        }
        finally { await RemoverCampoAsync(admin, campo); }
    }

    // ------------------------------------------------------------------ data relativa
    [Fact]
    public async Task Data_relativa_a_partir_da_criacao_e_calculada_somente_leitura()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (campo, _) = await NovoCampoAsync(admin, "Negocio", "DataRelativa", new { DataRelativaBase = "criacao", DataRelativaQuantidade = 30, DataRelativaUnidade = "dias" });
        try
        {
            var definicao = await LerCampoAsync(admin, campo);
            Assert.Contains("adicionarDias($registro.CriadoEm, 30)", Prop(definicao, "Formula").GetString());
            Assert.True(Prop(definicao, "SomenteLeitura").GetBoolean());

            var negocio = await NovoNegocioAsync(C.AdminA);
            var criado = (await LerNegocioAsync(negocio)).CriadoEm;
            var esperado = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(criado, DateTimeKind.Utc), Sp).Date.AddDays(30).ToString("yyyy-MM-dd");
            Assert.Equal(esperado, (await LerValoresAsync(admin, "Negocio", negocio)).GetProperty(campo.ToString()).GetString());

            // Digitar um valor não muda nada: o campo é calculado.
            await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, campo, "2000-01-01"), HttpStatusCode.NoContent);
            Assert.Equal(esperado, (await LerValoresAsync(admin, "Negocio", negocio)).GetProperty(campo.ToString()).GetString());
        }
        finally { await RemoverCampoAsync(admin, campo); }
    }

    [Fact]
    public async Task Data_relativa_de_outro_campo_de_data_acompanha_a_mudanca_e_confere_a_configuracao()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (inicio, chaveInicio) = await NovoCampoAsync(admin, "Negocio", "Data");
        var (relativa, _) = await NovoCampoAsync(admin, "Negocio", "DataRelativa", new { DataRelativaBase = Apelido(chaveInicio), DataRelativaQuantidade = 1, DataRelativaUnidade = "meses" });
        try
        {
            Assert.Contains("diaCivil", Prop(await LerCampoAsync(admin, relativa), "Formula").GetString());
            var negocio = await NovoNegocioAsync(C.AdminA);
            await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, inicio, "2026-01-31"), HttpStatusCode.NoContent);
            Assert.Equal("2026-02-28", (await LerValoresAsync(admin, "Negocio", negocio)).GetProperty(relativa.ToString()).GetString());
            await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, inicio, "2026-03-15"), HttpStatusCode.NoContent);
            Assert.Equal("2026-04-15", (await LerValoresAsync(admin, "Negocio", negocio)).GetProperty(relativa.ToString()).GetString());
            await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, inicio, null), HttpStatusCode.NoContent);
            Assert.False((await LerValoresAsync(admin, "Negocio", negocio)).TryGetProperty(relativa.ToString(), out _));

            // Configuração inválida: base que não existe, unidade desconhecida e quantidade ausente.
            var corpo = new Dictionary<string, object?> { ["Nome"] = Unico("Rel"), ["Tipo"] = "DataRelativa", ["EntidadeAlvo"] = "Negocio", ["DataRelativaBase"] = "NaoExiste", ["DataRelativaQuantidade"] = 1, ["DataRelativaUnidade"] = "dias" };
            Assert.Contains("data de partida", await EsperarAsync(await admin.PostAsync("/odata/Campos", Json(corpo)), HttpStatusCode.UnprocessableEntity));
            corpo["DataRelativaBase"] = "criacao"; corpo["DataRelativaUnidade"] = "anos";
            Assert.Contains("unidade", await EsperarAsync(await admin.PostAsync("/odata/Campos", Json(corpo)), HttpStatusCode.UnprocessableEntity));
            corpo["DataRelativaUnidade"] = "dias"; corpo.Remove("DataRelativaQuantidade");
            Assert.Contains("quantidade", await EsperarAsync(await admin.PostAsync("/odata/Campos", Json(corpo)), HttpStatusCode.UnprocessableEntity));
        }
        finally { await RemoverCampoAsync(admin, relativa); await RemoverCampoAsync(admin, inicio); }
    }

    // ------------------------------------------------------------------ consentimento
    [Fact]
    public async Task Consentimento_registra_quem_marcou_e_so_desfaz_com_revogacao()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var (campo, _) = await NovoCampoAsync(admin, "Negocio", "Consentimento", new { ConsentimentoTexto = "Autorizo contato comercial." });
        try
        {
            Assert.Equal(1, Prop(await LerCampoAsync(admin, campo), "ConsentimentoVersao").GetInt32());
            var negocio = await NovoNegocioAsync(C.Ana);

            await EsperarAsync(await GravarAsync(ana, "Negocio", negocio, campo, true), HttpStatusCode.NoContent);
            var estado = (await LerValoresAsync(ana, "Negocio", negocio)).GetProperty(campo.ToString());
            Assert.True(Prop(estado, "aceito").GetBoolean());
            Assert.Equal(1, Prop(estado, "versao").GetInt32());
            Assert.Equal("Tela", Prop(estado, "origem").GetString());
            Assert.Equal(C.Ana, Prop(estado, "usuarioId").GetInt64());
            Assert.NotNull(Prop(estado, "em").GetString());

            // Desmarcar não vale: é preciso revogar, e a revogação fica registrada.
            Assert.Contains("revogação", await EsperarAsync(await GravarAsync(ana, "Negocio", negocio, campo, false), HttpStatusCode.UnprocessableEntity));
            var revogado = await LerJsonAsync(await ana.PostAsync($"{Valores("Negocio", negocio)}/{campo}/consentimento/revogar", Json(new { motivo = "Pediu para sair" })));
            Assert.False(Prop(revogado, "aceito").GetBoolean());
            Assert.True(Prop(revogado, "revogado").GetBoolean());
            Assert.Contains("não está aceito", await EsperarAsync(await ana.PostAsync($"{Valores("Negocio", negocio)}/{campo}/consentimento/revogar", Json(new { })), HttpStatusCode.UnprocessableEntity));

            // Termo novo = versão nova; aceitar de novo grava a versão atual.
            await EsperarAsync(await PatchAsync(admin, $"/odata/Campos({campo})", new { ConsentimentoTexto = "Autorizo contato e envio de ofertas." }), HttpStatusCode.OK);
            Assert.Equal(2, Prop(await LerCampoAsync(admin, campo), "ConsentimentoVersao").GetInt32());
            await EsperarAsync(await GravarAsync(ana, "Negocio", negocio, campo, true), HttpStatusCode.NoContent);

            var historico = await LerJsonAsync(await ana.GetAsync($"{Valores("Negocio", negocio)}/{campo}/consentimento"));
            var eventos = historico.EnumerateArray().ToList();
            Assert.Equal(3, eventos.Count);
            Assert.Equal(["Aceite", "Revogacao", "Aceite"], eventos.AsEnumerable().Reverse().Select(e => Prop(e, "evento").GetString()).ToArray());
            Assert.Equal(2, Prop(eventos[0], "versaoTermo").GetInt32());
            Assert.Equal("Autorizo contato e envio de ofertas.", Prop(eventos[0], "textoTermo").GetString());
            Assert.Equal("Autorizo contato comercial.", Prop(eventos[2], "textoTermo").GetString());
            Assert.Equal("Pediu para sair", Prop(eventos[1], "motivo").GetString());
            Assert.Equal(C.Ana, Prop(eventos[1], "usuarioId").GetInt64());
        }
        finally { await RemoverCampoAsync(admin, campo); }
    }

    [Fact]
    public async Task Consentimento_exige_o_texto_do_termo_e_obrigatorio_exige_o_aceite()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var corpo = new Dictionary<string, object?> { ["Nome"] = Unico("Sem termo"), ["Tipo"] = "Consentimento", ["EntidadeAlvo"] = "Negocio" };
        Assert.Contains("texto do termo", await EsperarAsync(await admin.PostAsync("/odata/Campos", Json(corpo)), HttpStatusCode.UnprocessableEntity));

        var (campo, _) = await NovoCampoAsync(admin, "Negocio", "Consentimento", new { ConsentimentoTexto = "Termo", Obrigatorio = true });
        try
        {
            var negocio = await NovoNegocioAsync(C.AdminA);
            Assert.Contains("Preencha", await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, campo, false), HttpStatusCode.UnprocessableEntity));
            await EsperarAsync(await GravarAsync(admin, "Negocio", negocio, campo, true), HttpStatusCode.NoContent);
        }
        finally { await RemoverCampoAsync(admin, campo); }
    }

    // ------------------------------------------------------------------ assinatura
    [Fact]
    public async Task Assinatura_guarda_o_desenho_com_data_e_quem_assinou_e_confere_o_png()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var (campo, _) = await NovoCampoAsync(admin, "Negocio", "Assinatura");
        try
        {
            var negocio = await NovoNegocioAsync(C.Ana);
            var rota = $"{Valores("Negocio", negocio)}/{campo}/assinatura";

            // Só PNG de verdade.
            Assert.Contains("PNG", await EsperarAsync(await ana.PostAsJsonAsync(rota, new { imagem = "data:image/png;base64,AAAA" }), HttpStatusCode.UnprocessableEntity));
            await EsperarAsync(await ana.PostAsJsonAsync(rota, new { imagem = "não é base64!" }), HttpStatusCode.UnprocessableEntity);

            var assinada = await LerJsonAsync(await ana.PostAsJsonAsync(rota, new { imagem = $"data:image/png;base64,{PngDeUmPixel}" }));
            Assert.Equal(C.Ana, Prop(assinada, "usuarioId").GetInt64());
            var valor = (await LerValoresAsync(ana, "Negocio", negocio)).GetProperty(campo.ToString());
            Assert.Equal(Prop(assinada, "arquivoId").GetInt64(), Prop(valor, "arquivoId").GetInt64());
            Assert.NotNull(Prop(valor, "usuarioNome").GetString());

            var imagem = await ana.GetByteArrayAsync(rota);
            Assert.Equal([0x89, 0x50, 0x4E, 0x47], imagem.Take(4).ToArray());

            // Assinar de novo substitui (o arquivo antigo sai do armazenamento); a gravação comum não mexe na assinatura.
            var antigo = Prop(valor, "arquivoId").GetInt64();
            var nova = await LerJsonAsync(await ana.PostAsJsonAsync(rota, new { imagem = PngDeUmPixel }));
            Assert.NotEqual(antigo, Prop(nova, "arquivoId").GetInt64());
            Assert.False(await Api.NoBancoAsync(C.EmpresaA, db => db.ArquivosCampo.IgnoreQueryFilters().Where(a => a.Id == antigo).Select(a => a.Ativo).SingleAsync()));
            await EsperarAsync(await GravarAsync(ana, "Negocio", negocio, campo, "qualquer coisa"), HttpStatusCode.NoContent);
            Assert.Equal(Prop(nova, "arquivoId").GetInt64(), Prop((await LerValoresAsync(ana, "Negocio", negocio)).GetProperty(campo.ToString()), "arquivoId").GetInt64());

            await EsperarAsync(await ana.DeleteAsync(rota), HttpStatusCode.NoContent);
            Assert.False((await LerValoresAsync(ana, "Negocio", negocio)).TryGetProperty(campo.ToString(), out _));
            await EsperarAsync(await ana.GetAsync(rota), HttpStatusCode.NotFound);
        }
        finally { await RemoverCampoAsync(admin, campo); }
    }

    // ------------------------------------------------------------------ documento
    [Fact]
    public async Task Documento_expoe_cada_tipo_e_o_titulo_traduzido_como_nome_alternativo()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var nomeDuracao = Unico("Tempo de reunião");
        var (duracao, _) = await NovoCampoAsync(admin, "Cliente", "Duracao", nome: nomeDuracao);
        var (cor, chaveCor) = await NovoCampoAsync(admin, "Cliente", "Cor", new { RotuloEnUs = "Brand color " + Guid.NewGuid().ToString("N")[..6] });
        var (consent, chaveConsent) = await NovoCampoAsync(admin, "Cliente", "Consentimento", new { ConsentimentoTexto = "Termo" });
        var nomeRelativa = Unico("Prazo de retorno");
        var (relativa, _) = await NovoCampoAsync(admin, "Cliente", "DataRelativa", new { DataRelativaBase = "criacao", DataRelativaQuantidade = 10, DataRelativaUnidade = "dias" }, nomeRelativa);
        var (assina, chaveAssina) = await NovoCampoAsync(admin, "Cliente", "Assinatura");
        var cliente = IdDe(await CriarAsync(admin, "/odata/Clientes", new { Nome = Unico("Cliente documento") }));
        try
        {
            await EsperarAsync(await GravarAsync(admin, "Cliente", cliente, duracao, "1h30"), HttpStatusCode.NoContent);
            await EsperarAsync(await GravarAsync(admin, "Cliente", cliente, cor, "#112233"), HttpStatusCode.NoContent);
            await EsperarAsync(await GravarAsync(admin, "Cliente", cliente, consent, true), HttpStatusCode.NoContent);
            await EsperarAsync(await admin.PostAsJsonAsync($"{Valores("Cliente", cliente)}/{assina}/assinatura", new { imagem = PngDeUmPixel }), HttpStatusCode.OK);

            var dados = await Api.NoBancoAsync(C.EmpresaA, db => CarregadorDadosDocumento.CarregarRegistroAsync(db, EntidadeAlvo.Cliente, cliente, default));
            var raiz = dados.Raizes["cliente"];
            Assert.True(raiz.TentarObter(nomeDuracao, out var vDuracao));
            Assert.Equal("1h30", FormatadorDocumento.Formatar(vDuracao, null, "R$"));
            Assert.True(raiz.TentarObter(Apelido(chaveCor), out var vCor));
            Assert.Equal("#112233", FormatadorDocumento.Formatar(vCor, null, "R$"));
            Assert.True(raiz.TentarObter(Apelido(chaveConsent), out var vConsent));
            Assert.Equal("Sim", FormatadorDocumento.Formatar(vConsent, null, "R$"));
            Assert.True(raiz.TentarObter(Apelido(chaveConsent) + "Em", out var vEm));
            Assert.NotNull(vEm.Valor);
            Assert.True(raiz.TentarObter(Apelido(chaveConsent) + "Por", out var vPor));
            Assert.False(string.IsNullOrWhiteSpace(vPor.Valor as string));
            Assert.True(raiz.TentarObter(Apelido(chaveAssina), out var vAssina));
            Assert.NotNull(vAssina.Valor);
            Assert.True(raiz.TentarObter(Apelido(chaveAssina) + "Por", out _));
            // Data relativa sai como data (criação + 10 dias).
            var criado = await Api.NoBancoAsync(C.EmpresaA, db => db.Clientes.IgnoreQueryFilters().Where(c => c.Id == cliente).Select(c => c.CriadoEm).SingleAsync());
            var esperada = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(criado, DateTimeKind.Utc), Sp).Date.AddDays(10);
            Assert.True(raiz.TentarObter(nomeRelativa, out var vRelativa));
            Assert.Equal(esperada.ToString("dd/MM/yyyy"), FormatadorDocumento.Formatar(vRelativa, null, "R$"));
        }
        finally
        {
            foreach (var id in new[] { duracao, cor, consent, relativa, assina }) await RemoverCampoAsync(admin, id);
            await admin.DeleteAsync($"/odata/Clientes({cliente})");
        }
    }

    [Fact]
    public async Task Titulo_traduzido_vale_no_catalogo_e_no_documento_com_o_portugues_como_reserva()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var nome = Unico("Telefone comercial");
        var traduzido = Unico("Business phone");
        var (campo, chave) = await NovoCampoAsync(admin, "Cliente", "Texto", new { RotuloEnUs = traduzido }, nome);
        var cliente = IdDe(await CriarAsync(admin, "/odata/Clientes", new { Nome = Unico("Cliente idioma") }));
        var anterior = IdiomaConta.Leitor;
        try
        {
            await EsperarAsync(await GravarAsync(admin, "Cliente", cliente, campo, "(11) 3000-0000"), HttpStatusCode.NoContent);

            // Conta em português: o catálogo mostra o nome em pt-BR.
            Assert.Equal("pt-BR", (await LerJsonAsync(await admin.GetAsync("/api/idioma-conta"))).GetProperty("idioma").GetString());
            Assert.Equal(nome, await RotuloNoCatalogoAsync(admin, chave));

            // Conta em inglês: o título traduzido aparece; o campo sem tradução (espanhol) continua em português.
            IdiomaConta.Leitor = (_, empresa, _) => Task.FromResult<string?>(empresa == C.EmpresaA ? "en-US" : null);
            Assert.Equal("en-US", (await LerJsonAsync(await admin.GetAsync("/api/idioma-conta"))).GetProperty("idioma").GetString());
            Assert.Equal(traduzido, await RotuloNoCatalogoAsync(admin, chave));
            var dados = await Api.NoBancoAsync(C.EmpresaA, db => CarregadorDadosDocumento.CarregarRegistroAsync(db, EntidadeAlvo.Cliente, cliente, default));
            Assert.True(dados.Raizes["cliente"].TentarObter(traduzido, out var porTraducao));
            Assert.True(dados.Raizes["cliente"].TentarObter(nome, out var porPortugues));
            Assert.Equal("(11) 3000-0000", porTraducao.Valor);
            Assert.Equal("(11) 3000-0000", porPortugues.Valor);

            IdiomaConta.Leitor = (_, _, _) => Task.FromResult<string?>("es");
            Assert.Equal(nome, await RotuloNoCatalogoAsync(admin, chave));
        }
        finally
        {
            IdiomaConta.Leitor = anterior;
            await RemoverCampoAsync(admin, campo);
            await admin.DeleteAsync($"/odata/Clientes({cliente})");
        }
    }

    private static async Task<string?> RotuloNoCatalogoAsync(HttpClient http, string chave)
    {
        var grupos = await LerJsonAsync(await http.GetAsync("/api/campos-documento"));
        foreach (var g in grupos.EnumerateArray())
            foreach (var c in Prop(g, "campos").EnumerateArray())
                if (Prop(c, "caminho").GetString() == $"$cliente.{Apelido(chave)}") return Prop(c, "rotulo").GetString();
        return null;
    }

    [Fact]
    public async Task Titulo_em_outro_idioma_tem_limite()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var corpo = new Dictionary<string, object?> { ["Nome"] = Unico("Campo"), ["Tipo"] = "Texto", ["EntidadeAlvo"] = "Cliente", ["RotuloEnUs"] = new string('x', 501) };
        Assert.Contains("inglês", await EsperarAsync(await admin.PostAsync("/odata/Campos", Json(corpo)), HttpStatusCode.UnprocessableEntity));
    }

    // ------------------------------------------------------------------ usuário e equipe (3.11)
    [Fact]
    public async Task Campos_personalizados_de_usuario_e_equipe_gravam_leem_calculam_e_respeitam_o_acesso()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var (cracha, chaveCracha) = await NovoCampoAsync(admin, "Usuario", "Texto");
        var (meta, chaveMeta) = await NovoCampoAsync(admin, "Usuario", "Numero");
        var (dobro, _) = await NovoCampoAsync(admin, "Usuario", "Numero", new { Formula = $"$campos.{Apelido(chaveMeta)} * 2" });
        var (sala, _) = await NovoCampoAsync(admin, "Equipe", "Texto");
        try
        {
            await EsperarAsync(await GravarAsync(admin, "Usuario", C.Ana, cracha, "CR-77"), HttpStatusCode.NoContent);
            await EsperarAsync(await GravarAsync(admin, "Usuario", C.Ana, meta, 21), HttpStatusCode.NoContent);
            var daAna = await LerValoresAsync(admin, "Usuario", C.Ana);
            Assert.Equal("CR-77", daAna.GetProperty(cracha.ToString()).GetString());
            Assert.Equal(42, daAna.GetProperty(dobro.ToString()).GetInt32());

            await EsperarAsync(await GravarAsync(admin, "Equipe", C.EquipeNorte, sala, "Sala 3"), HttpStatusCode.NoContent);
            Assert.Equal("Sala 3", (await LerValoresAsync(admin, "Equipe", C.EquipeNorte)).GetProperty(sala.ToString()).GetString());

            // Ana lê o próprio cadastro e a própria equipe, mas não o de outro usuário, e não grava.
            Assert.Equal("CR-77", (await LerValoresAsync(ana, "Usuario", C.Ana)).GetProperty(cracha.ToString()).GetString());
            Assert.Equal("Sala 3", (await LerValoresAsync(ana, "Equipe", C.EquipeNorte)).GetProperty(sala.ToString()).GetString());
            await EsperarAsync(await ana.GetAsync(Valores("Usuario", C.Bruno)), HttpStatusCode.Forbidden);
            await EsperarAsync(await GravarAsync(ana, "Usuario", C.Ana, cracha, "X"), HttpStatusCode.Forbidden);
            await EsperarAsync(await GravarAsync(ana, "Equipe", C.EquipeNorte, sala, "X"), HttpStatusCode.Forbidden);

            // Fórmulas de outros cadastros leem os campos do responsável: $responsavel.Campos.Apelido.
            var (doResponsavel, _) = await NovoCampoAsync(admin, "Negocio", "Texto", new { Formula = $"$responsavel.Campos.{Apelido(chaveCracha)}" });
            try
            {
                var negocio = await NovoNegocioAsync(C.Ana);
                Assert.Equal("CR-77", (await LerValoresAsync(admin, "Negocio", negocio)).GetProperty(doResponsavel.ToString()).GetString());
            }
            finally { await RemoverCampoAsync(admin, doResponsavel); }

            // O responsável do cliente aparece no documento com os campos do usuário ($usuario.Crachá...).
            var cliente = IdDe(await CriarAsync(admin, "/odata/Clientes", new { Nome = Unico("Cliente do responsável"), ResponsavelId = C.Ana }));
            try
            {
                var dados = await Api.NoBancoAsync(C.EmpresaA, db => CarregadorDadosDocumento.CarregarRegistroAsync(db, EntidadeAlvo.Cliente, cliente, default));
                Assert.True(dados.Raizes["usuario"].TentarObter(Apelido(chaveCracha), out var v));
                Assert.Equal("CR-77", v.Valor);
                var catalogo = await LerJsonAsync(await admin.GetAsync("/api/campos-documento"));
                var usuario = catalogo.EnumerateArray().Single(g => Prop(g, "raiz").GetString() == "usuario");
                Assert.Contains(Prop(usuario, "campos").EnumerateArray(), c => Prop(c, "caminho").GetString() == $"$usuario.{Apelido(chaveCracha)}");
            }
            finally { await admin.DeleteAsync($"/odata/Clientes({cliente})"); }
        }
        finally { foreach (var id in new[] { cracha, meta, dobro, sala }) await RemoverCampoAsync(admin, id); }
    }

    [Fact]
    public async Task Campo_de_usuario_aparece_na_lista_de_campos_da_entidade()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (campo, _) = await NovoCampoAsync(admin, "Usuario", "Texto");
        try
        {
            var lista = await ListaAsync(admin, "/odata/Campos?$filter=EntidadeAlvo eq 'Usuario' and Nativo eq false&$select=Id");
            Assert.Contains(lista, c => IdDe(c) == campo);
        }
        finally { await RemoverCampoAsync(admin, campo); }
    }
}
