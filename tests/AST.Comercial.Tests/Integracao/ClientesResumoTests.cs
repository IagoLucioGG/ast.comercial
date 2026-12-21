using System.Net;
using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Resumo comercial do cliente (lista e cabeçalho): negócios abertos, valor, última e próxima atividade.</summary>
public class ClientesResumoTests(ApiFixture api) : TesteApi(api)
{
    [Fact]
    public async Task Resumo_conta_negocios_abertos_e_as_atividades_do_cliente()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var cliente = IdDe(await CriarAsync(admin, "/odata/Clientes", new { Nome = Unico("Cliente resumo") }));
        var vazio = IdDe(await CriarAsync(admin, "/odata/Clientes", new { Nome = Unico("Cliente sem nada") }));
        await NovoNegocioAsync(C.AdminA, 1000m, ajuste: n => n.ClienteId = cliente);
        await NovoNegocioAsync(C.AdminA, 2500m, ajuste: n => n.ClienteId = cliente);
        await NovoNegocioAsync(C.AdminA, 9000m, ajuste: n => { n.ClienteId = cliente; n.FechadoEm = DateTime.UtcNow; }); // fechado: fora
        var concluidaEm = DateTime.UtcNow.AddDays(-3);
        var proxima = DateTime.UtcNow.AddDays(2);
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            db.Atividades.Add(new Atividade { EmpresaId = C.EmpresaA, Titulo = "Feita", ClienteId = cliente, Concluida = true, ConcluidaEm = concluidaEm, ResponsavelId = C.AdminA });
            db.Atividades.Add(new Atividade { EmpresaId = C.EmpresaA, Titulo = "Depois", ClienteId = cliente, DataVencimento = proxima.AddDays(5), ResponsavelId = C.AdminA });
            db.Atividades.Add(new Atividade { EmpresaId = C.EmpresaA, Titulo = "Próxima", ClienteId = cliente, DataVencimento = proxima, ResponsavelId = C.AdminA });
            await db.SaveChangesAsync();
            return true;
        });

        var resp = await admin.GetAsync($"/odata/Clientes@Resumo?ids={cliente},{vazio},abc");
        await EsperarAsync(resp, HttpStatusCode.OK);
        var lista = (await LerJsonAsync(resp)).EnumerateArray().ToDictionary(x => Prop(x, "Id").GetInt64());
        var r = lista[cliente];
        Assert.Equal(2, Prop(r, "NegociosAbertos").GetInt32());
        Assert.Equal(3500m, Prop(r, "ValorAberto").GetDecimal());
        Assert.Equal(concluidaEm, Prop(r, "UltimaAtividade").GetDateTime().ToUniversalTime(), TimeSpan.FromSeconds(1));
        Assert.Equal(proxima, Prop(r, "ProximaAtividade").GetDateTime().ToUniversalTime(), TimeSpan.FromSeconds(1));
        var v = lista[vazio];
        Assert.Equal(0, Prop(v, "NegociosAbertos").GetInt32());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, Prop(v, "UltimaAtividade").ValueKind);

        // Cliente de outra empresa não aparece com números (o filtro da empresa vale no resumo).
        using var adminB = await ComoAsync(Cenario.EmailAdminB);
        var deB = (await LerJsonAsync(await adminB.GetAsync($"/odata/Clientes@Resumo?ids={cliente}"))).EnumerateArray().Single();
        Assert.Equal(0, Prop(deB, "NegociosAbertos").GetInt32());
    }
}
