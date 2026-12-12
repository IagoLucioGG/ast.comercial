using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Regras do funil: quem pode ver (usuários, equipes, perfis), ganhar só na última etapa,
/// remanejamento entre funis (regra do funil + permissão do perfil) e motivos de perda por funil.
/// Os funis são criados pela API do admin (o que também descarta o cache de acesso dos usuários).
/// </summary>
public class FunilRegrasTests(ApiFixture api) : TesteApi(api)
{
    /// <summary>Funil com duas etapas, criado pelo admin com as configurações informadas.</summary>
    private async Task<(long Funil, long Primeira, long Ultima)> NovoFunilAsync(object? config = null)
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var funil = IdDe(await CriarAsync(admin, "/odata/Funis", new { Nome = Unico("Funil"), Ordem = 20 }));
        var e1 = IdDe(await CriarAsync(admin, $"/odata/Funis({funil})/Etapas", new { Nome = "Início", Ordem = 1 }));
        var e2 = IdDe(await CriarAsync(admin, $"/odata/Funis({funil})/Etapas", new { Nome = "Fechamento", Ordem = 2 }));
        if (config is not null)
            await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({funil})", config), HttpStatusCode.OK);
        return (funil, e1, e2);
    }

    private Task<long> NegocioNoFunilAsync(long responsavel, long funil, long etapa)
        => NovoNegocioAsync(responsavel, ajuste: n => (n.FunilId, n.EtapaId) = (funil, etapa));

    private static async Task<HashSet<long>> FunisVisiveisAsync(HttpClient http)
        => [.. (await ListaAsync(http, "/odata/Negocios@Funis?$select=Id")).Select(f => Prop(f, "Id").GetInt64())];

    // ---- Quem pode ver o funil ----

    [Fact]
    public async Task Funil_restrito_a_usuarios_some_para_os_outros()
    {
        var (funil, etapa, _) = await NovoFunilAsync(new { UsuariosPermitidos = new[] { C.Ana } });
        var doCaio = await NegocioNoFunilAsync(C.Caio, funil, etapa);
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var dora = await ComoAsync(Cenario.EmailDora);
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        Assert.Contains(funil, await FunisVisiveisAsync(ana));
        Assert.DoesNotContain(funil, await FunisVisiveisAsync(dora));
        Assert.DoesNotContain(funil, (await ListaAsync(dora, "/odata/Funis?$select=Id")).Select(f => Prop(f, "Id").GetInt64()));
        // Dora vê todos os negócios pelo escopo, mas não os do funil restrito.
        Assert.Empty(await IdsVisiveisAsync(dora, doCaio));
        await EsperarAsync(await dora.GetAsync($"/odata/Negocios({doCaio})"), HttpStatusCode.NotFound);
        // Administrador vê tudo.
        Assert.Contains(funil, await FunisVisiveisAsync(admin));
        Assert.Equal([doCaio], await IdsVisiveisAsync(admin, doCaio));
    }

    [Fact]
    public async Task Responsavel_e_colaborador_continuam_vendo_o_negocio_no_funil_restrito()
    {
        var (funil, etapa, _) = await NovoFunilAsync(new { UsuariosPermitidos = new[] { C.Ana } });
        var daDora = await NegocioNoFunilAsync(C.Dora, funil, etapa);
        var doCaio = await NegocioNoFunilAsync(C.Caio, funil, etapa);
        using var dora = await ComoAsync(Cenario.EmailDora);
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        Assert.Equal([daDora], await IdsVisiveisAsync(dora, daDora, doCaio));

        await EsperarAsync(await admin.PutAsJsonAsync($"/api/negocios/{doCaio}/colaboradores", new { usuarioIds = new[] { C.Dora } }), HttpStatusCode.OK);
        Assert.Equal([daDora, doCaio], await IdsVisiveisAsync(dora, daDora, doCaio));
    }

    [Fact]
    public async Task Funil_liberado_por_equipe_e_por_perfil()
    {
        var (porEquipe, e1, _) = await NovoFunilAsync(new { EquipesPermitidas = new[] { C.EquipeNorte } });
        var (porPerfil, e2, _) = await NovoFunilAsync(new { PerfisPermitidos = new[] { C.PerfilVeTudo } });
        var noEquipe = await NegocioNoFunilAsync(C.Caio, porEquipe, e1);
        var noPerfil = await NegocioNoFunilAsync(C.Caio, porPerfil, e2);
        using var bruno = await ComoAsync(Cenario.EmailBruno); // equipe Norte
        using var dora = await ComoAsync(Cenario.EmailDora);   // perfil "Vê tudo"

        var visiveisBruno = await FunisVisiveisAsync(bruno);
        Assert.Contains(porEquipe, visiveisBruno);
        Assert.DoesNotContain(porPerfil, visiveisBruno);

        var visiveisDora = await FunisVisiveisAsync(dora);
        Assert.Contains(porPerfil, visiveisDora);
        Assert.DoesNotContain(porEquipe, visiveisDora);
        Assert.Equal([noPerfil], await IdsVisiveisAsync(dora, noEquipe, noPerfil));
    }

    [Fact]
    public async Task Nao_cria_negocio_em_funil_sem_acesso()
    {
        var (funil, etapa, _) = await NovoFunilAsync(new { UsuariosPermitidos = new[] { C.Ana } });
        using var dora = await ComoAsync(Cenario.EmailDora);

        var corpo = await EsperarAsync(await dora.PostAsync("/odata/Negocios", Json(new
        {
            Titulo = "Sem acesso", ClienteId = C.ClienteA, FunilId = funil, EtapaId = etapa,
        })), HttpStatusCode.Forbidden);
        Assert.Contains("não tem acesso", corpo);
    }

    [Fact]
    public async Task Liberar_o_funil_vale_na_hora()
    {
        var (funil, _, _) = await NovoFunilAsync(new { UsuariosPermitidos = new[] { C.Ana } });
        using var dora = await ComoAsync(Cenario.EmailDora);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        Assert.DoesNotContain(funil, await FunisVisiveisAsync(dora));

        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({funil})", new { UsuariosPermitidos = Array.Empty<long>() }), HttpStatusCode.OK);

        Assert.Contains(funil, await FunisVisiveisAsync(dora));
    }

    [Fact]
    public async Task Lista_de_acesso_com_usuario_inexistente_e_recusada()
    {
        var (funil, _, _) = await NovoFunilAsync();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({funil})", new { UsuariosPermitidos = new[] { 999999L } }), HttpStatusCode.UnprocessableEntity);
    }

    // ---- Ganhar só na última etapa ----

    [Fact]
    public async Task Ganhar_so_na_ultima_etapa()
    {
        var (funil, primeira, ultima) = await NovoFunilAsync(new { GanharSomenteUltimaEtapa = true });
        var id = await NegocioNoFunilAsync(C.Ana, funil, primeira);
        using var ana = await ComoAsync(Cenario.EmailAna);

        var pendencias = await (await ana.GetAsync($"/odata/Negocios({id})/PendenciasGanho")).Content.ReadAsStringAsync();
        Assert.Contains("só permite ganhar na última etapa", pendencias);
        var corpo = await EsperarAsync(await ana.PostAsync($"/odata/Negocios({id})/Ganhar", null), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Fechamento", corpo);

        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { EtapaId = ultima }), HttpStatusCode.OK);
        await EsperarAsync(await ana.PostAsync($"/odata/Negocios({id})/Ganhar", null), HttpStatusCode.NoContent);
    }

    // ---- Remanejamento ----

    [Fact]
    public async Task Funil_que_nao_permite_remanejar_segura_o_negocio()
    {
        var (origem, etapa, _) = await NovoFunilAsync(new { Remanejamento = "Nenhum" });
        var (destino, etapaDestino, _) = await NovoFunilAsync();
        var id = await NegocioNoFunilAsync(C.Ana, origem, etapa);
        using var ana = await ComoAsync(Cenario.EmailAna);

        var corpo = await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { FunilId = destino, EtapaId = etapaDestino }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("não permite remanejar", corpo);
        Assert.Equal(origem, (await LerNegocioAsync(id)).FunilId);
    }

    [Fact]
    public async Task Remanejar_so_para_os_funis_da_lista()
    {
        var (permitido, etapaPermitido, _) = await NovoFunilAsync();
        var (outro, etapaOutro, _) = await NovoFunilAsync();
        var (origem, etapa, _) = await NovoFunilAsync(new { Remanejamento = "Lista", FunisDestino = new[] { permitido } });
        var id = await NegocioNoFunilAsync(C.Ana, origem, etapa);
        using var ana = await ComoAsync(Cenario.EmailAna);

        var corpo = await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { FunilId = outro, EtapaId = etapaOutro }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("só permite remanejar", corpo);

        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { FunilId = permitido, EtapaId = etapaPermitido }), HttpStatusCode.OK);
        var n = await LerNegocioAsync(id);
        Assert.Equal((permitido, etapaPermitido), (n.FunilId, n.EtapaId));
    }

    [Fact]
    public async Task Lista_de_destinos_vazia_e_recusada()
    {
        var (funil, _, _) = await NovoFunilAsync();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var corpo = await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({funil})", new { Remanejamento = "Lista" }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("funil de destino", corpo);
    }

    [Fact]
    public async Task Nao_remaneja_para_funil_sem_acesso()
    {
        var (origem, etapa, _) = await NovoFunilAsync();
        var (restrito, etapaRestrito, _) = await NovoFunilAsync(new { UsuariosPermitidos = new[] { C.Ana } });
        var id = await NegocioNoFunilAsync(C.Dora, origem, etapa);
        using var dora = await ComoAsync(Cenario.EmailDora);

        await EsperarAsync(await PatchAsync(dora, $"/odata/Negocios({id})", new { FunilId = restrito, EtapaId = etapaRestrito }), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Perfil_sem_permissao_de_remanejar_recebe_403_e_ainda_move_de_etapa()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var resp = await admin.PostAsJsonAsync("/api/permissoes/perfis", new { nome = Unico("Sem remanejar"), copiarDeId = C.PerfilVendedor });
        await EsperarAsync(resp, HttpStatusCode.OK);
        var perfil = IdDe(await LerJsonAsync(resp));
        var email = $"{Guid.NewGuid():N}@teste.local";
        var usuario = IdDe(await CriarAsync(admin, "/odata/Usuarios", new { Nome = "Sem remanejar", Email = email, Senha = ApiFixture.SenhaPadrao, PerfilAcessoId = perfil }));
        var linha = new { perfilId = perfil, entidade = "Negocio", podeVer = true, podeCriar = true, podeEditar = true, podeExcluir = false, escopo = "Proprios", podeRemanejar = false };
        await EsperarAsync(await admin.PutAsJsonAsync("/api/permissoes", new { permissoes = new[] { linha } }), HttpStatusCode.OK);

        var (origem, primeira, ultima) = await NovoFunilAsync();
        var (destino, etapaDestino, _) = await NovoFunilAsync();
        var id = await NegocioNoFunilAsync(usuario, origem, primeira);
        using var http = await Api.ClienteAsync(email);

        var minhas = await (await http.GetAsync("/api/permissoes/minhas")).Content.ReadAsStringAsync();
        Assert.Contains("\"podeRemanejar\":false", minhas);
        var corpo = await EsperarAsync(await PatchAsync(http, $"/odata/Negocios({id})", new { FunilId = destino, EtapaId = etapaDestino }), HttpStatusCode.Forbidden);
        Assert.Contains("remanejar", corpo);
        await EsperarAsync(await PatchAsync(http, $"/odata/Negocios({id})", new { EtapaId = ultima }), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Vendedor_padrao_pode_remanejar_por_padrao()
    {
        var (origem, etapa, _) = await NovoFunilAsync();
        var (destino, etapaDestino, _) = await NovoFunilAsync();
        var id = await NegocioNoFunilAsync(C.Ana, origem, etapa);
        using var ana = await ComoAsync(Cenario.EmailAna);

        await EsperarAsync(await PatchAsync(ana, $"/odata/Negocios({id})", new { FunilId = destino, EtapaId = etapaDestino }), HttpStatusCode.OK);
    }

    // ---- Motivos de perda por funil ----

    [Fact]
    public async Task Motivo_de_outro_funil_nao_vale_e_motivo_sem_funil_vale_para_todos()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var resp = await admin.PostAsJsonAsync("/odata/AdminCadastros/motivos-perda", new { nome = Unico("Só no rígido"), funis = new[] { C.FunilRigido } });
        await EsperarAsync(resp, HttpStatusCode.OK);
        var json = await LerJsonAsync(resp);
        var soRigido = IdDe(json);
        Assert.Equal(C.FunilRigido, Prop(json, "funis")[0].GetInt64());

        var noPadrao = await NovoNegocioAsync(C.Ana);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var corpo = await EsperarAsync(await ana.PostAsync($"/odata/Negocios({noPadrao})/Perder", Json(new { MotivoPerdaId = soRigido })), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("não vale para o funil", corpo);

        // O motivo do cenário não tem funil: vale para todos.
        await EsperarAsync(await ana.PostAsync($"/odata/Negocios({noPadrao})/Perder", Json(new { MotivoPerdaId = C.MotivoPerda })), HttpStatusCode.NoContent);

        var noRigido = await NovoNegocioAsync(C.Ana, funilId: C.FunilRigido);
        await EsperarAsync(await ana.PostAsync($"/odata/Negocios({noRigido})/Perder", Json(new { MotivoPerdaId = soRigido })), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Motivo_com_funil_inexistente_e_recusado_e_edicao_troca_os_funis()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await EsperarAsync(await admin.PostAsJsonAsync("/odata/AdminCadastros/motivos-perda", new { nome = Unico("X"), funis = new[] { 999999L } }), HttpStatusCode.UnprocessableEntity);

        var resp = await admin.PostAsJsonAsync("/odata/AdminCadastros/motivos-perda", new { nome = Unico("Troca") });
        var id = IdDe(await LerJsonAsync(resp));
        await EsperarAsync(await admin.PatchAsJsonAsync($"/odata/AdminCadastros/motivos-perda/{id}", new { funis = new[] { C.FunilPadrao } }), HttpStatusCode.OK);

        var motivo = await Api.NoBancoAsync(C.EmpresaA, db => db.MotivosPerda.AsNoTracking().SingleAsync(m => m.Id == id));
        Assert.Equal([C.FunilPadrao], motivo.Funis);
    }
}
