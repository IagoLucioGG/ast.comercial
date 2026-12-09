using System.Net;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Ganhar, perder e reabrir: permissões do perfil e regras do funil, pela API.</summary>
public class FechamentoNegocioTests(ApiFixture api) : TesteApi(api)
{
    private static string Acao(long id, string acao) => $"/odata/Negocios({id})/{acao}";

    [Fact]
    public async Task Vendedor_ganha_o_seu_negocio()
    {
        var id = await NovoNegocioAsync(C.Ana);
        using var ana = await ComoAsync(Cenario.EmailAna);

        await EsperarAsync(await ana.PostAsync(Acao(id, "Ganhar"), null), HttpStatusCode.NoContent);

        var n = await LerNegocioAsync(id);
        Assert.Equal(C.StatusGanho, n.StatusId);
        Assert.NotNull(n.FechadoEm);
    }

    [Fact]
    public async Task Ganhar_duas_vezes_da_422()
    {
        var id = await NovoNegocioAsync(C.Ana);
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.PostAsync(Acao(id, "Ganhar"), null), HttpStatusCode.NoContent);

        var corpo = await EsperarAsync(await ana.PostAsync(Acao(id, "Ganhar"), null), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("já está ganho", corpo);
    }

    [Fact]
    public async Task Perfil_sem_ganhar_perder_recebe_403()
    {
        var id = await NovoNegocioAsync(C.Edu);
        using var edu = await ComoAsync(Cenario.EmailEdu);

        await EsperarAsync(await edu.PostAsync(Acao(id, "Ganhar"), null), HttpStatusCode.Forbidden);
        await EsperarAsync(await edu.PostAsync(Acao(id, "Perder"), Json(new { })), HttpStatusCode.Forbidden);

        Assert.Equal(C.StatusAberto, (await LerNegocioAsync(id)).StatusId);
    }

    [Fact]
    public async Task Nao_ganha_negocio_que_nao_pode_ver()
    {
        var doCaio = await NovoNegocioAsync(C.Caio);
        using var ana = await ComoAsync(Cenario.EmailAna);

        await EsperarAsync(await ana.PostAsync(Acao(doCaio, "Ganhar"), null), HttpStatusCode.NotFound);
        Assert.Equal(C.StatusAberto, (await LerNegocioAsync(doCaio)).StatusId);
    }

    [Fact]
    public async Task Nao_ganha_negocio_que_ve_mas_nao_pode_editar()
    {
        var doCaio = await NovoNegocioAsync(C.Caio);
        using var dora = await ComoAsync(Cenario.EmailDora);

        await EsperarAsync(await dora.PostAsync(Acao(doCaio, "Ganhar"), null), HttpStatusCode.Forbidden);
        Assert.Equal(C.StatusAberto, (await LerNegocioAsync(doCaio)).StatusId);
    }

    [Fact]
    public async Task Vendedor_padrao_nao_reabre_e_gestor_reabre()
    {
        var id = await NovoNegocioAsync(C.Ana);
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var gil = await ComoAsync(Cenario.EmailGil);
        await EsperarAsync(await ana.PostAsync(Acao(id, "Ganhar"), null), HttpStatusCode.NoContent);

        await EsperarAsync(await ana.PostAsync(Acao(id, "Reabrir"), null), HttpStatusCode.Forbidden);
        await EsperarAsync(await gil.PostAsync(Acao(id, "Reabrir"), null), HttpStatusCode.NoContent);

        var n = await LerNegocioAsync(id);
        Assert.Equal(C.StatusAberto, n.StatusId);
        Assert.Null(n.FechadoEm);
    }

    [Fact]
    public async Task Reabrir_negocio_aberto_da_422()
    {
        var id = await NovoNegocioAsync(C.Gil);
        using var gil = await ComoAsync(Cenario.EmailGil);

        var corpo = await EsperarAsync(await gil.PostAsync(Acao(id, "Reabrir"), null), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("já está aberto", corpo);
    }

    [Fact]
    public async Task Perder_sem_motivo_em_funil_que_exige_da_422_e_com_motivo_perde()
    {
        var id = await NovoNegocioAsync(C.Ana, funilId: C.FunilRigido);
        using var ana = await ComoAsync(Cenario.EmailAna);

        var corpo = await EsperarAsync(await ana.PostAsync(Acao(id, "Perder"), Json(new { })), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("motivo", corpo);

        await EsperarAsync(await ana.PostAsync(Acao(id, "Perder"), Json(new { MotivoPerdaId = C.MotivoPerda })), HttpStatusCode.NoContent);
        var n = await LerNegocioAsync(id);
        Assert.Equal(C.StatusPerdido, n.StatusId);
        Assert.Equal(C.MotivoPerda, n.MotivoPerdaId);
    }

    [Fact]
    public async Task Perdido_nao_pode_ser_ganho_sem_reabrir()
    {
        var id = await NovoNegocioAsync(C.Ana);
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.PostAsync(Acao(id, "Perder"), Json(new { })), HttpStatusCode.NoContent);

        var corpo = await EsperarAsync(await ana.PostAsync(Acao(id, "Ganhar"), null), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Reabra", corpo);
    }

    [Fact]
    public async Task Funil_que_exige_produtos_bloqueia_ganho_sem_itens()
    {
        var id = await NovoNegocioAsync(C.Ana, funilId: C.FunilRigido);
        using var ana = await ComoAsync(Cenario.EmailAna);

        var corpo = await EsperarAsync(await ana.PostAsync(Acao(id, "Ganhar"), null), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Não é possível ganhar", corpo);
        Assert.Equal(C.StatusAberto, (await LerNegocioAsync(id)).StatusId);
    }

    [Fact]
    public async Task Patch_nao_muda_status_por_fora_das_acoes()
    {
        var id = await NovoNegocioAsync(C.Ana);
        using var ana = await ComoAsync(Cenario.EmailAna);

        var corpo = await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { StatusId = C.StatusGanho }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("use as ações", corpo);
        Assert.Equal(C.StatusAberto, (await LerNegocioAsync(id)).StatusId);
    }
}
