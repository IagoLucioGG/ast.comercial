using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Propostas, fase P1: tipo, código com prefixo e sequência por empresa, destinatário, modelo e duplicar.</summary>
public class PropostasBaseTests(ApiFixture api) : TesteApi(api)
{
    private async Task<JsonElement> NovaAsync(HttpClient http, object? extra = null, long? negocio = null)
    {
        var corpo = new Dictionary<string, object?>
        {
            ["Titulo"] = Unico("Proposta"), ["NegocioId"] = negocio ?? await NovoNegocioAsync(C.AdminA), ["ClienteId"] = C.ClienteA,
        };
        if (extra is not null) foreach (var p in extra.GetType().GetProperties()) corpo[p.Name] = p.GetValue(extra);
        return await CriarAsync(http, "/odata/Propostas", corpo);
    }

    private Task<Proposta> LerAsync(long id)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Propostas.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Id == id));

    private Task<long> ContatoAsync(long cliente, string nome)
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var c = new PessoaContato { EmpresaId = C.EmpresaA, ClienteId = cliente, Nome = nome };
            db.PessoasContato.Add(c);
            await db.SaveChangesAsync();
            return c.Id;
        });

    [Fact]
    public async Task Servidor_numera_em_sequencia_por_tipo_com_prefixo()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var a = await LerAsync(IdDe(await NovaAsync(admin)));
        var b = await LerAsync(IdDe(await NovaAsync(admin, new { Numero = 999999, Tipo = "Proposta" })));
        var d1 = await LerAsync(IdDe(await NovaAsync(admin, new { Tipo = "Documento" })));
        var d2 = await LerAsync(IdDe(await NovaAsync(admin, new { Tipo = "Documento" })));

        Assert.Equal(a.Numero + 1, b.Numero); // o número enviado pela tela é ignorado
        Assert.Equal(("PRO", 1), (a.Prefixo, a.Revisao));
        Assert.Equal(TipoProposta.Documento, d1.Tipo);
        Assert.Equal("DOC", d1.Prefixo);
        Assert.Equal(d1.Numero + 1, d2.Numero);
        Assert.Equal($"PRO-{a.Numero}-1", CodigoProposta.De(a));
    }

    [Fact]
    public async Task Criacoes_simultaneas_nunca_repetem_o_numero()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var negocio = await NovoNegocioAsync(C.AdminA);
        var tarefas = Enumerable.Range(0, 8).Select(_ => admin.PostAsync("/odata/Propostas",
            Json(new { Titulo = Unico("Paralela"), NegocioId = negocio, ClienteId = C.ClienteA }))).ToList();
        var respostas = await Task.WhenAll(tarefas);
        var ids = new List<long>();
        foreach (var r in respostas) { await EsperarAsync(r, HttpStatusCode.Created); ids.Add(IdDe(await LerJsonAsync(r))); }

        var numeros = await Api.NoBancoAsync(C.EmpresaA, db => db.Propostas.IgnoreQueryFilters().Where(p => ids.Contains(p.Id)).Select(p => p.Numero).ToListAsync());
        Assert.Equal(8, numeros.Distinct().Count());
    }

    [Fact]
    public async Task Numero_editado_e_unico_e_puxa_a_sequencia_e_tipo_prefixo_revisao_nao_mudam()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var a = IdDe(await NovaAsync(admin));
        var b = IdDe(await NovaAsync(admin));
        var numA = (await LerAsync(a)).Numero!.Value;

        await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({b})", new { Numero = numA }), HttpStatusCode.Conflict);
        var alto = numA + 5000;
        await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({b})", new { Numero = alto, Tipo = "Documento", Prefixo = "XYZ", Revisao = 7 }), HttpStatusCode.OK);
        var editada = await LerAsync(b);
        Assert.Equal((alto, TipoProposta.Proposta, "PRO", 1), (editada.Numero!.Value, editada.Tipo, editada.Prefixo, editada.Revisao));

        var seguinte = await LerAsync(IdDe(await NovaAsync(admin)));
        Assert.Equal(alto + 1, seguinte.Numero);
    }

    [Fact]
    public async Task Destinatario_precisa_ser_do_cliente_e_cliente_vem_do_negocio()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var outroCliente = IdDe(await CriarAsync(admin, "/odata/Clientes", new { Nome = Unico("Outro cliente") }));
        var contatoA = await ContatoAsync(C.ClienteA, "Diretor A");
        var contatoOutro = await ContatoAsync(outroCliente, "Diretor B");
        var negocio = await NovoNegocioAsync(C.AdminA);

        var semCliente = IdDe(await CriarAsync(admin, "/odata/Propostas", new { Titulo = Unico("Só negócio"), NegocioId = negocio, PessoaContatoId = contatoA }));
        Assert.Equal((C.ClienteA, contatoA), ((await LerAsync(semCliente)).ClienteId!.Value, (await LerAsync(semCliente)).PessoaContatoId!.Value));

        await EsperarAsync(await admin.PostAsync("/odata/Propostas", Json(new { Titulo = "X", NegocioId = negocio, ClienteId = C.ClienteA, PessoaContatoId = contatoOutro })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsync("/odata/Propostas", Json(new { Titulo = "X", NegocioId = negocio, ClienteId = outroCliente })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Propostas({semCliente})", new { PessoaContatoId = contatoOutro }), HttpStatusCode.UnprocessableEntity);
        Assert.Equal(contatoA, (await LerAsync(semCliente)).PessoaContatoId);
    }

    [Fact]
    public async Task Duplicar_copia_itens_parcelas_e_campos_com_numero_novo_e_sem_aprovacao()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = IdDe(await CriarAsync(admin, "/odata/Campos", new { Nome = Unico("Garantia"), Tipo = "Texto", EntidadeAlvo = "Proposta" }));
        var origem = IdDe(await NovaAsync(admin, new { Desconto = 10m, FormaPagamento = "Boleto" }));
        await CriarAsync(admin, "/odata/Propostas@Produtos", new { PropostaId = origem, ProdutoNome = "Serviço", Quantidade = 2, PrecoUnitario = 100m });
        await CriarAsync(admin, "/odata/Propostas@Parcelas", new { PropostaId = origem, Numero = 1, Valor = 190m });
        await EsperarAsync(await admin.PutAsJsonAsync($"/api/valores-campo/proposta/{origem}", new { valores = new Dictionary<string, object> { [campo.ToString()] = "12 meses" } }), HttpStatusCode.NoContent);
        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({origem})/Recalcular", null), HttpStatusCode.OK);
        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({origem})/Aprovar", Json(new { })), HttpStatusCode.NoContent);
        await EsperarAsync(await admin.PostAsync($"/odata/Propostas({origem})/Compartilhar", null), HttpStatusCode.OK);

        var resp = await admin.PostAsync($"/odata/Propostas({origem})/Duplicar", Json(new { }));
        await EsperarAsync(resp, HttpStatusCode.Created);
        var copiaId = Prop(await LerJsonAsync(resp), "Id").GetInt64();

        var (o, c) = (await LerAsync(origem), await LerAsync(copiaId));
        Assert.NotEqual(o.Numero, c.Numero);
        Assert.Equal((o.Valor, o.Desconto, o.FormaPagamento, o.NegocioId), (c.Valor, c.Desconto, c.FormaPagamento, c.NegocioId));
        Assert.Null(c.StatusAprovacao);
        Assert.False(c.Compartilhada);
        Assert.Null(c.Chave);
        var itens = await Api.NoBancoAsync(C.EmpresaA, db => db.ItensProposta.CountAsync(i => i.PropostaId == copiaId));
        var parcelas = await Api.NoBancoAsync(C.EmpresaA, db => db.ParcelasProposta.CountAsync(i => i.PropostaId == copiaId));
        Assert.Equal((1, 1), (itens, parcelas));
        var valores = await LerJsonAsync(await admin.GetAsync($"/api/valores-campo/proposta/{copiaId}"));
        Assert.Equal("12 meses", valores.GetProperty(campo.ToString()).GetString());

        // Para outro negócio de outro cliente: o cliente acompanha o negócio.
        var outroCliente = IdDe(await CriarAsync(admin, "/odata/Clientes", new { Nome = Unico("Cliente destino") }));
        var negocioOutro = await NovoNegocioAsync(C.AdminA, ajuste: n => n.ClienteId = outroCliente);
        var resp2 = await admin.PostAsync($"/odata/Propostas({origem})/Duplicar", Json(new { NegocioId = negocioOutro }));
        await EsperarAsync(resp2, HttpStatusCode.Created);
        var c2 = await LerAsync(Prop(await LerJsonAsync(resp2), "Id").GetInt64());
        Assert.Equal((negocioOutro, outroCliente), (c2.NegocioId!.Value, c2.ClienteId!.Value));
    }

    [Fact]
    public async Task Numeracao_so_o_admin_muda_e_vale_para_as_proximas()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var antes = IdDe(await NovaAsync(admin, new { Tipo = "Documento" }));

        var lista = await LerJsonAsync(await ana.GetAsync("/api/numeracao-propostas"));
        var doc = lista.EnumerateArray().Single(x => x.GetProperty("tipo").GetString() == "Documento");
        var proximo = doc.GetProperty("proximoNumero").GetInt32();

        await EsperarAsync(await ana.PutAsJsonAsync("/api/numeracao-propostas", new { tipo = "Documento", prefixo = "CONT", proximoNumero = proximo + 10 }), HttpStatusCode.Forbidden);
        await EsperarAsync(await admin.PutAsJsonAsync("/api/numeracao-propostas", new { tipo = "Documento", prefixo = "c-1", proximoNumero = proximo + 10 }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PutAsJsonAsync("/api/numeracao-propostas", new { tipo = "Documento", prefixo = "CONT", proximoNumero = 1 }), HttpStatusCode.UnprocessableEntity);
        try
        {
            await EsperarAsync(await admin.PutAsJsonAsync("/api/numeracao-propostas", new { tipo = "Documento", prefixo = "cont", proximoNumero = proximo + 10 }), HttpStatusCode.OK);
            var nova = await LerAsync(IdDe(await NovaAsync(admin, new { Tipo = "Documento" })));
            Assert.Equal(("CONT", proximo + 10), (nova.Prefixo, nova.Numero!.Value));
            Assert.Equal("DOC", (await LerAsync(antes)).Prefixo); // quem já existia mantém o código
        }
        finally
        {
            var atual = await LerJsonAsync(await admin.GetAsync("/api/numeracao-propostas"));
            var p = atual.EnumerateArray().Single(x => x.GetProperty("tipo").GetString() == "Documento").GetProperty("proximoNumero").GetInt32();
            await admin.PutAsJsonAsync("/api/numeracao-propostas", new { tipo = "Documento", prefixo = "DOC", proximoNumero = p });
        }
    }
}
