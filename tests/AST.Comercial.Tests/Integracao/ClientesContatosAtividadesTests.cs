using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Clientes (duplicidade, colaboradores, escopo), contatos e atividades pela API.</summary>
public class ClientesContatosAtividadesTests(ApiFixture api) : TesteApi(api)
{
    // ---- Clientes ----

    [Fact]
    public async Task Vendedor_cria_cliente_e_fica_como_responsavel()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);

        var json = await CriarAsync(ana, "/odata/Clientes", new { Nome = Unico("Padaria"), Email = "contato@padaria.teste" });

        Assert.Equal(C.Ana, json.GetProperty("ResponsavelId").GetInt64());
        Assert.Equal(C.EmpresaA, json.GetProperty("EmpresaId").GetInt64());
    }

    [Fact]
    public async Task Cliente_com_nome_repetido_pede_confirmacao()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var nome = Unico("Mercado Central");
        await CriarAsync(admin, "/odata/Clientes", new { Nome = nome });

        var corpo = await EsperarAsync(await admin.PostAsync("/odata/Clientes", Json(new { Nome = nome.ToUpperInvariant() })), HttpStatusCode.Conflict);
        Assert.Contains("Já existe um cliente chamado", corpo);

        var confirmado = new HttpRequestMessage(HttpMethod.Post, "/odata/Clientes") { Content = Json(new { Nome = nome }) };
        confirmado.Headers.Add("X-Confirmar-Duplicidade", "1");
        await EsperarAsync(await admin.SendAsync(confirmado), HttpStatusCode.Created);
    }

    [Fact]
    public async Task Cliente_com_cnpj_repetido_e_bloqueado_mesmo_formatado_diferente()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var cnpj = GerarCnpj();
        await CriarAsync(admin, "/odata/Clientes", new { Nome = Unico("Com CNPJ"), Documento = cnpj });

        var formatado = $"{cnpj[..2]}.{cnpj[2..5]}.{cnpj[5..8]}/{cnpj[8..12]}-{cnpj[12..]}";
        var repetido = new HttpRequestMessage(HttpMethod.Post, "/odata/Clientes") { Content = Json(new { Nome = Unico("Outro nome"), Documento = formatado }) };
        repetido.Headers.Add("X-Confirmar-Duplicidade", "1");
        var corpo = await EsperarAsync(await admin.SendAsync(repetido), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("CNPJ/CPF", corpo);
    }

    [Fact]
    public async Task Vendedor_nao_exclui_cliente()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var id = IdDe(await CriarAsync(admin, "/odata/Clientes", new { Nome = Unico("Não excluir"), ResponsavelId = C.Ana }));

        await EsperarAsync(await ana.DeleteAsync($"/odata/Clientes({id})"), HttpStatusCode.Forbidden);
        await EsperarAsync(await admin.DeleteAsync($"/odata/Clientes({id})"), HttpStatusCode.NoContent);
        await EsperarAsync(await admin.GetAsync($"/odata/Clientes({id})"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Colaboradores_do_cliente_aceitam_so_usuarios_ativos_da_empresa()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = IdDe(await CriarAsync(admin, "/odata/Clientes", new { Nome = Unico("Com colaboradores") }));

        var ok = await admin.PutAsJsonAsync($"/api/clientes/{id}/colaboradores", new { usuarioIds = new[] { C.Ana, C.Bruno } });
        await EsperarAsync(ok, HttpStatusCode.OK);
        Assert.Equal(2, (await LerJsonAsync(ok)).GetArrayLength());

        var adminB = await Api.NoBancoAsync(C.EmpresaB, db => db.Usuarios.Select(u => u.Id).FirstAsync());
        await EsperarAsync(await admin.PutAsJsonAsync($"/api/clientes/{id}/colaboradores", new { usuarioIds = new[] { adminB } }), HttpStatusCode.UnprocessableEntity);
    }

    // ---- Contatos ----

    [Fact]
    public async Task Contato_e_criado_no_cliente_e_aparece_na_lista()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        var nome = Unico("Maria");

        var id = IdDe(await CriarAsync(ana, "/odata/PessoasContato", new { Nome = nome, ClienteId = C.ClienteA, Email = "maria@cliente.teste" }));

        var lista = await ListaAsync(ana, $"/odata/PessoasContato?$filter=Id eq {id}&$select=Id,Nome,ClienteId");
        Assert.Equal(nome, Assert.Single(lista).GetProperty("Nome").GetString());
    }

    [Fact]
    public async Task Contato_de_outro_cliente_nao_vira_contato_principal_do_negocio()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var outroCliente = IdDe(await CriarAsync(admin, "/odata/Clientes", new { Nome = Unico("Outro cliente") }));
        var contato = IdDe(await CriarAsync(admin, "/odata/PessoasContato", new { Nome = Unico("João"), ClienteId = outroCliente }));
        var negocio = await NovoNegocioAsync(C.AdminA);

        var corpo = await EsperarAsync(await PatchAsync(admin, $"/odata/Negocios({negocio})", new { PessoaContatoId = contato }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("contato", corpo);
    }

    [Fact]
    public async Task Contato_sem_cliente_valido_e_recusado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await EsperarAsync(await admin.PostAsync("/odata/PessoasContato", Json(new { Nome = "Sem cliente", ClienteId = 999999 })), HttpStatusCode.UnprocessableEntity);
    }

    // ---- Atividades ----

    [Fact]
    public async Task Atividade_criada_fica_com_o_vendedor_e_pode_ser_concluida()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        var negocio = await NovoNegocioAsync(C.Ana);

        var json = await CriarAsync(ana, "/odata/Atividades", new
        {
            Titulo = "Ligar para o cliente", TipoAtividadeId = C.TipoLigacao, NegocioId = negocio, ClienteId = C.ClienteA,
            DataVencimento = DateTime.UtcNow.AddDays(1).ToString("O"),
        });
        var id = IdDe(json);
        Assert.Equal(C.Ana, json.GetProperty("ResponsavelId").GetInt64());
        Assert.Equal(C.TipoLigacao, json.GetProperty("TipoAtividadeId").GetInt64());

        await EsperarAsync(await ana.PostAsync($"/odata/Atividades({id})/Concluir", null), HttpStatusCode.NoContent);

        var atividade = await Api.NoBancoAsync(C.EmpresaA, db => db.Atividades.AsNoTracking().SingleAsync(a => a.Id == id));
        Assert.True(atividade.Concluida);
        Assert.NotNull(atividade.ConcluidaEm);
    }

    [Fact]
    public async Task Vendedor_ve_e_conclui_so_as_proprias_atividades()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var daAna = IdDe(await CriarAsync(admin, "/odata/Atividades", new { Titulo = "Da Ana", ResponsavelId = C.Ana }));
        var doCaio = IdDe(await CriarAsync(admin, "/odata/Atividades", new { Titulo = "Do Caio", ResponsavelId = C.Caio }));

        var visiveis = (await ListaAsync(ana, $"/odata/Atividades?$select=Id&$filter=Id in ({daAna},{doCaio})"))
            .Select(a => a.GetProperty("Id").GetInt64()).ToList();

        Assert.Equal([daAna], visiveis);
        await EsperarAsync(await ana.PostAsync($"/odata/Atividades({doCaio})/Concluir", null), HttpStatusCode.NotFound);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Atividades({doCaio})", new { Titulo = "Invadido" }), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Atividade_com_responsavel_inexistente_e_recusada()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await EsperarAsync(await admin.PostAsync("/odata/Atividades", Json(new { Titulo = "X", ResponsavelId = 999999 })), HttpStatusCode.UnprocessableEntity);
    }

    /// <summary>CNPJ válido aleatório (dígitos verificadores calculados).</summary>
    private static string GerarCnpj()
    {
        var r = Random.Shared;
        var n = Enumerable.Range(0, 8).Select(_ => r.Next(10)).Concat([0, 0, 0, 1]).ToList();
        int Digito(IReadOnlyList<int> d, int[] pesos)
        {
            var soma = d.Select((x, i) => x * pesos[i]).Sum() % 11;
            return soma < 2 ? 0 : 11 - soma;
        }
        n.Add(Digito(n, [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]));
        n.Add(Digito(n, [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]));
        return string.Concat(n);
    }
}
