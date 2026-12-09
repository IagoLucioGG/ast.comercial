using System.Net;
using System.Net.Http.Json;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Realizado das metas e etiquetas de negócios (com o escopo de edição).</summary>
public class MetasEtiquetasTests(ApiFixture api) : TesteApi(api)
{
    [Fact]
    public async Task Realizado_de_valor_ganho_soma_os_ganhos_na_moeda_da_meta()
    {
        var agora = DateTime.UtcNow;
        Task<long> Ganho(decimal valor, long? moeda) => NovoNegocioAsync(C.Fabio, valor, "Meta", moedaId: moeda, ajuste: n =>
        {
            n.StatusId = C.StatusGanho;
            n.FechadoEm = agora;
        });
        await Ganho(3000m, null);         // sem moeda: conta na moeda padrão (BRL)
        await Ganho(2000m, C.MoedaBrl);
        await Ganho(7000m, C.MoedaUsd);   // outra moeda: fora
        await NovoNegocioAsync(C.Fabio, 5000m, "Meta aberta"); // aberto: fora
        await NovoNegocioAsync(C.Caio, 4000m, "Meta de outro", ajuste: n => { n.StatusId = C.StatusGanho; n.FechadoEm = agora; });

        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var inicio = new DateTime(agora.Year, agora.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        var fim = inicio.AddMonths(1).AddSeconds(-1);
        var criada = await admin.PostAsync("/odata/Metas", Json(new
        {
            Nome = "Meta do Fabio", Metrica = "ValorGanho", Alvo = 10000, MoedaId = C.MoedaBrl, UsuarioId = C.Fabio,
            Inicio = inicio.ToString("O"), Fim = fim.ToString("O"),
        }));
        await EsperarAsync(criada, HttpStatusCode.Created);
        var metaId = (await LerJsonAsync(criada)).GetProperty("Id").GetInt64();

        var resp = await admin.GetAsync($"/api/metas/progresso?usuarioId={C.Fabio}&inicio={inicio:O}&fim={fim:O}");
        await EsperarAsync(resp, HttpStatusCode.OK);
        var meta = (await LerJsonAsync(resp)).EnumerateArray().Single(m => m.GetProperty("id").GetInt64() == metaId);

        Assert.Equal(5000m, meta.GetProperty("realizado").GetDecimal());
        Assert.Equal(50m, meta.GetProperty("percentual").GetDecimal());
    }

    [Fact]
    public async Task Meta_de_valor_sem_moeda_e_recusada()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var resp = await admin.PostAsync("/odata/Metas", Json(new
        {
            Nome = "Sem moeda", Metrica = "ValorGanho", Alvo = 1000,
            Inicio = "2026-01-01T00:00:00Z", Fim = "2026-12-31T00:00:00Z",
        }));
        await EsperarAsync(resp, HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Vendedor_etiqueta_o_seu_negocio()
    {
        var id = await NovoNegocioAsync(C.Dora);
        using var dora = await ComoAsync(Cenario.EmailDora);

        await EsperarAsync(await dora.PutAsJsonAsync($"/api/negocios/{id}/etiquetas", new { etiquetaIds = new[] { C.EtiquetaVip } }), HttpStatusCode.OK);

        var marcadas = await Api.NoBancoAsync(C.EmpresaA, db => Task.FromResult(
            db.EtiquetasRegistro.Where(e => e.RegistroId == id && e.EntidadeAlvo == Domain.Entidades.EntidadeAlvo.Negocio).Select(e => e.EtiquetaId).ToList()));
        Assert.Equal([C.EtiquetaVip], marcadas);
    }

    [Fact]
    public async Task Etiquetar_negocio_fora_do_escopo_de_edicao_da_403()
    {
        var doCaio = await NovoNegocioAsync(C.Caio);
        using var dora = await ComoAsync(Cenario.EmailDora);

        await EsperarAsync(await dora.PutAsJsonAsync($"/api/negocios/{doCaio}/etiquetas", new { etiquetaIds = new[] { C.EtiquetaVip } }), HttpStatusCode.Forbidden);

        var marcadas = await Api.NoBancoAsync(C.EmpresaA, db => Task.FromResult(db.EtiquetasRegistro.Count(e => e.RegistroId == doCaio)));
        Assert.Equal(0, marcadas);
    }

    [Fact]
    public async Task Etiquetar_negocio_invisivel_da_404()
    {
        var doCaio = await NovoNegocioAsync(C.Caio);
        using var ana = await ComoAsync(Cenario.EmailAna);

        await EsperarAsync(await ana.PutAsJsonAsync($"/api/negocios/{doCaio}/etiquetas", new { etiquetaIds = new[] { C.EtiquetaVip } }), HttpStatusCode.NotFound);
    }
}
