using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Aceite do cliente (COM-NEG): novo negócio com responsável e previsão, troca de responsável, negócio fechado não
/// muda de etapa, checklist manual obrigatório e pendências do ganho, reagendar e concluir atividades.
/// </summary>
public class AceiteNegociosTests(ApiFixture api) : TesteApi(api)
{
    /// <summary>Funil novo com duas etapas, só para o teste.</summary>
    private Task<(long Funil, long Etapa1, long Etapa2)> FunilAsync()
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var funil = new Funil { EmpresaId = C.EmpresaA, Nome = Unico("Funil aceite"), Ordem = 83 };
            db.Funis.Add(funil);
            await db.SaveChangesAsync();
            var e1 = new EtapaFunil { EmpresaId = C.EmpresaA, FunilId = funil.Id, Nome = "Primeira", Ordem = 1 };
            var e2 = new EtapaFunil { EmpresaId = C.EmpresaA, FunilId = funil.Id, Nome = "Última", Ordem = 2 };
            db.EtapasFunil.AddRange(e1, e2);
            await db.SaveChangesAsync();
            return (funil.Id, e1.Id, e2.Id);
        });

    private object CorpoNegocio(object? extra = null)
    {
        var basico = new Dictionary<string, object?>
        {
            ["Titulo"] = Unico("Negócio novo"), ["ClienteId"] = C.ClienteA, ["FunilId"] = C.FunilPadrao, ["EtapaId"] = C.EtapaPadrao,
        };
        if (extra is not null)
            foreach (var p in extra.GetType().GetProperties()) basico[p.Name] = p.GetValue(extra);
        return basico;
    }

    [Fact]
    public async Task Novo_negocio_vai_para_quem_criou_ou_para_o_responsavel_escolhido_com_a_previsao()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        var seu = await CriarAsync(ana, "/odata/Negocios", CorpoNegocio());
        Assert.Equal(C.Ana, Prop(seu, "ResponsavelId").GetInt64());

        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var escolhido = await CriarAsync(admin, "/odata/Negocios", CorpoNegocio(new { ResponsavelId = C.Caio, PrevisaoFechamento = "2030-01-15T00:00:00Z" }));
        var id = IdDe(escolhido);
        var gravado = await LerNegocioAsync(id);
        Assert.Equal(C.Caio, gravado.ResponsavelId);
        Assert.Equal(new DateTime(2030, 1, 15), gravado.PrevisaoFechamento!.Value.Date);

        var corpo = await EsperarAsync(await admin.PostAsJsonAsync("/odata/Negocios", CorpoNegocio(new { ResponsavelId = 999_999_999L })), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("responsável informado não existe", corpo);
    }

    [Fact]
    public async Task Trocar_o_responsavel_passa_o_negocio_para_a_carteira_do_outro()
    {
        var id = await NovoNegocioAsync(C.Ana);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var caio = await ComoAsync(Cenario.EmailCaio);
        Assert.Contains(id, await IdsVisiveisAsync(ana, id));
        Assert.DoesNotContain(id, await IdsVisiveisAsync(caio, id));

        await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({id})", new { ResponsavelId = C.Caio }), HttpStatusCode.OK);

        Assert.DoesNotContain(id, await IdsVisiveisAsync(ana, id));
        Assert.Contains(id, await IdsVisiveisAsync(caio, id));
        var corpo = await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({id})", new { ResponsavelId = 999_999_999L }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("responsável informado não existe", corpo);
        Assert.Equal(C.Caio, (await LerNegocioAsync(id)).ResponsavelId);
    }

    [Fact]
    public async Task Negocio_fechado_nao_muda_de_etapa_ate_ser_reaberto()
    {
        var (funil, etapa1, etapa2) = await FunilAsync();
        var id = await NovoNegocioAsync(C.Ana, funilId: funil, ajuste: n =>
        {
            n.EtapaId = etapa1;
            n.StatusId = C.StatusGanho;
            n.FechadoEm = DateTime.UtcNow;
        });
        using var ana = await ComoAsync(Cenario.EmailAna);

        var corpo = await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { EtapaId = etapa2 }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Negócio fechado não muda de etapa nem de funil", corpo);

        using var gil = await ComoAsync(Cenario.EmailGil);
        await EsperarAsync(await gil.PostAsync($"/odata/Negocios({id})/Reabrir", null), HttpStatusCode.NoContent);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { EtapaId = etapa2 }), HttpStatusCode.OK);
        Assert.Equal(etapa2, (await LerNegocioAsync(id)).EtapaId);
    }

    [Fact]
    public async Task Item_obrigatorio_do_checklist_trava_a_etapa_e_aparece_nas_pendencias_do_ganho_ate_ser_marcado()
    {
        var (funil, etapa1, etapa2) = await FunilAsync();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var checklist = IdDe(await CriarAsync(admin, "/odata/ChecklistsEtapa", new { EtapaFunilId = etapa1, Nome = "Antes de avançar" }));
        var item = IdDe(await CriarAsync(admin, "/odata/ItensChecklistEtapa", new { ChecklistEtapaId = checklist, Texto = "Enviar contrato", Obrigatorio = true }));
        var id = await NovoNegocioAsync(C.Ana, funilId: funil, ajuste: n => n.EtapaId = etapa1);
        using var ana = await ComoAsync(Cenario.EmailAna);

        async Task<List<string>> PendenciasDoGanhoAsync()
        {
            var resp = await ana.GetAsync($"/odata/Negocios({id})/PendenciasGanho");
            await EsperarAsync(resp, HttpStatusCode.OK);
            return [.. Prop(await LerJsonAsync(resp), "pendencias").EnumerateArray().Select(p => p.GetString() ?? "")];
        }

        var bloqueado = await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { EtapaId = etapa2 }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Conclua os itens obrigatórios da etapa Primeira", bloqueado);
        Assert.Contains("Enviar contrato", bloqueado);
        Assert.Contains(await PendenciasDoGanhoAsync(), p => p.Contains("Enviar contrato"));
        var ganhar = await EsperarAsync(await ana.PostAsync($"/odata/Negocios({id})/Ganhar", null), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Enviar contrato", ganhar);

        await EsperarAsync(await ana.PostAsync($"/odata/Negocios({id})/MarcarItemChecklist", Json(new { ItemId = item, Concluido = true })), HttpStatusCode.OK);
        Assert.DoesNotContain(await PendenciasDoGanhoAsync(), p => p.Contains("Enviar contrato"));

        // Desmarcar volta a travar; marcar de novo libera a etapa.
        await EsperarAsync(await ana.PostAsync($"/odata/Negocios({id})/MarcarItemChecklist", Json(new { ItemId = item, Concluido = false })), HttpStatusCode.OK);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { EtapaId = etapa2 }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await ana.PostAsync($"/odata/Negocios({id})/MarcarItemChecklist", Json(new { ItemId = item, Concluido = true })), HttpStatusCode.OK);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { EtapaId = etapa2 }), HttpStatusCode.OK);
        Assert.Equal(etapa2, (await LerNegocioAsync(id)).EtapaId);
    }

    [Fact]
    public async Task Reagendar_muda_so_o_vencimento_e_concluir_varias_marca_todas_como_feitas()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        var vencimento = DateTime.UtcNow.AddDays(1);
        var ids = new List<long>();
        for (var i = 1; i <= 3; i++)
            ids.Add(IdDe(await CriarAsync(ana, "/odata/Atividades", new { Titulo = Unico($"Atividade {i}"), DataVencimento = vencimento.ToString("O") })));

        var novaData = DateTime.UtcNow.AddDays(7);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Atividades({ids[0]})", new { DataVencimento = novaData.ToString("O") }), HttpStatusCode.OK);
        var reagendada = await Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.AsNoTracking().SingleAsync(a => a.Id == ids[0]));
        Assert.False(reagendada.Concluida);
        Assert.Equal(novaData.Date, reagendada.DataVencimento!.Value.Date);
        Assert.Equal(C.Ana, reagendada.ResponsavelId);

        // "Concluir" das selecionadas = uma chamada de concluir por atividade.
        foreach (var id in ids) await EsperarAsync(await ana.PostAsync($"/odata/Atividades({id})/Concluir", null), HttpStatusCode.NoContent);
        var feitas = await Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.AsNoTracking().Where(a => ids.Contains(a.Id)).ToListAsync());
        Assert.All(feitas, a =>
        {
            Assert.True(a.Concluida);
            Assert.NotNull(a.ConcluidaEm);
        });
    }
}
