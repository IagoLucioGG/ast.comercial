using System.Net;
using System.Text;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Base dos testes de integração: acesso à API, ao cenário e atalhos de HTTP/JSON.</summary>
[Collection(ColecaoApi.Nome)]
public abstract class TesteApi(ApiFixture api)
{
    protected ApiFixture Api { get; } = api;
    protected Cenario C => Api.Cenario;

    protected Task<HttpClient> ComoAsync(string email)
        => email == Cenario.EmailAdminA ? Api.ClienteAsync(email, Cenario.SenhaAdminA) : Api.ClienteAsync(email);

    /// <summary>Negócio novo na empresa A, gravado direto no banco (aberto, no funil padrão).</summary>
    protected Task<long> NovoNegocioAsync(long responsavelId, decimal? valor = 1000m, string titulo = "Negócio de teste",
        long? funilId = null, long? moedaId = null, Action<Negocio>? ajuste = null)
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var funil = funilId ?? C.FunilPadrao;
            var n = new Negocio
            {
                EmpresaId = C.EmpresaA, Titulo = titulo, ClienteId = C.ClienteA, FunilId = funil,
                EtapaId = funil == C.FunilRigido ? C.EtapaRigida : C.EtapaPadrao,
                StatusId = C.StatusAberto, ResponsavelId = responsavelId, Valor = valor, MoedaId = moedaId,
            };
            ajuste?.Invoke(n);
            db.Negocios.Add(n);
            await db.SaveChangesAsync();
            return n.Id;
        });

    protected Task<Negocio> LerNegocioAsync(long id)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Negocios.IgnoreQueryFilters().AsNoTracking().SingleAsync(n => n.Id == id));

    /// <summary>Corpo JSON com os nomes como escritos (PascalCase), como o OData espera.</summary>
    protected static StringContent Json(object corpo)
        => new(JsonSerializer.Serialize(corpo), Encoding.UTF8, "application/json");

    protected static Task<HttpResponseMessage> PatchAsync(HttpClient http, string url, object corpo)
        => http.PatchAsync(url, Json(corpo));

    protected static async Task<JsonElement> LerJsonAsync(HttpResponseMessage resp)
    {
        var texto = await resp.Content.ReadAsStringAsync();
        return JsonDocument.Parse(texto).RootElement.Clone();
    }

    /// <summary>
    /// Confere o status e devolve a mensagem de erro já decodificada ({"erro": "..."}), ou o corpo como veio.
    /// A mensagem de falha do teste mostra o corpo recebido.
    /// </summary>
    protected static async Task<string> EsperarAsync(HttpResponseMessage resp, HttpStatusCode esperado)
    {
        var corpo = await resp.Content.ReadAsStringAsync();
        Assert.True(resp.StatusCode == esperado,
            $"{resp.RequestMessage?.Method} {resp.RequestMessage?.RequestUri?.PathAndQuery}: esperado {(int)esperado}, veio {(int)resp.StatusCode}. Corpo: {corpo}");
        try
        {
            using var json = JsonDocument.Parse(corpo);
            if (json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("erro", out var erro))
                return erro.GetString() ?? corpo;
        }
        catch (JsonException) { }
        return corpo;
    }

    /// <summary>Ids dos negócios devolvidos por GET /odata/Negocios (filtrando pelos ids informados).</summary>
    protected static async Task<HashSet<long>> IdsVisiveisAsync(HttpClient http, params long[] ids)
    {
        var filtro = string.Join(",", ids);
        var resp = await http.GetAsync($"/odata/Negocios?$select=Id&$filter=Id in ({filtro})");
        await EsperarAsync(resp, HttpStatusCode.OK);
        var json = await LerJsonAsync(resp);
        return json.GetProperty("value").EnumerateArray().Select(v => v.GetProperty("Id").GetInt64()).ToHashSet();
    }
}
