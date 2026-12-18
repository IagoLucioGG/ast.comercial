using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Checklist da etapa com itens ligados a campos do negócio: concluído = campo preenchido; bloqueia avançar e ganhar.</summary>
public class ChecklistCamposTests(ApiFixture api) : TesteApi(api)
{
    /// <summary>Funil próprio com duas etapas (para não afetar os outros testes) e um checklist na primeira.</summary>
    private Task<(long Funil, long Etapa1, long Etapa2)> FunilAsync()
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var funil = new Funil { EmpresaId = C.EmpresaA, Nome = Unico("Funil checklist"), Ordem = 70 };
            db.Funis.Add(funil);
            await db.SaveChangesAsync();
            var e1 = new EtapaFunil { EmpresaId = C.EmpresaA, FunilId = funil.Id, Nome = "Qualificação", Ordem = 1 };
            var e2 = new EtapaFunil { EmpresaId = C.EmpresaA, FunilId = funil.Id, Nome = "Proposta", Ordem = 2 };
            db.EtapasFunil.AddRange(e1, e2);
            await db.SaveChangesAsync();
            return (funil.Id, e1.Id, e2.Id);
        });

    private Task<long> NegocioNoFunilAsync(long funil, long etapa, decimal? valor)
        => NovoNegocioAsync(C.Ana, valor: valor, funilId: funil, ajuste: n => n.EtapaId = etapa);

    private static async Task<JsonElement> ChecklistAsync(HttpClient http, long negocio)
    {
        var resp = await http.GetAsync($"/odata/Negocios({negocio})/Checklist");
        await EsperarAsync(resp, HttpStatusCode.OK);
        return await LerJsonAsync(resp);
    }

    private static JsonElement Item(JsonElement checklist, long itemId)
        => Prop(checklist, "Checklists").EnumerateArray().SelectMany(c => Prop(c, "Itens").EnumerateArray())
            .Single(i => Prop(i, "ItemId").GetInt64() == itemId);

    [Fact]
    public async Task Item_ligado_a_campo_conclui_ao_preencher_e_bloqueia_avancar_ate_la()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (funil, etapa1, etapa2) = await FunilAsync();
        var campo = await CriarAsync(admin, "/odata/Campos", new { Nome = Unico("Orçamento aprovado"), Tipo = "Texto", EntidadeAlvo = "Negocio" });
        var campoId = IdDe(campo);
        var valorNativo = await Api.NoBancoAsync(C.EmpresaA, db => db.Campos.IgnoreQueryFilters()
            .Where(c => c.EmpresaId == C.EmpresaA && c.Nativo && c.EntidadeAlvo == EntidadeAlvo.Negocio && c.Chave.EndsWith("_Valor"))
            .Select(c => c.Id).SingleAsync());

        var checklist = IdDe(await CriarAsync(admin, "/odata/ChecklistsEtapa", new { EtapaFunilId = etapa1, Nome = "Antes da proposta" }));
        var itemCampo = IdDe(await CriarAsync(admin, "/odata/ItensChecklistEtapa", new { ChecklistEtapaId = checklist, Texto = "Orçamento aprovado", Obrigatorio = true, CampoId = campoId }));
        var itemValor = IdDe(await CriarAsync(admin, "/odata/ItensChecklistEtapa", new { ChecklistEtapaId = checklist, Texto = "Valor informado", Obrigatorio = true, CampoId = valorNativo }));
        var id = await NegocioNoFunilAsync(funil, etapa1, valor: null);
        using var ana = await ComoAsync(Cenario.EmailAna);

        var antes = await ChecklistAsync(ana, id);
        Assert.False(Prop(Item(antes, itemCampo), "Concluido").GetBoolean());
        Assert.Equal(campoId, Prop(Item(antes, itemCampo), "CampoId").GetInt64());
        Assert.False(Prop(Item(antes, itemValor), "Concluido").GetBoolean());

        // Item de campo não se marca à mão.
        var marcar = await EsperarAsync(await ana.PostAsync($"/odata/Negocios({id})/MarcarItemChecklist", Json(new { ItemId = itemCampo, Concluido = true })), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("preencher o campo", marcar);

        var bloqueado = await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { EtapaId = etapa2 }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Orçamento aprovado", bloqueado);
        Assert.Contains("Valor informado", bloqueado);

        await EsperarAsync(await ana.PutAsJsonAsync($"/api/valores-campo/negocio/{id}", new { valores = new Dictionary<string, object> { [campoId.ToString()] = "Sim, pelo diretor" } }), HttpStatusCode.NoContent);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { Valor = 5000 }), HttpStatusCode.OK);

        var depois = await ChecklistAsync(ana, id);
        Assert.True(Prop(Item(depois, itemCampo), "Concluido").GetBoolean());
        Assert.True(Prop(Item(depois, itemValor), "Concluido").GetBoolean());
        Assert.Equal(0, Prop(depois, "ObrigatoriosTotal").GetInt32() - Prop(depois, "ObrigatoriosConcluidos").GetInt32());

        var progresso = await LerJsonAsync(await ana.GetAsync($"/odata/Funis({funil})/ChecklistProgresso"));
        var doNegocio = progresso.EnumerateArray().Single(p => Prop(p, "NegocioId").GetInt64() == id);
        Assert.Equal(0, Prop(doNegocio, "ObrigatoriosPendentes").GetInt32());

        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { EtapaId = etapa2 }), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Campo_do_item_precisa_ser_do_negocio()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (_, etapa1, _) = await FunilAsync();
        var deCliente = IdDe(await CriarAsync(admin, "/odata/Campos", new { Nome = Unico("Do cliente"), Tipo = "Texto", EntidadeAlvo = "Cliente" }));
        var checklist = IdDe(await CriarAsync(admin, "/odata/ChecklistsEtapa", new { EtapaFunilId = etapa1, Nome = "Conferência" }));

        await CriarAsync(admin, "/odata/ItensChecklistEtapa", new { ChecklistEtapaId = checklist, Texto = "X", CampoId = deCliente }, HttpStatusCode.UnprocessableEntity);
        await CriarAsync(admin, "/odata/ItensChecklistEtapa", new { ChecklistEtapaId = checklist, Texto = "Y", CampoId = 999999999L }, HttpStatusCode.UnprocessableEntity);
        var semCampo = await CriarAsync(admin, "/odata/ItensChecklistEtapa", new { ChecklistEtapaId = checklist, Texto = "Z", CampoId = 0 });
        Assert.Equal(JsonValueKind.Null, Prop(semCampo, "CampoId").ValueKind);
    }
}
