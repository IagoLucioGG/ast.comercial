using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Tipos de atividade configuráveis por empresa (cadastro em AdminCadastros/tipos-atividade): tipo padrão,
/// isolamento entre empresas, exclusão protegida, relatórios e automações usando o tipo pelo id.
/// </summary>
public class TiposAtividadeTests(ApiFixture api) : TesteApi(api)
{
    private const string Rota = "/odata/AdminCadastros/tipos-atividade";

    private static async Task<long> CriarTipoAsync(HttpClient admin, string nome, string? icone = "mdi-star-outline", bool padrao = false)
    {
        var resp = await admin.PostAsJsonAsync(Rota, new { nome, icone, cor = "#123456", ordem = 50, padrao });
        await EsperarAsync(resp, HttpStatusCode.OK);
        return IdDe(await LerJsonAsync(resp));
    }

    [Fact]
    public async Task Empresa_nova_comeca_com_os_cinco_tipos_e_tarefa_padrao()
    {
        var tipos = await Api.NoBancoAsync(C.EmpresaB, db => db.TiposAtividade.AsNoTracking().OrderBy(t => t.Ordem).ToListAsync());

        Assert.Equal(new[] { "Tarefa", "Ligação", "E-mail", "Reunião", "Nota" }, tipos.Take(5).Select(t => t.Nome));
        Assert.True(tipos[0].Padrao);
        Assert.All(tipos.Take(5), t => Assert.StartsWith("mdi-", t.Icone));
    }

    [Fact]
    public async Task Atividade_sem_tipo_fica_com_o_tipo_padrao()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        var json = await CriarAsync(ana, "/odata/Atividades", new { Titulo = Unico("Sem tipo") });

        Assert.Equal(C.TipoTarefa, json.GetProperty("TipoAtividadeId").GetInt64());
    }

    [Fact]
    public async Task Tipo_de_outra_empresa_ou_inexistente_e_recusado()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.PostAsync("/odata/Atividades", Json(new { Titulo = "Tipo da B", TipoAtividadeId = C.TipoTarefaEmpresaB })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await ana.PostAsync("/odata/Atividades", Json(new { Titulo = "Tipo nenhum", TipoAtividadeId = 999999999 })), HttpStatusCode.UnprocessableEntity);

        var id = IdDe(await CriarAsync(ana, "/odata/Atividades", new { Titulo = Unico("Troca de tipo") }));
        await EsperarAsync(await PatchAsync(ana, $"/odata/Atividades({id})", new { TipoAtividadeId = C.TipoTarefaEmpresaB }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Atividades({id})", new { TipoAtividadeId = C.TipoLigacao }), HttpStatusCode.OK);

        var gravado = await Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.AsNoTracking().Where(a => a.Id == id).Select(a => a.TipoAtividadeId).SingleAsync());
        Assert.Equal(C.TipoLigacao, gravado);
    }

    [Fact]
    public async Task Administrador_cadastra_e_qualquer_usuario_le_os_tipos()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var nome = Unico("Visita");
        var id = await CriarTipoAsync(admin, nome, "mdi-car-outline");

        var tipos = await ListaAsync(ana, "/odata/Atividades@Tipos");
        var visita = Assert.Single(tipos, t => Prop(t, "Id").GetInt64() == id);
        Assert.Equal(nome, Prop(visita, "Nome").GetString());
        Assert.Equal("mdi-car-outline", Prop(visita, "Icone").GetString());

        // A empresa B não vê o tipo da A.
        using var adminB = await ComoAsync(Cenario.EmailAdminB);
        Assert.DoesNotContain(await ListaAsync(adminB, "/odata/Atividades@Tipos"), t => Prop(t, "Id").GetInt64() == id);

        // Vendedor não altera o cadastro.
        await EsperarAsync(await ana.PostAsJsonAsync(Rota, new { nome = "Do vendedor" }), HttpStatusCode.Forbidden);

        await EsperarAsync(await admin.PatchAsJsonAsync($"{Rota}/{id}", new { nome = nome + " técnica", icone = "mdi-tools" }), HttpStatusCode.OK);
        var editado = await Api.NoBancoAsync(C.EmpresaA, db => db.TiposAtividade.AsNoTracking().SingleAsync(t => t.Id == id));
        Assert.Equal((nome + " técnica", "mdi-tools"), (editado.Nome, editado.Icone));
    }

    [Theory]
    [InlineData("phone")]
    [InlineData("mdi-<script>")]
    [InlineData("mdi phone")]
    public async Task Icone_fora_do_padrao_mdi_e_recusado(string icone)
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await EsperarAsync(await admin.PostAsJsonAsync(Rota, new { nome = Unico("Ícone ruim"), icone }), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Exclusao_bloqueada_para_tipo_padrao_ou_em_uso()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var emUso = await CriarTipoAsync(admin, Unico("Em uso"));
        var livre = await CriarTipoAsync(admin, Unico("Livre"));
        // A atividade é do Caio: o bloqueio conta também o que o administrador não está vendo na tela.
        await CriarAsync(admin, "/odata/Atividades", new { Titulo = Unico("Usa o tipo"), TipoAtividadeId = emUso, ResponsavelId = C.Caio });

        var corpo = await EsperarAsync(await admin.DeleteAsync($"{Rota}/{emUso}"), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("1 atividade", corpo);
        await EsperarAsync(await admin.DeleteAsync($"{Rota}/{C.TipoTarefa}"), HttpStatusCode.UnprocessableEntity);

        await EsperarAsync(await admin.DeleteAsync($"{Rota}/{livre}"), HttpStatusCode.NoContent);
        Assert.DoesNotContain(await ListaAsync(admin, "/odata/Atividades@Tipos"), t => Prop(t, "Id").GetInt64() == livre);
    }

    [Fact]
    public async Task Marcar_outro_padrao_desmarca_o_anterior()
    {
        // Empresa B: trocar o padrão da A afetaria os outros testes.
        using var adminB = await ComoAsync(Cenario.EmailAdminB);
        var novo = await CriarTipoAsync(adminB, Unico("Padrão novo"), padrao: true);
        try
        {
            var padroes = await Api.NoBancoAsync(C.EmpresaB, db => db.TiposAtividade.AsNoTracking().Where(t => t.Padrao).Select(t => t.Id).ToListAsync());
            Assert.Equal([novo], padroes);

            var atividade = await CriarAsync(adminB, "/odata/Atividades", new { Titulo = Unico("Na B") });
            Assert.Equal(novo, atividade.GetProperty("TipoAtividadeId").GetInt64());
        }
        finally
        {
            await EsperarAsync(await adminB.PatchAsJsonAsync($"{Rota}/{C.TipoTarefaEmpresaB}", new { padrao = true }), HttpStatusCode.OK);
        }
    }

    [Fact]
    public async Task Relatorio_agrupa_e_filtra_pelo_tipo_com_o_nome_cadastrado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var nome = Unico("Almoço");
        var tipo = await CriarTipoAsync(admin, nome);
        await CriarAsync(admin, "/odata/Atividades", new { Titulo = Unico("Almoço 1"), TipoAtividadeId = tipo });
        await CriarAsync(admin, "/odata/Atividades", new { Titulo = Unico("Almoço 2"), TipoAtividadeId = tipo });

        var resp = await admin.PostAsJsonAsync("/api/relatorios/dados", new
        {
            entidade = "Atividade", agregacao = "Contagem", campoAgrupamento = "Tipo",
            filtros = new[] { new { campo = "Tipo", operador = "eq", valor = tipo.ToString() } },
        });
        var json = await LerJsonAsync(resp);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var ponto = Assert.Single(Prop(Prop(json, "series")[0], "pontos").EnumerateArray());
        Assert.Equal(nome, Prop(ponto, "rotulo").GetString());
        Assert.Equal(2, Prop(ponto, "valor").GetDecimal());
    }

    [Fact]
    public async Task Automacao_com_tipo_de_outra_empresa_e_recusada()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var resp = await admin.PostAsJsonAsync("/api/automacoes", new
        {
            nome = Unico("Tipo alheio"), entidadeAlvo = "Negocio", gatilho = "Criado", ativo = true,
            acoes = new[] { new { tipo = "CriarTarefa", configuracao = new { titulo = "Ligar", tipoAtividadeId = C.TipoTarefaEmpresaB } } },
        });
        var corpo = await EsperarAsync(resp, HttpStatusCode.UnprocessableEntity);
        Assert.Contains("tipo de atividade", corpo);
    }
}
