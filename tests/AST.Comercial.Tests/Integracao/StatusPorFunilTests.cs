using System.Net;
using System.Net.Http.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Status de andamento por funil (paridade 1.10): lista do funil, padrão, recusa fora do funil e remanejamento.</summary>
public class StatusPorFunilTests(ApiFixture api) : TesteApi(api)
{
    private sealed record Funis(long S1, long S2, long S3, long Configurado, long ConfiguradoEtapa, long Outro, long OutroEtapa, long Livre, long LivreEtapa);

    /// <summary>
    /// Três status de andamento novos (S1, S2, S3). Funil "Configurado": S1 e S2, padrão S2. Funil "Outro": S2 e S3, padrão S3.
    /// Funil "Livre": sem configuração (aceita todos).
    /// </summary>
    private Task<Funis> PrepararAsync()
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            StatusNegocio Novo(string nome, int ordem) => new() { EmpresaId = C.EmpresaA, Nome = Unico(nome), Ordem = ordem, TipoBase = TipoStatusNegocio.Aberto };
            var (s1, s2, s3) = (Novo("Em contato", 901), Novo("Em proposta", 902), Novo("Em fechamento", 903));
            db.StatusNegocios.AddRange(s1, s2, s3);
            await db.SaveChangesAsync();
            async Task<(long, long)> Funil(string nome, List<long> status, long? padrao)
            {
                var f = new Funil { EmpresaId = C.EmpresaA, Nome = Unico(nome), Ordem = 91, StatusNegocioIds = status, StatusNegocioPadraoId = padrao };
                db.Funis.Add(f);
                await db.SaveChangesAsync();
                var e = new EtapaFunil { EmpresaId = C.EmpresaA, FunilId = f.Id, Nome = "Início", Ordem = 1 };
                db.EtapasFunil.Add(e);
                await db.SaveChangesAsync();
                return (f.Id, e.Id);
            }
            var (c, ce) = await Funil("Funil configurado", [s1.Id, s2.Id], s2.Id);
            var (o, oe) = await Funil("Funil outro", [s2.Id, s3.Id], s3.Id);
            var (l, le) = await Funil("Funil livre", [], null);
            return new Funis(s1.Id, s2.Id, s3.Id, c, ce, o, oe, l, le);
        });

    private Task<long> NegocioAsync(long funil, long etapa, long? status)
        => NovoNegocioAsync(C.Fabio, 100m, "Status por funil", funil, ajuste: n => { n.EtapaId = etapa; n.StatusId = status; });

    private async Task<HttpResponseMessage> CriarNegocioAsync(HttpClient http, long funil, long etapa, long? status = null)
        => await http.PostAsync("/odata/Negocios", Json(new { Titulo = "Status por funil", ClienteId = C.ClienteA, FunilId = funil, EtapaId = etapa, StatusId = status }));

    [Fact]
    public async Task Negocio_novo_nasce_no_status_padrao_do_funil()
    {
        var f = await PrepararAsync();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var resp = await CriarNegocioAsync(admin, f.Configurado, f.ConfiguradoEtapa);
        await EsperarAsync(resp, HttpStatusCode.Created);
        Assert.Equal(f.S2, (await LerNegocioAsync(IdDe(await LerJsonAsync(resp)))).StatusId);
        var outro = await CriarNegocioAsync(admin, f.Outro, f.OutroEtapa);
        Assert.Equal(f.S3, (await LerNegocioAsync(IdDe(await LerJsonAsync(outro)))).StatusId);
        // Funil sem configuração: o padrão global de sempre (status Aberto da empresa).
        var livre = await CriarNegocioAsync(admin, f.Livre, f.LivreEtapa);
        Assert.Equal(C.StatusAberto, (await LerNegocioAsync(IdDe(await LerJsonAsync(livre)))).StatusId);
    }

    [Fact]
    public async Task Status_fora_do_funil_e_recusado_ao_criar_e_ao_editar()
    {
        var f = await PrepararAsync();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var msg = await EsperarAsync(await CriarNegocioAsync(admin, f.Configurado, f.ConfiguradoEtapa, f.S3), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("não está disponível", msg);
        var id = await NegocioAsync(f.Configurado, f.ConfiguradoEtapa, f.S2);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({id})", new { StatusId = f.S1 }), HttpStatusCode.OK);
        Assert.Equal(f.S1, (await LerNegocioAsync(id)).StatusId);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({id})", new { StatusId = f.S3 }), HttpStatusCode.UnprocessableEntity);
        Assert.Equal(f.S1, (await LerNegocioAsync(id)).StatusId);
        // O status de outro tipo continua sendo só pelas ações (ganhar, perder, reabrir).
        await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({id})", new { StatusId = C.StatusGanho }), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Funil_sem_configuracao_aceita_todos_os_status()
    {
        var f = await PrepararAsync();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await NegocioAsync(f.Livre, f.LivreEtapa, C.StatusAberto);
        foreach (var status in new[] { f.S1, f.S2, f.S3 })
        {
            await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({id})", new { StatusId = status }), HttpStatusCode.OK);
            Assert.Equal(status, (await LerNegocioAsync(id)).StatusId);
        }
    }

    [Fact]
    public async Task Remanejar_troca_para_o_padrao_do_novo_funil_so_se_o_status_nao_existe_la()
    {
        var f = await PrepararAsync();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        // S1 não existe em "Outro": vai para o padrão dele (S3).
        var a = await NegocioAsync(f.Configurado, f.ConfiguradoEtapa, f.S1);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({a})", new { FunilId = f.Outro, EtapaId = f.OutroEtapa }), HttpStatusCode.OK);
        var depois = await LerNegocioAsync(a);
        Assert.Equal(f.Outro, depois.FunilId);
        Assert.Equal(f.S3, depois.StatusId);
        // S2 existe nos dois: fica.
        var b = await NegocioAsync(f.Configurado, f.ConfiguradoEtapa, f.S2);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({b})", new { FunilId = f.Outro, EtapaId = f.OutroEtapa }), HttpStatusCode.OK);
        Assert.Equal(f.S2, (await LerNegocioAsync(b)).StatusId);
        // Funil sem configuração aceita o status que o negócio já tem.
        var c = await NegocioAsync(f.Configurado, f.ConfiguradoEtapa, f.S1);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({c})", new { FunilId = f.Livre, EtapaId = f.LivreEtapa }), HttpStatusCode.OK);
        Assert.Equal(f.S1, (await LerNegocioAsync(c)).StatusId);
        // De um funil livre para um configurado, com status que o destino não tem: troca para o padrão.
        var d = await NegocioAsync(f.Livre, f.LivreEtapa, C.StatusAberto);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({d})", new { FunilId = f.Configurado, EtapaId = f.ConfiguradoEtapa }), HttpStatusCode.OK);
        Assert.Equal(f.S2, (await LerNegocioAsync(d)).StatusId);
    }

    [Fact]
    public async Task Reabrir_volta_para_o_padrao_do_funil_e_ganhar_continua_valendo()
    {
        var f = await PrepararAsync();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = await NegocioAsync(f.Configurado, f.ConfiguradoEtapa, f.S1);
        await EsperarAsync(await admin.PostAsync($"/odata/Negocios({id})/Ganhar", null), HttpStatusCode.NoContent);
        Assert.Equal(C.StatusGanho, (await LerNegocioAsync(id)).StatusId);
        await EsperarAsync(await admin.PostAsync($"/odata/Negocios({id})/Reabrir", null), HttpStatusCode.NoContent);
        Assert.Equal(f.S2, (await LerNegocioAsync(id)).StatusId);
    }

    [Fact]
    public async Task Automacao_alterar_status_respeita_os_status_do_funil()
    {
        var f = await PrepararAsync();
        var marca = Guid.NewGuid().ToString("N")[..10];
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        async Task<long> AutomacaoAsync(string sufixo, long statusId)
        {
            var resp = await admin.PostAsJsonAsync("/api/automacoes", new
            {
                nome = $"Status {marca} {sufixo}", entidadeAlvo = "Negocio", gatilho = "Criado", ativo = true,
                filtros = new[] { new { grupo = 0, campoReferencia = "Titulo", operador = "Contem", valor = marca + sufixo } },
                acoes = new[] { new { tipo = "AlterarStatus", configuracao = (object)new { statusId } } },
            });
            await EsperarAsync(resp, HttpStatusCode.Created);
            return IdDe(await LerJsonAsync(resp));
        }
        var dentro = await AutomacaoAsync("a", f.S1);
        var fora = await AutomacaoAsync("b", f.S3);
        async Task<long> NovoAsync(string sufixo)
        {
            var resp = await admin.PostAsync("/odata/Negocios", Json(new
            {
                Titulo = $"Automação {marca}{sufixo}", ClienteId = C.ClienteA, FunilId = f.Configurado, EtapaId = f.ConfiguradoEtapa,
            }));
            await EsperarAsync(resp, HttpStatusCode.Created);
            var id = IdDe(await LerJsonAsync(resp));
            await Api.ProcessarFilaAsync(id);
            return id;
        }
        var ok = await NovoAsync("a");
        var recusado = await NovoAsync("b");
        Assert.Equal(f.S1, (await LerNegocioAsync(ok)).StatusId);
        Assert.Equal(f.S2, (await LerNegocioAsync(recusado)).StatusId); // ficou no padrão do funil
        var execucoes = await Api.NoBancoAsync(C.EmpresaA, db => db.ExecucoesAutomacao.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.AutomacaoId == fora && e.Status != StatusExecucao.FalhaFiltro).ToListAsync());
        Assert.Contains("não está disponível", execucoes.Single().Erro);
        Assert.Equal(StatusExecucao.Sucesso, (await Api.NoBancoAsync(C.EmpresaA, db => db.ExecucoesAutomacao.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.AutomacaoId == dentro && e.Status != StatusExecucao.FalhaFiltro).ToListAsync())).Single().Status);
    }

    [Fact]
    public async Task Funil_valida_a_lista_e_a_tela_recebe_so_os_status_dele()
    {
        var f = await PrepararAsync();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        // Ganho e Perdido não entram na lista: valem em todos os funis.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({f.Livre})", new { StatusNegocioIds = new[] { f.S1, C.StatusGanho } }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({f.Livre})", new { StatusNegocioIds = new[] { f.S1, f.S2 }, StatusNegocioPadraoId = f.S3 }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({f.Livre})", new { StatusNegocioIds = new long[] { 987654321 } }), HttpStatusCode.UnprocessableEntity);
        // Sem padrão informado, vale o primeiro da lista, na ordem escolhida.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({f.Livre})", new { StatusNegocioIds = new[] { f.S3, f.S1 } }), HttpStatusCode.OK);
        var lista = await ListaAsync(admin, $"/api/funis/{f.Livre}/status-negocio");
        var ids = lista.Select(s => s.GetProperty("id").GetInt64()).ToList();
        Assert.Equal([f.S3, f.S1], ids.Take(2));
        Assert.DoesNotContain(f.S2, ids);
        Assert.Contains(C.StatusGanho, ids);
        Assert.Contains(C.StatusPerdido, ids);
        Assert.True(lista[0].GetProperty("padrao").GetBoolean());
        Assert.False(lista[1].GetProperty("padrao").GetBoolean());
        // Esvaziar a lista volta a aceitar todos.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({f.Livre})", new { StatusNegocioIds = Array.Empty<long>() }), HttpStatusCode.OK);
        var todos = (await ListaAsync(admin, $"/api/funis/{f.Livre}/status-negocio")).Select(s => s.GetProperty("id").GetInt64()).ToList();
        Assert.Contains(f.S2, todos);
        await EsperarAsync(await admin.GetAsync("/api/funis/987654321/status-negocio"), HttpStatusCode.NotFound);
    }
}
