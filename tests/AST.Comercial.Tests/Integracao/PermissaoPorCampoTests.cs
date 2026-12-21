using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Permissão por campo (visível para, editável por, obrigatório para) e obrigatório aplicado ao salvar.
/// O banco é compartilhado pela execução: cada teste desfaz o que mudou nos campos (finally).
/// </summary>
public class PermissaoPorCampoTests(ApiFixture api) : TesteApi(api)
{
    private static string Valores(long negocio) => $"/api/valores-campo/Negocio/{negocio}";

    private static Task<HttpResponseMessage> GravarAsync(HttpClient http, long negocio, long campo, object? valor)
        => http.PutAsJsonAsync(Valores(negocio), new { valores = new Dictionary<string, object?> { [campo.ToString()] = valor } });

    private static async Task<JsonElement> ValoresAsync(HttpClient http, long negocio)
        => await LerJsonAsync(await http.GetAsync(Valores(negocio)));

    private static async Task<JsonElement?> EstadoAsync(HttpClient http, string chave, long? negocio = null)
    {
        var resp = await http.GetAsync(negocio is null ? "/api/formulas/estado/Negocio" : $"/api/formulas/estado/Negocio/{negocio}");
        await EsperarAsync(resp, HttpStatusCode.OK);
        var json = await LerJsonAsync(resp);
        return json.TryGetProperty(chave, out var e) ? e : null;
    }

    private static bool Estado(JsonElement? e, string nome) => e is { } v && Prop(v, nome).GetBoolean();

    private async Task<(long Id, string Chave)> NovoCampoAsync(HttpClient admin, object extras)
    {
        var corpo = new Dictionary<string, object?> { ["Nome"] = Unico("Campo com permissão"), ["Tipo"] = "Texto", ["EntidadeAlvo"] = "Negocio", ["Visivel"] = true };
        foreach (var p in extras.GetType().GetProperties()) corpo[p.Name] = p.GetValue(extras);
        var json = await CriarAsync(admin, "/odata/Campos", corpo);
        return (IdDe(json), Prop(json, "Chave").GetString()!);
    }

    private static async Task RemoverCampoAsync(HttpClient admin, long id)
        => await admin.DeleteAsync($"/odata/Campos({id})");

    private Task<long> CampoNativoAsync(string chave)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Campos.AsNoTracking().Where(c => c.Chave == chave && c.Nativo).Select(c => c.Id).SingleAsync());

    [Fact]
    public async Task Visivel_para_equipe_esconde_o_valor_de_quem_esta_fora_e_recusa_gravacao()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var dora = await ComoAsync(Cenario.EmailDora);
        var campo = await NovoCampoAsync(admin, new { VisivelParaEquipes = new[] { C.EquipeNorte } });
        try
        {
            var negocio = await NovoNegocioAsync(C.Ana);
            await EsperarAsync(await GravarAsync(ana, negocio, campo.Id, "segredo da equipe"), HttpStatusCode.NoContent);

            Assert.True((await ValoresAsync(ana, negocio)).TryGetProperty(campo.Id.ToString(), out _));
            Assert.True((await ValoresAsync(admin, negocio)).TryGetProperty(campo.Id.ToString(), out _));
            // Dora vê todos os negócios, mas não está na equipe Norte.
            Assert.False((await ValoresAsync(dora, negocio)).TryGetProperty(campo.Id.ToString(), out _));
            Assert.True(Estado(await EstadoAsync(dora, campo.Chave, negocio), "oculto"));
            Assert.False(Estado(await EstadoAsync(ana, campo.Chave, negocio), "oculto"));
            await EsperarAsync(await GravarAsync(dora, negocio, campo.Id, "outro"), HttpStatusCode.Forbidden);
        }
        finally { await RemoverCampoAsync(admin, campo.Id); }
    }

    [Fact]
    public async Task Editavel_por_perfil_bloqueia_os_outros_e_o_estado_mostra_o_bloqueio()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var dora = await ComoAsync(Cenario.EmailDora);
        var campo = await NovoCampoAsync(admin, new { EditavelPorPerfis = new[] { C.PerfilVeTudo } });
        try
        {
            var daAna = await NovoNegocioAsync(C.Ana);
            await EsperarAsync(await GravarAsync(ana, daAna, campo.Id, "não pode"), HttpStatusCode.Forbidden);
            Assert.True(Estado(await EstadoAsync(ana, campo.Chave, daAna), "bloqueado"));

            var daDora = await NovoNegocioAsync(C.Dora);
            await EsperarAsync(await GravarAsync(dora, daDora, campo.Id, "pode"), HttpStatusCode.NoContent);
            // Administrador edita sempre.
            await EsperarAsync(await GravarAsync(admin, daAna, campo.Id, "admin pode"), HttpStatusCode.NoContent);
            // Reenviar o mesmo valor, sem mudar, não conta como edição.
            await EsperarAsync(await GravarAsync(ana, daAna, campo.Id, "admin pode"), HttpStatusCode.NoContent);
        }
        finally { await RemoverCampoAsync(admin, campo.Id); }
    }

    [Fact]
    public async Task Obrigatorio_para_usuario_vale_so_para_ele_mesmo_quando_o_campo_nao_vem_no_corpo()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var caio = await ComoAsync(Cenario.EmailCaio);
        var campo = await NovoCampoAsync(admin, new { Obrigatorio = true, ObrigatorioParaUsuarios = new[] { C.Ana } });
        try
        {
            var daAna = await NovoNegocioAsync(C.Ana);
            var corpo = await EsperarAsync(await GravarAsync(ana, daAna, C.CampoDesconto, 10), HttpStatusCode.UnprocessableEntity);
            Assert.Contains("Preencha o campo", corpo);
            Assert.True(Estado(await EstadoAsync(ana, campo.Chave, daAna), "obrigatorio"));

            var doCaio = await NovoNegocioAsync(C.Caio);
            await EsperarAsync(await GravarAsync(caio, doCaio, C.CampoDesconto, 10), HttpStatusCode.NoContent);
            Assert.False(Estado(await EstadoAsync(caio, campo.Chave, doCaio), "obrigatorio"));

            var ambos = new Dictionary<string, object?> { [campo.Id.ToString()] = "preenchido", [C.CampoDesconto.ToString()] = 10 };
            await EsperarAsync(await ana.PutAsJsonAsync(Valores(daAna), new { valores = ambos }), HttpStatusCode.NoContent);
            await EsperarAsync(await GravarAsync(ana, daAna, campo.Id, null), HttpStatusCode.UnprocessableEntity);
        }
        finally { await RemoverCampoAsync(admin, campo.Id); }
    }

    [Fact]
    public async Task Campo_do_sistema_editavel_por_recusa_alteracao_de_quem_nao_esta_na_lista()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var valor = await CampoNativoAsync("Negocio_Valor");
        await EsperarAsync(await PatchAsync(admin, $"/odata/Campos({valor})", new { EditavelPorUsuarios = new[] { C.Caio } }), HttpStatusCode.OK);
        try
        {
            var negocio = await NovoNegocioAsync(C.Ana);
            var corpo = await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({negocio})", new { Valor = 1234m }), HttpStatusCode.Forbidden);
            Assert.Contains("não pode editar", corpo);
            await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({negocio})", new { Titulo = Unico("Só o título") }), HttpStatusCode.OK);
            Assert.True(Estado(await EstadoAsync(ana, "Negocio_Valor", negocio), "bloqueado"));
        }
        finally
        {
            await EsperarAsync(await PatchAsync(admin, $"/odata/Campos({valor})", new { EditavelPorUsuarios = Array.Empty<long>() }), HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task Campo_do_sistema_obrigatorio_vale_ao_criar_para_quem_esta_na_lista()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var caio = await ComoAsync(Cenario.EmailCaio);
        var previsao = await CampoNativoAsync("Negocio_PrevisaoFechamento");
        await EsperarAsync(await PatchAsync(admin, $"/odata/Campos({previsao})", new { Obrigatorio = true, ObrigatorioParaUsuarios = new[] { C.Caio } }), HttpStatusCode.OK);
        try
        {
            object Novo(string titulo) => new { Titulo = Unico(titulo), ClienteId = C.ClienteA, FunilId = C.FunilPadrao, EtapaId = C.EtapaPadrao };

            // Estado de registro novo: a exigência aparece só para quem está na lista.
            Assert.True(Estado(await EstadoAsync(caio, "Negocio_PrevisaoFechamento"), "obrigatorio"));
            Assert.False(Estado(await EstadoAsync(ana, "Negocio_PrevisaoFechamento"), "obrigatorio"));

            var corpo = await EsperarAsync(await caio.PostAsync("/odata/Negocios", Json(Novo("Sem previsão"))), HttpStatusCode.UnprocessableEntity);
            Assert.Contains("Preencha o campo", corpo);
            await CriarAsync(ana, "/odata/Negocios", Novo("Da Ana sem previsão"));

            // Registro antigo sem o valor continua editável (o obrigatório fixo só pesa ao apagar o próprio valor).
            var antigo = await NovoNegocioAsync(C.Caio);
            await EsperarAsync(await PatchAsync(caio, $"/odata/Negocios({antigo})", new { Titulo = Unico("Renomeado") }), HttpStatusCode.OK);
        }
        finally
        {
            await EsperarAsync(await PatchAsync(admin, $"/odata/Campos({previsao})", new { Obrigatorio = false, ObrigatorioParaUsuarios = Array.Empty<long>() }), HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task Cadastro_do_campo_valida_as_listas()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await EsperarAsync(await admin.PostAsync("/odata/Campos", Json(new { Nome = Unico("Lista ruim"), Tipo = "Texto", EntidadeAlvo = "Negocio", EditavelPorUsuarios = new[] { 999999999L } })),
            HttpStatusCode.UnprocessableEntity);
        var nativo = await CampoNativoAsync("Negocio_Titulo");
        await EsperarAsync(await PatchAsync(admin, $"/odata/Campos({nativo})", new { VisivelParaPerfis = new[] { C.PerfilVendedor } }), HttpStatusCode.UnprocessableEntity);

        var campo = await NovoCampoAsync(admin, new { VisivelParaUsuarios = new[] { C.Ana, C.Ana, C.Caio } });
        try
        {
            var salvo = await Api.NoBancoAsync(C.EmpresaA, db => db.Campos.AsNoTracking().SingleAsync(c => c.Id == campo.Id));
            Assert.Equal(new[] { C.Ana, C.Caio }, salvo.VisivelParaUsuarios);
        }
        finally { await RemoverCampoAsync(admin, campo.Id); }
    }
}
