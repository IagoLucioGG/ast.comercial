using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Regras de campo (mostrar, esconder, obrigar, opcional, bloquear, editar) avaliadas no estado e na gravação.</summary>
public class RegrasCampoTests(ApiFixture api) : TesteApi(api)
{
    private async Task<(long Id, string Chave)> NovoCampoAsync(HttpClient admin, string nome, string tipo, string entidade = "Negocio")
    {
        var json = await CriarAsync(admin, "/odata/Campos", new { Nome = Unico(nome), Tipo = tipo, EntidadeAlvo = entidade });
        return (IdDe(json), json.GetProperty("Chave").GetString()!);
    }

    private static async Task<JsonElement> CriarRegraAsync(HttpClient admin, object corpo, HttpStatusCode esperado = HttpStatusCode.Created)
    {
        var resp = await admin.PostAsync("/odata/Campos@Regras", Json(corpo));
        await EsperarAsync(resp, esperado);
        return esperado == HttpStatusCode.Created ? await LerJsonAsync(resp) : default;
    }

    private static Task<HttpResponseMessage> GravarAsync(HttpClient http, long negocio, Dictionary<long, object?> valores)
        => http.PutAsJsonAsync($"/api/valores-campo/negocio/{negocio}", new { valores = valores.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value) });

    private static async Task<JsonElement> EstadoAsync(HttpClient http, long negocio, string chave)
    {
        var resp = await http.GetAsync($"/api/formulas/estado/Negocio/{negocio}");
        await EsperarAsync(resp, HttpStatusCode.OK);
        return (await LerJsonAsync(resp)).GetProperty(chave);
    }

    [Fact]
    public async Task Esconder_e_mostrar_seguem_o_valor_do_campo_de_origem()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var origem = await NovoCampoAsync(admin, "Quantidade", "Numero");
        var esconde = await NovoCampoAsync(admin, "Detalhe A", "Texto");
        var mostra = await NovoCampoAsync(admin, "Detalhe B", "Texto");
        await CriarRegraAsync(admin, new { CampoId = esconde.Id, CampoOrigemId = origem.Id, Operador = "Maior", ValorComparacao = 10, Acao = "Esconder" });
        await CriarRegraAsync(admin, new { CampoId = mostra.Id, CampoOrigemId = origem.Id, Operador = "Maior", ValorComparacao = 10, Acao = "Mostrar" });
        var id = await NovoNegocioAsync(C.Ana);

        await EsperarAsync(await GravarAsync(admin, id, new() { [origem.Id] = 5 }), HttpStatusCode.NoContent);
        Assert.False((await EstadoAsync(admin, id, esconde.Chave)).GetProperty("oculto").GetBoolean());
        Assert.True((await EstadoAsync(admin, id, mostra.Chave)).GetProperty("oculto").GetBoolean());

        await EsperarAsync(await GravarAsync(admin, id, new() { [origem.Id] = 20 }), HttpStatusCode.NoContent);
        Assert.True((await EstadoAsync(admin, id, esconde.Chave)).GetProperty("oculto").GetBoolean());
        Assert.False((await EstadoAsync(admin, id, mostra.Chave)).GetProperty("oculto").GetBoolean());
    }

    [Fact]
    public async Task Tornar_obrigatorio_e_exigido_ao_gravar_so_quando_a_condicao_vale()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var origem = await NovoCampoAsync(admin, "Etapa interna", "Texto");
        var alvo = await NovoCampoAsync(admin, "Justificar", "Texto");
        await CriarRegraAsync(admin, new { CampoId = alvo.Id, CampoOrigemId = origem.Id, Operador = "Igual", ValorComparacao = "especial", Acao = "TornarObrigatorio" });
        var id = await NovoNegocioAsync(C.Ana);

        await EsperarAsync(await GravarAsync(admin, id, new() { [origem.Id] = "comum" }), HttpStatusCode.NoContent);
        Assert.False((await EstadoAsync(admin, id, alvo.Chave)).GetProperty("obrigatorio").GetBoolean());
        await EsperarAsync(await GravarAsync(admin, id, new() { [alvo.Id] = "" }), HttpStatusCode.NoContent);

        await EsperarAsync(await GravarAsync(admin, id, new() { [origem.Id] = "Especial" }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await GravarAsync(admin, id, new() { [origem.Id] = "Especial", [alvo.Id] = "porque sim" }), HttpStatusCode.NoContent);
        Assert.True((await EstadoAsync(admin, id, alvo.Chave)).GetProperty("obrigatorio").GetBoolean());
    }

    [Fact]
    public async Task Tornar_opcional_levanta_o_obrigatorio_fixo_e_tornar_somente_leitura_bloqueia()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var origem = await NovoCampoAsync(admin, "Tipo", "Texto");
        var fixo = IdDe(await CriarAsync(admin, "/odata/Campos", new { Nome = Unico("Sempre"), Tipo = "Texto", EntidadeAlvo = "Negocio", Obrigatorio = true }));
        try
        {
            var chaveFixo = (await LerJsonAsync(await admin.GetAsync($"/odata/Campos({fixo})"))).GetProperty("Chave").GetString()!;
            var travar = await NovoCampoAsync(admin, "Trava", "Texto");
            await CriarRegraAsync(admin, new { CampoId = fixo, CampoOrigemId = origem.Id, Operador = "Igual", ValorComparacao = "isento", Acao = "TornarOpcional" });
            await CriarRegraAsync(admin, new { CampoId = travar.Id, CampoOrigemId = origem.Id, Operador = "NaoVazio", Acao = "TornarSomenteLeitura" });
            var id = await NovoNegocioAsync(C.Ana);

            Assert.True((await EstadoAsync(admin, id, chaveFixo)).GetProperty("obrigatorio").GetBoolean());
            Assert.False((await EstadoAsync(admin, id, travar.Chave)).GetProperty("bloqueado").GetBoolean());
            // Sem a condição, o obrigatório fixo segura a gravação.
            await EsperarAsync(await GravarAsync(admin, id, new() { [origem.Id] = "comum" }), HttpStatusCode.UnprocessableEntity);

            // A regra disparada pelo valor que está chegando já vale nesta gravação.
            await EsperarAsync(await GravarAsync(admin, id, new() { [origem.Id] = "isento" }), HttpStatusCode.NoContent);
            Assert.False((await EstadoAsync(admin, id, chaveFixo)).GetProperty("obrigatorio").GetBoolean());
            Assert.True((await EstadoAsync(admin, id, travar.Chave)).GetProperty("bloqueado").GetBoolean());

            var corpo = await EsperarAsync(await GravarAsync(admin, id, new() { [travar.Id] = "novo" }), HttpStatusCode.UnprocessableEntity);
            Assert.Contains("bloqueado", corpo);
        }
        finally
        {
            // Campo obrigatório para todos: sai para não afetar os outros testes.
            await admin.DeleteAsync($"/odata/Campos({fixo})");
        }
    }

    [Fact]
    public async Task Regra_por_formula_e_regra_apagada_deixa_de_valer()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var alvo = await NovoCampoAsync(admin, "Aviso", "Texto");
        var regra = await CriarRegraAsync(admin, new { CampoId = alvo.Id, Operador = "FormulaCustomizada", FormulaCondicao = "$registro.Valor > 5000", Acao = "Esconder" });
        var grande = await NovoNegocioAsync(C.Ana, valor: 9000m);
        var pequeno = await NovoNegocioAsync(C.Ana, valor: 100m);

        Assert.True((await EstadoAsync(admin, grande, alvo.Chave)).GetProperty("oculto").GetBoolean());
        Assert.False((await EstadoAsync(admin, pequeno, alvo.Chave)).GetProperty("oculto").GetBoolean());

        await EsperarAsync(await admin.DeleteAsync($"/odata/Campos@Regras({IdDe(regra)})"), HttpStatusCode.NoContent);
        var resp = await admin.GetAsync($"/api/formulas/estado/Negocio/{grande}");
        await EsperarAsync(resp, HttpStatusCode.OK);
        Assert.False((await LerJsonAsync(resp)).TryGetProperty(alvo.Chave, out var e) && e.GetProperty("oculto").GetBoolean());
    }

    [Fact]
    public async Task Regra_invalida_e_recusada()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var a = await NovoCampoAsync(admin, "A", "Texto");
        var b = await NovoCampoAsync(admin, "B", "Texto");
        var outro = await NovoCampoAsync(admin, "Outra entidade", "Texto", "Cliente");

        var semValor = await EsperarAsync(await admin.PostAsync("/odata/Campos@Regras", Json(new { CampoId = a.Id, CampoOrigemId = b.Id, Operador = "Igual", Acao = "Esconder" })), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("valor da comparação", semValor);
        await CriarRegraAsync(admin, new { CampoId = a.Id, CampoOrigemId = a.Id, Operador = "Vazio", Acao = "Esconder" }, HttpStatusCode.UnprocessableEntity);
        await CriarRegraAsync(admin, new { CampoId = a.Id, CampoOrigemId = outro.Id, Operador = "Vazio", Acao = "Esconder" }, HttpStatusCode.UnprocessableEntity);
        await CriarRegraAsync(admin, new { CampoId = a.Id, CampoOrigemId = b.Id, Operador = "Vazio", Acao = "DefinirValor" }, HttpStatusCode.UnprocessableEntity);
        await CriarRegraAsync(admin, new { CampoId = a.Id, Operador = "FormulaCustomizada", FormulaCondicao = "1 +", Acao = "Esconder" }, HttpStatusCode.UnprocessableEntity);
    }
}
