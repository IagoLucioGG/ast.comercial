using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Dado pessoal (LGPD): exportar, anonimizar (só administrador, irreversível) e valor antigo mascarado na auditoria.</summary>
public class LgpdTests(ApiFixture api) : TesteApi(api)
{
    private const string Marcador = "[ANONIMIZADO]";
    private static readonly string PngDeUmPixel = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    private static Task<HttpResponseMessage> GravarAsync(HttpClient http, string entidade, long registro, long campo, object? valor)
        => http.PutAsJsonAsync($"/api/valores-campo/{entidade}/{registro}", new { valores = new Dictionary<string, object?> { [campo.ToString()] = valor } });

    private async Task<long> CampoNativoAsync(string chave)
        => await Api.NoBancoAsync(C.EmpresaA, db => db.Campos.IgnoreQueryFilters().AsNoTracking().Where(c => c.EmpresaId == C.EmpresaA && c.Chave == chave && c.Nativo).Select(c => c.Id).SingleAsync());

    private static async Task MarcarAsync(HttpClient admin, long campo, bool marcado)
        => await EsperarAsync(await PatchAsync(admin, $"/odata/Campos({campo})", new { DadoPessoal = marcado }), HttpStatusCode.OK);

    private static async Task<long> NovoCampoAsync(HttpClient admin, string entidade, string tipo, object? extras = null)
    {
        var corpo = new Dictionary<string, object?> { ["Nome"] = Unico(tipo), ["Tipo"] = tipo, ["EntidadeAlvo"] = entidade, ["Visivel"] = true };
        if (extras is not null) foreach (var p in extras.GetType().GetProperties()) corpo[p.Name] = p.GetValue(extras);
        return IdDe(await CriarAsync(admin, "/odata/Campos", corpo));
    }

    private async Task<(string Nome, string Email, long Id)> NovoClienteAsync(HttpClient admin, string? documento = null)
    {
        var nome = Unico("Maria Titular");
        var email = $"{Guid.NewGuid():N}@titular.teste";
        var corpo = new Dictionary<string, object?> { ["Nome"] = nome, ["Email"] = email, ["Telefone"] = "11988887777" };
        if (documento is not null) corpo["Documento"] = documento;
        return (nome, email, IdDe(await CriarAsync(admin, "/odata/Clientes", corpo)));
    }

    // ------------------------------------------------------------------ exportar
    [Fact]
    public async Task Exportar_traz_so_os_campos_marcados_consentimentos_e_historico_e_so_para_administrador()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var email = await CampoNativoAsync("Cliente_Email");
        var apelido = await NovoCampoAsync(admin, "Cliente", "Texto");
        var naoMarcado = await NovoCampoAsync(admin, "Cliente", "Texto");
        var aceite = await NovoCampoAsync(admin, "Cliente", "Consentimento", new { ConsentimentoTexto = "Autorizo o tratamento dos meus dados." });
        try
        {
            await MarcarAsync(admin, email, true);
            await MarcarAsync(admin, apelido, true);
            var (nome, emailInicial, cliente) = await NovoClienteAsync(admin);
            await EsperarAsync(await GravarAsync(admin, "Cliente", cliente, apelido, "Mari"), HttpStatusCode.NoContent);
            await EsperarAsync(await GravarAsync(admin, "Cliente", cliente, naoMarcado, "dado comum"), HttpStatusCode.NoContent);
            await EsperarAsync(await GravarAsync(admin, "Cliente", cliente, aceite, true), HttpStatusCode.NoContent);
            var emailNovo = $"{Guid.NewGuid():N}@novo.teste";
            await EsperarAsync(await PatchAsync(admin, $"/odata/Clientes({cliente})", new { Email = emailNovo }), HttpStatusCode.OK);

            // Só o administrador exporta.
            await EsperarAsync(await ana.GetAsync($"/api/lgpd/cliente/{cliente}/exportar"), HttpStatusCode.Forbidden);

            var json = await LerJsonAsync(await admin.GetAsync($"/api/lgpd/cliente/{cliente}/exportar?formato=json"));
            var campos = Prop(json, "campos").EnumerateArray().ToList();
            Assert.Equal(emailNovo, Prop(campos.Single(c => Prop(c, "chave").GetString() == "Cliente_Email"), "valor").GetString());
            Assert.Equal("Mari", Prop(campos.Single(c => Prop(c, "origem").GetString() == "personalizado"), "valor").GetString());
            Assert.DoesNotContain(campos, c => Prop(c, "chave").GetString() == "Cliente_Telefone"); // não marcado
            Assert.DoesNotContain("dado comum", json.ToString());

            var consentimentos = Prop(json, "consentimentos").EnumerateArray().ToList();
            Assert.Single(consentimentos);
            Assert.Equal("Aceite", Prop(consentimentos[0], "evento").GetString());
            Assert.Equal("Autorizo o tratamento dos meus dados.", Prop(consentimentos[0], "textoTermo").GetString());

            // Histórico dos campos marcados: o e-mail mudou de um valor para o outro; telefone (não marcado) não aparece.
            var historico = Prop(json, "historico").EnumerateArray().ToList();
            Assert.Contains(historico, h => Prop(h, "campo").GetString() == "E-mail" && Prop(h, "antes").GetString() == emailInicial && Prop(h, "depois").GetString() == emailNovo);
            Assert.Contains(historico, h => Prop(h, "depois").ValueKind == JsonValueKind.String && Prop(h, "depois").GetString() == "Mari");
            Assert.DoesNotContain(historico, h => Prop(h, "campo").GetString() == "Telefone");

            // CSV: baixa como arquivo, com BOM e ; .
            var csvResp = await admin.GetAsync($"/api/lgpd/cliente/{cliente}/exportar?formato=csv");
            await EsperarAsync(csvResp, HttpStatusCode.OK);
            Assert.Contains("attachment", csvResp.Content.Headers.ContentDisposition?.ToString() ?? "");
            var bytes = await csvResp.Content.ReadAsByteArrayAsync();
            Assert.Equal([0xEF, 0xBB, 0xBF], bytes.Take(3).ToArray());
            var csv = Encoding.UTF8.GetString(bytes);
            Assert.Contains("Seção;Campo;Valor;Data e hora;Detalhe", csv);
            Assert.Contains(emailNovo, csv);
            Assert.Contains("Consentimento;", csv);

            await EsperarAsync(await admin.GetAsync($"/api/lgpd/cliente/{cliente}/exportar?formato=xml"), HttpStatusCode.UnprocessableEntity);
            _ = nome;
        }
        finally
        {
            await MarcarAsync(admin, email, false);
            foreach (var id in new[] { apelido, naoMarcado, aceite }) await admin.DeleteAsync($"/odata/Campos({id})");
        }
    }

    [Fact]
    public async Task Cliente_pessoa_juridica_nao_tem_exportar_nem_anonimizar_e_contato_tem()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var nomeCnpj = Unico("Empresa Ltda");
        var pj = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var c = new Cliente { EmpresaId = C.EmpresaA, Nome = nomeCnpj, Documento = "11222333000181" };
            db.Clientes.Add(c);
            await db.SaveChangesAsync();
            return c.Id;
        });
        await EsperarAsync(await admin.GetAsync($"/api/lgpd/cliente/{pj}/exportar"), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsJsonAsync($"/api/lgpd/cliente/{pj}/anonimizar", new { confirmacao = nomeCnpj }), HttpStatusCode.UnprocessableEntity);

        var contato = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var p = new PessoaContato { EmpresaId = C.EmpresaA, Nome = Unico("Contato"), ClienteId = pj, Email = "contato@teste.local" };
            db.PessoasContato.Add(p);
            await db.SaveChangesAsync();
            return p.Id;
        });
        await EsperarAsync(await admin.GetAsync($"/api/lgpd/contato/{contato}/exportar"), HttpStatusCode.OK);
        await EsperarAsync(await admin.GetAsync("/api/lgpd/negocio/1/exportar"), HttpStatusCode.UnprocessableEntity);
    }

    // ------------------------------------------------------------------ anonimizar
    [Fact]
    public async Task Anonimizar_exige_administrador_e_confirmacao_forte()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var (nome, _, cliente) = await NovoClienteAsync(admin);
        await EsperarAsync(await ana.PostAsJsonAsync($"/api/lgpd/cliente/{cliente}/anonimizar", new { confirmacao = nome }), HttpStatusCode.Forbidden);
        Assert.Contains("Confirmação incorreta", await EsperarAsync(await admin.PostAsJsonAsync($"/api/lgpd/cliente/{cliente}/anonimizar", new { confirmacao = "anonimizar" }), HttpStatusCode.UnprocessableEntity));
        await EsperarAsync(await admin.PostAsJsonAsync($"/api/lgpd/cliente/{cliente}/anonimizar", new { }), HttpStatusCode.UnprocessableEntity);
        // Nada mudou: o registro continua com o nome.
        Assert.Equal(nome, await Api.NoBancoAsync(C.EmpresaA, db => db.Clientes.IgnoreQueryFilters().Where(c => c.Id == cliente).Select(c => c.Nome).SingleAsync()));
    }

    [Fact]
    public async Task Anonimizar_troca_os_valores_marcados_apaga_assinatura_limpa_a_auditoria_e_nao_tem_volta()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var nomeCampo = await CampoNativoAsync("Cliente_Nome");
        var emailCampo = await CampoNativoAsync("Cliente_Email");
        var apelido = await NovoCampoAsync(admin, "Cliente", "Texto");
        var idade = await NovoCampoAsync(admin, "Cliente", "Numero");
        var rubrica = await NovoCampoAsync(admin, "Cliente", "Assinatura");
        var comum = await NovoCampoAsync(admin, "Cliente", "Texto");
        var aceite = await NovoCampoAsync(admin, "Cliente", "Consentimento", new { ConsentimentoTexto = "Termo de uso." });
        try
        {
            foreach (var id in new[] { nomeCampo, emailCampo, apelido, idade, rubrica, aceite }) await MarcarAsync(admin, id, true);
            var (nome, emailInicial, cliente) = await NovoClienteAsync(admin);
            await EsperarAsync(await GravarAsync(admin, "Cliente", cliente, apelido, "Mariazinha"), HttpStatusCode.NoContent);
            await EsperarAsync(await GravarAsync(admin, "Cliente", cliente, idade, 41), HttpStatusCode.NoContent);
            await EsperarAsync(await GravarAsync(admin, "Cliente", cliente, comum, "preferência: manhã"), HttpStatusCode.NoContent);
            await EsperarAsync(await GravarAsync(admin, "Cliente", cliente, aceite, true), HttpStatusCode.NoContent);
            await EsperarAsync(await admin.PostAsJsonAsync($"/api/valores-campo/Cliente/{cliente}/{rubrica}/assinatura", new { imagem = PngDeUmPixel }), HttpStatusCode.OK);
            var arquivo = await Api.NoBancoAsync(C.EmpresaA, db => db.ArquivosCampo.IgnoreQueryFilters().Where(a => a.CampoId == rubrica).Select(a => a.Id).SingleAsync());
            // Uma alteração antes, para o histórico guardar o e-mail antigo em DadosAntes.
            var emailNovo = $"{Guid.NewGuid():N}@novo.teste";
            await EsperarAsync(await PatchAsync(admin, $"/odata/Clientes({cliente})", new { Email = emailNovo }), HttpStatusCode.OK);

            var resp = await admin.PostAsJsonAsync($"/api/lgpd/cliente/{cliente}/anonimizar", new { confirmacao = $"  {nome.ToUpperInvariant()} " });
            await EsperarAsync(resp, HttpStatusCode.OK);
            var resultado = await LerJsonAsync(resp);
            Assert.Equal(1, Prop(resultado, "arquivosApagados").GetInt32());

            // Campos do sistema e personalizados marcados viraram o marcador (ou ficaram vazios); o resto não mudou.
            var c = await Api.NoBancoAsync(C.EmpresaA, db => db.Clientes.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == cliente));
            Assert.Equal(Marcador, c.Nome);
            Assert.Equal(Marcador, c.Email);
            Assert.Equal("11988887777", c.Telefone);
            var valores = await Api.NoBancoAsync(C.EmpresaA, db => db.ValoresCampo.IgnoreQueryFilters().AsNoTracking().Where(v => v.EntidadeAlvo == EntidadeAlvo.Cliente && v.RegistroId == cliente).ToListAsync());
            Assert.Equal(Marcador, valores.Single(v => v.CampoId == apelido).ValorTexto);
            Assert.Null(valores.Single(v => v.CampoId == idade).ValorInteiro);
            Assert.False(valores.Single(v => v.CampoId == idade).Ativo);
            Assert.False(valores.Single(v => v.CampoId == rubrica).Ativo);
            Assert.Equal("preferência: manhã", valores.Single(v => v.CampoId == comum).ValorTexto);
            // Consentimento fica como prova do aceite, mesmo marcado.
            Assert.True(valores.Single(v => v.CampoId == aceite).ValorBooleano);
            Assert.Equal(1, await Api.NoBancoAsync(C.EmpresaA, db => db.ConsentimentosCampo.IgnoreQueryFilters().CountAsync(e => e.RegistroId == cliente && e.EntidadeAlvo == EntidadeAlvo.Cliente)));
            Assert.False(await Api.NoBancoAsync(C.EmpresaA, db => db.ArquivosCampo.IgnoreQueryFilters().Where(a => a.Id == arquivo).Select(a => a.Ativo).SingleAsync()));

            // Auditoria: nenhum valor antigo sobrou em lugar nenhum e há uma linha de anonimização sem valores.
            var linhas = await Api.NoBancoAsync(C.EmpresaA, db => db.RegistrosAlteracao.AsNoTracking().Where(r => r.EntidadeAlvo == EntidadeAlvo.Cliente && r.RegistroId == cliente).ToListAsync());
            var tudo = string.Join("\n", linhas.Select(r => $"{r.Titulo}|{r.DadosAntes}|{r.DadosDepois}"));
            foreach (var proibido in new[] { nome, emailInicial, emailNovo, "Mariazinha" })
                Assert.DoesNotContain(proibido, tudo);
            var anon = linhas.Single(r => r.Acao == "Anonimizacao");
            Assert.Equal(Marcador, anon.Titulo);
            Assert.Equal((long?)C.AdminA, anon.UsuarioId);
            Assert.DoesNotContain("@", anon.DadosDepois);

            // Irreversível: de novo, o sistema recusa, e o nome já não serve de confirmação.
            Assert.Contains("já foi anonimizado", await EsperarAsync(await admin.PostAsJsonAsync($"/api/lgpd/cliente/{cliente}/anonimizar", new { confirmacao = nome }), HttpStatusCode.UnprocessableEntity));
            // A exportação mostra o marcador, não o valor.
            var export = (await LerJsonAsync(await admin.GetAsync($"/api/lgpd/cliente/{cliente}/exportar"))).ToString();
            Assert.DoesNotContain(emailNovo, export);
            Assert.Contains(Marcador, export);
        }
        finally
        {
            foreach (var id in new[] { nomeCampo, emailCampo }) await MarcarAsync(admin, id, false);
            foreach (var id in new[] { apelido, idade, rubrica, comum, aceite }) await admin.DeleteAsync($"/odata/Campos({id})");
        }
    }

    [Fact]
    public async Task Anonimizar_contato_troca_os_campos_marcados_do_contato()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var emailCampo = await CampoNativoAsync("PessoaContato_Email");
        try
        {
            await MarcarAsync(admin, emailCampo, true);
            var nome = Unico("Contato titular");
            var contato = await Api.NoBancoAsync(C.EmpresaA, async db =>
            {
                var p = new PessoaContato { EmpresaId = C.EmpresaA, Nome = nome, ClienteId = C.ClienteA, Email = "contato.titular@teste.local", Telefone = "1130000000" };
                db.PessoasContato.Add(p);
                await db.SaveChangesAsync();
                return p.Id;
            });
            await EsperarAsync(await admin.PostAsJsonAsync($"/api/lgpd/contato/{contato}/anonimizar", new { confirmacao = nome }), HttpStatusCode.OK);
            var p = await Api.NoBancoAsync(C.EmpresaA, db => db.PessoasContato.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == contato));
            Assert.Equal(Marcador, p.Email);
            Assert.Equal(nome, p.Nome);   // nome não estava marcado
            Assert.Equal("1130000000", p.Telefone);
        }
        finally { await MarcarAsync(admin, emailCampo, false); }
    }

    // ------------------------------------------------------------------ auditoria mascarada
    [Fact]
    public async Task Auditoria_mostra_o_valor_antigo_so_ao_administrador_nos_campos_marcados()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var emailCampo = await CampoNativoAsync("Cliente_Email");
        try
        {
            var (nomeCliente, emailAntigo, cliente) = await NovoClienteAsync(admin);
            var emailNovo = $"{Guid.NewGuid():N}@novo.teste";
            // Muda o e-mail (marcado) e o telefone (não marcado) com o campo ainda sem marca, depois marca.
            await MarcarAsync(admin, emailCampo, true);
            await EsperarAsync(await PatchAsync(admin, $"/odata/Clientes({cliente})", new { Email = emailNovo, Telefone = "11911112222" }), HttpStatusCode.OK);

            // Filtra pelo título: a auditoria do cadastro de Campo também sai com EntidadeAlvo = Cliente e o id do campo,
            // que num banco novo pode coincidir com o id do cliente.
            var url = $"/odata/RegistrosAlteracao?$filter=EntidadeAlvo eq 'Cliente' and RegistroId eq {cliente} and Acao eq 'Alteracao' and Titulo eq '{nomeCliente}'";
            var doAdmin = (await ListaAsync(admin, url)).Single();
            var antesAdmin = Prop(doAdmin, "DadosAntes").GetString()!;
            Assert.Contains(emailAntigo, antesAdmin);
            Assert.Contains("11988887777", antesAdmin);

            var daAna = (await ListaAsync(ana, url)).Single();
            var antesAna = Prop(daAna, "DadosAntes").GetString()!;
            Assert.DoesNotContain(emailAntigo, antesAna);
            using (var doc = JsonDocument.Parse(antesAna))
            {
                Assert.Equal("[OCULTO]", doc.RootElement.GetProperty("Email").GetString());
                Assert.Equal("11988887777", doc.RootElement.GetProperty("Telefone").GetString());   // não marcado: aparece
            }
            // Por id também.
            var porId = await LerJsonAsync(await ana.GetAsync($"/odata/RegistrosAlteracao({Prop(daAna, "Id").GetInt64()})"));
            Assert.DoesNotContain(emailAntigo, Prop(porId, "DadosAntes").GetString()!);
            // Com $select e $orderby a troca também vale (o OData compõe por cima da leitura mascarada).
            var selecionado = await ListaAsync(ana, $"/odata/RegistrosAlteracao?$filter=RegistroId eq {cliente}&$select=Id,DadosAntes&$orderby=Id desc");
            Assert.DoesNotContain(emailAntigo, string.Join(" ", selecionado.Select(s => s.ToString())));
            // O que o Ana vê na leitura não muda o que está gravado.
            Assert.Contains(emailAntigo, await Api.NoBancoAsync(C.EmpresaA, db => db.RegistrosAlteracao.AsNoTracking().Where(r => r.Id == Prop(daAna, "Id").GetInt64()).Select(r => r.DadosAntes!).SingleAsync()));
        }
        finally { await MarcarAsync(admin, emailCampo, false); }
    }
}
