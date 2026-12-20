using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Campos avançados: anexo (envio/baixa com permissão e validação do tipo real), vários valores, listas de opções
/// compartilhadas, limitação de itens (filtro e fórmula, conferidos no servidor) e permissão de visualização por seção.
/// </summary>
public class CamposAvancadosTests(ApiFixture api) : TesteApi(api)
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n%%EOF\n");
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0x0D, 0x49, 0x48, 0x44, 0x52];

    private static string Rota(long negocio, long campo, string sufixo = "") => $"/api/valores-campo/Negocio/{negocio}/{campo}{sufixo}";

    private static Task<HttpResponseMessage> EnviarAsync(HttpClient http, long negocio, long campo, string nome, byte[] bytes)
    {
        var form = new MultipartFormDataContent();
        var parte = new ByteArrayContent(bytes);
        parte.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(parte, "arquivo", nome);
        return http.PostAsync(Rota(negocio, campo, "/arquivos"), form);
    }

    private static Task<HttpResponseMessage> GravarAsync(HttpClient http, long negocio, long campo, object? valor)
        => http.PutAsJsonAsync($"/api/valores-campo/Negocio/{negocio}", new { valores = new Dictionary<string, object?> { [campo.ToString()] = valor } });

    private static async Task<JsonElement?> LerAsync(HttpClient http, long negocio, long campo)
    {
        var json = await LerJsonAsync(await http.GetAsync($"/api/valores-campo/Negocio/{negocio}"));
        return json.TryGetProperty(campo.ToString(), out var v) && v.ValueKind != JsonValueKind.Null ? v : null;
    }

    private async Task<long> NovoCampoAsync(HttpClient admin, string tipo, object? extras = null, string entidade = "Negocio")
    {
        var corpo = new Dictionary<string, object?> { ["Nome"] = Unico("Campo " + tipo), ["Tipo"] = tipo, ["EntidadeAlvo"] = entidade, ["Visivel"] = true };
        foreach (var p in extras?.GetType().GetProperties() ?? []) corpo[p.Name] = p.GetValue(extras);
        return IdDe(await CriarAsync(admin, "/odata/Campos", corpo));
    }

    // ------------------------------------------------------------------ 2.13 Anexo

    [Fact]
    public async Task Anexo_envia_baixa_com_nome_original_e_remove()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var dora = await ComoAsync(Cenario.EmailDora);
        using var caio = await ComoAsync(Cenario.EmailCaio);
        var campo = await NovoCampoAsync(admin, "Anexo", new { PermiteMultiplosValores = true });
        var negocio = await NovoNegocioAsync(C.Ana);

        var resp = await EnviarAsync(ana, negocio, campo, "contrato ação.pdf", Pdf);
        await EsperarAsync(resp, HttpStatusCode.Created);
        var arquivo = await LerJsonAsync(resp);
        var arquivoId = Prop(arquivo, "id").GetInt64();
        Assert.Equal("contrato ação.pdf", Prop(arquivo, "nome").GetString());
        await EsperarAsync(await EnviarAsync(ana, negocio, campo, "logo.png", Png), HttpStatusCode.Created);

        var lido = (await LerAsync(ana, negocio, campo))!.Value;
        Assert.Equal(2, lido.GetArrayLength());
        Assert.Equal("contrato ação.pdf", Prop(lido[0], "nome").GetString());

        // Quem vê o registro baixa; quem não vê o registro, não.
        var baixa = await dora.GetAsync(Rota(negocio, campo, $"/arquivos/{arquivoId}"));
        await EsperarAsync(baixa, HttpStatusCode.OK);
        Assert.Equal(Pdf, await baixa.Content.ReadAsByteArrayAsync());
        Assert.Equal("attachment", baixa.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal("contrato ação.pdf", baixa.Content.Headers.ContentDisposition.FileNameStar ?? baixa.Content.Headers.ContentDisposition.FileName);
        Assert.Equal("application/pdf", baixa.Content.Headers.ContentType!.MediaType);
        await EsperarAsync(await caio.GetAsync(Rota(negocio, campo, $"/arquivos/{arquivoId}")), HttpStatusCode.NotFound);
        // Arquivo de outro campo/registro não sai por este caminho.
        var outroNegocio = await NovoNegocioAsync(C.Ana);
        await EsperarAsync(await ana.GetAsync(Rota(outroNegocio, campo, $"/arquivos/{arquivoId}")), HttpStatusCode.NotFound);

        // Gravar valores não mexe nos arquivos (nem aceita lista diferente).
        await EsperarAsync(await GravarAsync(ana, negocio, campo, new[] { arquivoId }), HttpStatusCode.UnprocessableEntity);

        await EsperarAsync(await ana.DeleteAsync(Rota(negocio, campo, $"/arquivos/{arquivoId}")), HttpStatusCode.NoContent);
        Assert.Equal(1, (await LerAsync(ana, negocio, campo))!.Value.GetArrayLength());
        await EsperarAsync(await ana.GetAsync(Rota(negocio, campo, $"/arquivos/{arquivoId}")), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Anexo_de_um_arquivo_so_substitui_o_anterior()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = await NovoCampoAsync(admin, "Anexo");
        var negocio = await NovoNegocioAsync(C.AdminA);
        await EsperarAsync(await EnviarAsync(admin, negocio, campo, "um.pdf", Pdf), HttpStatusCode.Created);
        await EsperarAsync(await EnviarAsync(admin, negocio, campo, "dois.png", Png), HttpStatusCode.Created);
        var lido = (await LerAsync(admin, negocio, campo))!.Value;
        Assert.Equal(1, lido.GetArrayLength());
        Assert.Equal("dois.png", Prop(lido[0], "nome").GetString());
    }

    [Fact]
    public async Task Anexo_bloqueia_executavel_conteudo_falso_tipo_nao_permitido_e_tamanho()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = await NovoCampoAsync(admin, "Anexo", new { ArquivoTiposPermitidos = new[] { "pdf", ".PNG" }, ArquivoTamanhoMaximoMb = 1 });
        var negocio = await NovoNegocioAsync(C.AdminA);
        var executavel = new byte[] { (byte)'M', (byte)'Z', 0x90, 0, 3, 0, 0, 0 };

        // Extensão executável, mesmo permitida no campo, nunca passa; nem executável com extensão de imagem.
        Assert.Contains("executáveis", await EsperarAsync(await EnviarAsync(admin, negocio, campo, "setup.exe", executavel), HttpStatusCode.UnprocessableEntity));
        await EsperarAsync(await EnviarAsync(admin, negocio, campo, "foto.png", executavel), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await EnviarAsync(admin, negocio, campo, "foto.php.png", Png), HttpStatusCode.UnprocessableEntity);
        // O conteúdo precisa ser o do formato da extensão.
        await EsperarAsync(await EnviarAsync(admin, negocio, campo, "falso.pdf", Png), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await EnviarAsync(admin, negocio, campo, "texto.pdf", Encoding.UTF8.GetBytes("não sou um pdf")), HttpStatusCode.UnprocessableEntity);
        // Extensão fora da lista do campo.
        await EsperarAsync(await EnviarAsync(admin, negocio, campo, "planilha.csv", Encoding.UTF8.GetBytes("a;b\n1;2\n")), HttpStatusCode.UnprocessableEntity);
        // Tamanho acima do limite do campo (1 MB).
        var grande = new byte[(1024 * 1024) + 10];
        Array.Copy(Pdf, grande, Pdf.Length);
        Assert.Contains("limite de 1 MB", await EsperarAsync(await EnviarAsync(admin, negocio, campo, "grande.pdf", grande), HttpStatusCode.UnprocessableEntity));
        Assert.Null(await LerAsync(admin, negocio, campo));

        // Os válidos entram.
        await EsperarAsync(await EnviarAsync(admin, negocio, campo, "ok.pdf", Pdf), HttpStatusCode.Created);

        // Configuração do campo: extensão executável ou desconhecida e tamanho fora da faixa são recusados.
        await EsperarAsync(await admin.PostAsync("/odata/Campos", Json(new { Nome = Unico("x"), Tipo = "Anexo", EntidadeAlvo = "Negocio", ArquivoTiposPermitidos = new[] { "exe" } })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsync("/odata/Campos", Json(new { Nome = Unico("x"), Tipo = "Anexo", EntidadeAlvo = "Negocio", ArquivoTiposPermitidos = new[] { "xyz" } })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsync("/odata/Campos", Json(new { Nome = Unico("x"), Tipo = "Anexo", EntidadeAlvo = "Negocio", ArquivoTamanhoMaximoMb = 500 })), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Anexo_sem_limite_configurado_usa_10_MB()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = await NovoCampoAsync(admin, "Anexo");
        var negocio = await NovoNegocioAsync(C.AdminA);
        var onzeMb = new byte[(11 * 1024 * 1024)];
        Array.Copy(Pdf, onzeMb, Pdf.Length);
        Assert.Contains("limite de 10 MB", await EsperarAsync(await EnviarAsync(admin, negocio, campo, "enorme.pdf", onzeMb), HttpStatusCode.UnprocessableEntity));
    }

    [Fact]
    public async Task Anexo_respeita_permissao_do_campo_para_baixar_e_enviar()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var dora = await ComoAsync(Cenario.EmailDora);
        // Visível só para a equipe Norte; editável só pelo admin.
        var campo = await NovoCampoAsync(admin, "Anexo", new { VisivelParaEquipes = new[] { C.EquipeNorte }, EditavelPorUsuarios = new[] { C.AdminA } });
        var negocio = await NovoNegocioAsync(C.Ana);

        await EsperarAsync(await EnviarAsync(ana, negocio, campo, "ana.pdf", Pdf), HttpStatusCode.Forbidden);
        var resp = await EnviarAsync(admin, negocio, campo, "admin.pdf", Pdf);
        await EsperarAsync(resp, HttpStatusCode.Created);
        var id = Prop(await LerJsonAsync(resp), "id").GetInt64();

        await EsperarAsync(await ana.GetAsync(Rota(negocio, campo, $"/arquivos/{id}")), HttpStatusCode.OK);
        // Dora vê o negócio, mas não está na equipe que vê o campo.
        await EsperarAsync(await dora.GetAsync(Rota(negocio, campo, $"/arquivos/{id}")), HttpStatusCode.Forbidden);
        Assert.Null(await LerAsync(dora, negocio, campo));
        await EsperarAsync(await ana.DeleteAsync(Rota(negocio, campo, $"/arquivos/{id}")), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Anexo_recusa_envio_para_campo_que_nao_e_anexo()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var texto = await NovoCampoAsync(admin, "Texto");
        var negocio = await NovoNegocioAsync(C.AdminA);
        await EsperarAsync(await EnviarAsync(admin, negocio, texto, "a.pdf", Pdf), HttpStatusCode.NotFound);
    }

    // ------------------------------------------------------------------ 2.10 Vários valores

    [Fact]
    public async Task Varios_valores_validam_cada_item_removem_repetidos_e_voltam_como_lista()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = await NovoCampoAsync(admin, "Texto", new { PermiteMultiplosValores = true, Mascara = "AAA-9999" });
        var negocio = await NovoNegocioAsync(C.AdminA);

        await EsperarAsync(await GravarAsync(admin, negocio, campo, new[] { "ABC-1234", "abc-1234", "XYZ-0001" }), HttpStatusCode.NoContent);
        var lido = (await LerAsync(admin, negocio, campo))!.Value;
        Assert.Equal(["ABC-1234", "XYZ-0001"], lido.EnumerateArray().Select(x => x.GetString()));

        // Um item fora da máscara derruba a gravação inteira e o valor antigo fica.
        await EsperarAsync(await GravarAsync(admin, negocio, campo, new[] { "ABC-1234", "errado" }), HttpStatusCode.UnprocessableEntity);
        Assert.Equal(2, (await LerAsync(admin, negocio, campo))!.Value.GetArrayLength());

        // Valor único (não lista) vira lista de um item; vazio limpa.
        await EsperarAsync(await GravarAsync(admin, negocio, campo, "QWE-9999"), HttpStatusCode.NoContent);
        Assert.Equal(["QWE-9999"], (await LerAsync(admin, negocio, campo))!.Value.EnumerateArray().Select(x => x.GetString()));
        await EsperarAsync(await GravarAsync(admin, negocio, campo, Array.Empty<string>()), HttpStatusCode.NoContent);
        Assert.Null(await LerAsync(admin, negocio, campo));
    }

    [Fact]
    public async Task Varios_valores_numericos_e_limites_do_campo()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = await NovoCampoAsync(admin, "Numero", new { PermiteMultiplosValores = true, ValorMaximo = 100 });
        var negocio = await NovoNegocioAsync(C.AdminA);

        await EsperarAsync(await GravarAsync(admin, negocio, campo, new object[] { 5, "7", 5 }), HttpStatusCode.NoContent);
        Assert.Equal([5, 7], (await LerAsync(admin, negocio, campo))!.Value.EnumerateArray().Select(x => x.GetInt32()));
        await EsperarAsync(await GravarAsync(admin, negocio, campo, new object[] { 5, 1.5 }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await GravarAsync(admin, negocio, campo, new object[] { 5, 101 }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await GravarAsync(admin, negocio, campo, Enumerable.Range(1, 51).ToArray()), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Varios_valores_nao_combinam_com_valor_unico_nem_campo_calculado_e_so_valem_para_alguns_tipos()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await EsperarAsync(await admin.PostAsync("/odata/Campos", Json(new { Nome = Unico("u"), Tipo = "Email", EntidadeAlvo = "Negocio", PermiteMultiplosValores = true, ValorUnico = true })),
            HttpStatusCode.UnprocessableEntity);
        // Em tipos que não aceitam, o indicador é desligado.
        var data = await CriarAsync(admin, "/odata/Campos", new { Nome = Unico("d"), Tipo = "Data", EntidadeAlvo = "Negocio", PermiteMultiplosValores = true });
        Assert.False(Prop(data, "PermiteMultiplosValores").GetBoolean());
        // Campo calculado não vira lista.
        var calculado = await CriarAsync(admin, "/odata/Campos", new { Nome = Unico("c"), Tipo = "Texto", EntidadeAlvo = "Negocio", PermiteMultiplosValores = true, Formula = "'x'" });
        Assert.False(Prop(calculado, "PermiteMultiplosValores").GetBoolean());
    }

    [Fact]
    public async Task Varios_valores_na_formula_sao_lista_e_ligar_o_indicador_converte_os_valores_gravados()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var emails = await CriarAsync(admin, "/odata/Campos", new { Nome = Unico("Emails"), Tipo = "Email", EntidadeAlvo = "Negocio", Visivel = true });
        var emailsId = IdDe(emails);
        var apelido = Prop(emails, "Chave").GetString()!["Negocio_".Length..];
        var resumo = await NovoCampoAsync(admin, "Texto", new { Formula = $"($campos.{apelido} || []).length + ':' + ([].concat($campos.{apelido} || [])).join('|')" });
        var negocio = await NovoNegocioAsync(C.AdminA);

        await EsperarAsync(await GravarAsync(admin, negocio, emailsId, "a@x.com"), HttpStatusCode.NoContent);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Campos({emailsId})", new { PermiteMultiplosValores = true }), HttpStatusCode.OK);
        // O valor antigo virou lista de um item.
        Assert.Equal(["a@x.com"], (await LerAsync(admin, negocio, emailsId))!.Value.EnumerateArray().Select(x => x.GetString()));

        await EsperarAsync(await GravarAsync(admin, negocio, emailsId, new[] { "a@x.com", "b@x.com" }), HttpStatusCode.NoContent);
        // Fórmula: $campos.Emails é uma lista (.includes, .length, .join).
        Assert.Equal("2:a@x.com|b@x.com", (await LerAsync(admin, negocio, resumo))!.Value.GetString());
        // Contém: coluna ValorTexto guarda todos separados por "; " (filtros "contém" no valor cru).
        var texto = await Api.NoBancoAsync(C.EmpresaA, db => db.ValoresCampo.AsNoTracking().Where(v => v.CampoId == emailsId && v.RegistroId == negocio).Select(v => v.ValorTexto).SingleAsync());
        Assert.Equal("a@x.com; b@x.com", texto);

        // Desligar volta ao primeiro valor.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Campos({emailsId})", new { PermiteMultiplosValores = false }), HttpStatusCode.OK);
        Assert.Equal("a@x.com", (await LerAsync(admin, negocio, emailsId))!.Value.GetString());
    }

    // ------------------------------------------------------------------ 2.20 Listas de opções

    private static async Task<JsonElement> OpcoesDoCampoAsync(HttpClient admin, long campo)
    {
        // Pela coleção (como as telas): Campos(id) não carrega a navegação.
        var lista = await ListaAsync(admin, $"/odata/Campos?$filter=Id eq {campo}&$select=Id&$expand=Opcoes($orderby=Ordem,Id)");
        return Prop(lista.Single(), "Opcoes");
    }

    [Fact]
    public async Task Lista_compartilhada_atualiza_todos_os_campos_e_inativa_opcao_em_uso()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var criada = await CriarAsync(admin, "/api/listas-opcoes", new
        {
            Nome = Unico("Segmentos"),
            Itens = new[] { new { Rotulo = "Varejo" }, new { Rotulo = "Indústria" }, new { Rotulo = "Serviços" } },
        });
        var listaId = Prop(criada, "id").GetInt64();
        var itens = Prop(criada, "itens").EnumerateArray().Select(i => (Id: Prop(i, "id").GetInt64(), Rotulo: Prop(i, "rotulo").GetString()!)).ToList();

        var campoLista = await NovoCampoAsync(admin, "Lista", new { ListaOpcoesId = listaId });
        var campoMulti = await NovoCampoAsync(admin, "MultiLista", new { ListaOpcoesId = listaId });
        var campoCliente = await NovoCampoAsync(admin, "Lista", new { ListaOpcoesId = listaId }, entidade: "Cliente");
        Assert.Equal(["Varejo", "Indústria", "Serviços"], (await OpcoesDoCampoAsync(admin, campoLista)).EnumerateArray().Select(o => Prop(o, "Rotulo").GetString()));

        // Opções vêm da lista: não se edita no campo.
        await EsperarAsync(await admin.PostAsync("/odata/Campos@Opcoes", Json(new { CampoId = campoLista, Rotulo = "Outra", Valor = "Outra" })), HttpStatusCode.UnprocessableEntity);

        var opLista = (await OpcoesDoCampoAsync(admin, campoLista)).EnumerateArray().ToList();
        var opMulti = (await OpcoesDoCampoAsync(admin, campoMulti)).EnumerateArray().ToList();
        var negocio = await NovoNegocioAsync(C.AdminA);
        var outro = await NovoNegocioAsync(C.AdminA);
        await EsperarAsync(await GravarAsync(admin, negocio, campoLista, Prop(opLista[0], "Id").GetInt64()), HttpStatusCode.NoContent);
        await EsperarAsync(await GravarAsync(admin, negocio, campoMulti, new[] { Prop(opMulti[0], "Id").GetInt64(), Prop(opMulti[1], "Id").GetInt64() }), HttpStatusCode.NoContent);

        // Renomear, reordenar, incluir e retirar (Serviços sem uso: apaga; Varejo em uso: inativa).
        var resp = await admin.PutAsync($"/api/listas-opcoes/{listaId}", Json(new
        {
            Nome = Prop(criada, "nome").GetString(),
            Itens = new object[]
            {
                new { Id = itens[1].Id, Rotulo = "Indústria e logística", Ordem = 0 },
                new { Rotulo = "Educação", Ordem = 1 },
            },
        }));
        await EsperarAsync(resp, HttpStatusCode.OK);

        foreach (var campo in new[] { campoLista, campoMulti, campoCliente })
        {
            var ops = (await OpcoesDoCampoAsync(admin, campo)).EnumerateArray().ToList();
            var rotulos = ops.Where(o => !Prop(o, "Inativa").GetBoolean()).Select(o => Prop(o, "Rotulo").GetString()).ToList();
            Assert.Equal(["Indústria e logística", "Educação"], rotulos);
            Assert.DoesNotContain(ops, o => Prop(o, "Rotulo").GetString() == "Serviços");
        }
        // Varejo continua nos campos que o usam, só inativo.
        Assert.Contains((await OpcoesDoCampoAsync(admin, campoLista)).EnumerateArray(), o => Prop(o, "Rotulo").GetString() == "Varejo" && Prop(o, "Inativa").GetBoolean());

        // O valor antigo continua lido e reenviá-lo é aceito; escolher a opção inativa em outro registro, não.
        Assert.Equal(Prop(opLista[0], "Id").GetInt64(), (await LerAsync(admin, negocio, campoLista))!.Value.GetInt64());
        await EsperarAsync(await GravarAsync(admin, negocio, campoLista, Prop(opLista[0], "Id").GetInt64()), HttpStatusCode.NoContent);
        await EsperarAsync(await GravarAsync(admin, outro, campoLista, Prop(opLista[0], "Id").GetInt64()), HttpStatusCode.UnprocessableEntity);
        // O nome gravado no valor acompanhou a renomeação da MultiLista.
        var nomes = await Api.NoBancoAsync(C.EmpresaA, db => db.ValoresCampo.AsNoTracking().Where(v => v.CampoId == campoMulti && v.RegistroId == negocio).Select(v => v.ValorTextoGrande).SingleAsync());
        Assert.Equal("[\"Varejo\",\"Ind\\u00FAstria e log\\u00EDstica\"]", nomes);

        // Lista em uso não é excluída; sem campos, é.
        await EsperarAsync(await admin.DeleteAsync($"/api/listas-opcoes/{listaId}"), HttpStatusCode.UnprocessableEntity);
        // Desligar a lista deixa as opções no campo como próprias.
        foreach (var campo in new[] { campoLista, campoMulti, campoCliente })
            await EsperarAsync(await PatchAsync(admin, $"/odata/Campos({campo})", new { ListaOpcoesId = (long?)null }), HttpStatusCode.OK);
        await EsperarAsync(await admin.PostAsync("/odata/Campos@Opcoes", Json(new { CampoId = campoLista, Rotulo = "Própria", Valor = "Própria" })), HttpStatusCode.Created);
        await EsperarAsync(await admin.DeleteAsync($"/api/listas-opcoes/{listaId}"), HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Lista_de_opcoes_valida_nome_e_itens()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var nome = Unico("Lista");
        await CriarAsync(admin, "/api/listas-opcoes", new { Nome = nome, Itens = new[] { new { Rotulo = "A" } } });
        await EsperarAsync(await admin.PostAsync("/api/listas-opcoes", Json(new { Nome = nome.ToUpperInvariant() })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsync("/api/listas-opcoes", Json(new { Nome = " " })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsync("/api/listas-opcoes", Json(new { Nome = Unico("Rep"), Itens = new[] { new { Rotulo = "A" }, new { Rotulo = "a" } } })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsync("/odata/Campos", Json(new { Nome = Unico("x"), Tipo = "Lista", EntidadeAlvo = "Negocio", ListaOpcoesId = 999999999L })), HttpStatusCode.UnprocessableEntity);
        // Vendedor lê as listas, mas não altera.
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.GetAsync("/api/listas-opcoes"), HttpStatusCode.OK);
        await EsperarAsync(await ana.PostAsync("/api/listas-opcoes", Json(new { Nome = Unico("Ana") })), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Opcao_de_campo_em_uso_e_inativada_ao_excluir_e_sem_uso_e_apagada()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = await NovoCampoAsync(admin, "Lista");
        long Nova(JsonElement j) => IdDe(j);
        var usada = Nova(await CriarAsync(admin, "/odata/Campos@Opcoes", new { CampoId = campo, Rotulo = "Usada", Valor = "Usada" }));
        var livre = Nova(await CriarAsync(admin, "/odata/Campos@Opcoes", new { CampoId = campo, Rotulo = "Livre", Valor = "Livre" }));
        var negocio = await NovoNegocioAsync(C.AdminA);
        await EsperarAsync(await GravarAsync(admin, negocio, campo, usada), HttpStatusCode.NoContent);

        await EsperarAsync(await admin.DeleteAsync($"/odata/Campos@Opcoes({usada})"), HttpStatusCode.NoContent);
        await EsperarAsync(await admin.DeleteAsync($"/odata/Campos@Opcoes({livre})"), HttpStatusCode.NoContent);
        var ops = (await OpcoesDoCampoAsync(admin, campo)).EnumerateArray().ToList();
        Assert.Single(ops);
        Assert.True(Prop(ops[0], "Inativa").GetBoolean());
        Assert.Equal(usada, (await LerAsync(admin, negocio, campo))!.Value.GetInt64());
    }

    // ------------------------------------------------------------------ 2.16 Limitar itens

    private async Task<(long Cliente, long OutroCliente, long ContatoDoCliente, long ContatoDoOutro)> CriarContatosAsync()
        => await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var outro = new Cliente { EmpresaId = C.EmpresaA, Nome = Unico("Cliente Beta") };
            db.Clientes.Add(outro);
            await db.SaveChangesAsync();
            var c1 = new PessoaContato { EmpresaId = C.EmpresaA, Nome = Unico("Contato Alfa"), ClienteId = C.ClienteA };
            var c2 = new PessoaContato { EmpresaId = C.EmpresaA, Nome = Unico("Contato Beta"), ClienteId = outro.Id };
            db.PessoasContato.AddRange(c1, c2);
            await db.SaveChangesAsync();
            return (C.ClienteA, outro.Id, c1.Id, c2.Id);
        });

    private static async Task<List<long>> BuscarAsync(HttpClient http, long negocio, long campo, string? busca = null, object? corpo = null)
    {
        var resp = await http.PostAsync(Rota(negocio, campo, "/opcoes"), Json(corpo ?? new { Busca = busca }));
        await EsperarAsync(resp, HttpStatusCode.OK);
        return (await LerJsonAsync(resp)).EnumerateArray().Select(x => Prop(x, "id").GetInt64()).ToList();
    }

    [Fact]
    public async Task Filtro_por_formula_do_registro_limita_a_busca_e_e_conferido_ao_gravar()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var (_, _, contatoDoCliente, contatoDoOutro) = await CriarContatosAsync();
        var campo = await NovoCampoAsync(admin, "Referencia", new { EntidadeReferencia = "PessoaContato", FormulaFiltroItens = "$item.ClienteId == $registro.ClienteId" });
        var negocio = await NovoNegocioAsync(C.Ana); // cliente do negócio: ClienteA

        var oferecidos = await BuscarAsync(ana, negocio, campo);
        Assert.Contains(contatoDoCliente, oferecidos);
        Assert.DoesNotContain(contatoDoOutro, oferecidos);

        await EsperarAsync(await GravarAsync(ana, negocio, campo, contatoDoOutro), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await GravarAsync(ana, negocio, campo, contatoDoCliente), HttpStatusCode.NoContent);

        // Em edição (registro novo, valores ainda não salvos), a fórmula enxerga o que está digitado.
        var clienteDoOutro = await ClienteDoContatoAsync(contatoDoOutro);
        var emEdicao = await BuscarAsync(ana, 0, campo, corpo: new { Nativos = new Dictionary<string, object> { ["ClienteId"] = clienteDoOutro } });
        Assert.Contains(contatoDoOutro, emEdicao);
        Assert.DoesNotContain(contatoDoCliente, emEdicao);
    }

    private Task<long> ClienteDoContatoAsync(long contato)
        => Api.NoBancoAsync(C.EmpresaA, db => db.PessoasContato.IgnoreQueryFilters().Where(c => c.Id == contato).Select(c => c.ClienteId).SingleAsync());

    [Fact]
    public async Task Filtro_simples_por_condicao_vale_na_referencia_e_na_lista_e_e_validado_na_configuracao()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (_, outro, _, _) = await CriarContatosAsync();
        var nomeOutro = await Api.NoBancoAsync(C.EmpresaA, db => db.Clientes.IgnoreQueryFilters().Where(c => c.Id == outro).Select(c => c.Nome).SingleAsync());
        var filtro = JsonSerializer.Serialize(new[] { new { campo = "Nome", operador = "Contem", valor = "Cliente Beta" } });
        var campo = await NovoCampoAsync(admin, "Referencia", new { EntidadeReferencia = "Cliente", FiltroItens = filtro });
        var negocio = await NovoNegocioAsync(C.AdminA);

        var oferecidos = await BuscarAsync(admin, negocio, campo);
        Assert.Contains(outro, oferecidos);
        Assert.DoesNotContain(C.ClienteA, oferecidos);
        await EsperarAsync(await GravarAsync(admin, negocio, campo, C.ClienteA), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await GravarAsync(admin, negocio, campo, outro), HttpStatusCode.NoContent);
        Assert.Equal(nomeOutro, Prop((await LerAsync(admin, negocio, campo))!.Value, "nome").GetString());

        // Campo personalizado do item (Referência): $campos.Apelido.
        var segmento = await CriarAsync(admin, "/odata/Campos", new { Nome = Unico("Segmento"), Tipo = "Texto", EntidadeAlvo = "Cliente", Visivel = true });
        var apelido = Prop(segmento, "Chave").GetString()!["Cliente_".Length..];
        await EsperarAsync(await PutValorClienteAsync(admin, outro, IdDe(segmento), "premium"), HttpStatusCode.NoContent);
        var porCampo = await NovoCampoAsync(admin, "Referencia", new
        {
            EntidadeReferencia = "Cliente",
            FiltroItens = JsonSerializer.Serialize(new[] { new { campo = "$campos." + apelido, operador = "Igual", valor = "premium" } }),
        });
        Assert.Equal([outro], (await BuscarAsync(admin, negocio, porCampo)).Where(i => i == outro || i == C.ClienteA).ToList());

        // Lista: condição sobre o nome da opção; opção fora do filtro é recusada.
        var lista = await NovoCampoAsync(admin, "Lista", new { FiltroItens = JsonSerializer.Serialize(new[] { new { campo = "Rotulo", operador = "Contem", valor = "Gold" } }) });
        var ouro = IdDe(await CriarAsync(admin, "/odata/Campos@Opcoes", new { CampoId = lista, Rotulo = "Plano Gold", Valor = "Plano Gold" }));
        var prata = IdDe(await CriarAsync(admin, "/odata/Campos@Opcoes", new { CampoId = lista, Rotulo = "Plano Prata", Valor = "Plano Prata" }));
        Assert.Equal([ouro], await BuscarAsync(admin, negocio, lista));
        await EsperarAsync(await GravarAsync(admin, negocio, lista, prata), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await GravarAsync(admin, negocio, lista, ouro), HttpStatusCode.NoContent);

        // Configuração inválida.
        await EsperarAsync(await admin.PostAsync("/odata/Campos", Json(new { Nome = Unico("x"), Tipo = "Referencia", EntidadeReferencia = "Cliente", EntidadeAlvo = "Negocio", FiltroItens = JsonSerializer.Serialize(new[] { new { campo = "NaoExiste", operador = "Igual", valor = "x" } }) })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsync("/odata/Campos", Json(new { Nome = Unico("x"), Tipo = "Referencia", EntidadeReferencia = "Cliente", EntidadeAlvo = "Negocio", FormulaFiltroItens = "$item.Nome ==" })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsync("/odata/Campos", Json(new { Nome = Unico("x"), Tipo = "Referencia", EntidadeReferencia = "Cliente", EntidadeAlvo = "Negocio", FiltroItens = "isto não é json" })), HttpStatusCode.UnprocessableEntity);
    }

    private static Task<HttpResponseMessage> PutValorClienteAsync(HttpClient http, long cliente, long campo, string valor)
        => http.PutAsJsonAsync($"/api/valores-campo/Cliente/{cliente}", new { valores = new Dictionary<string, object?> { [campo.ToString()] = valor } });

    // ------------------------------------------------------------------ 2.8 Permissão por seção

    [Fact]
    public async Task Secao_com_visivel_para_esconde_secao_campos_e_valores_exclusivos_de_quem_nao_pode_ver()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);   // equipe Norte
        using var dora = await ComoAsync(Cenario.EmailDora); // vê todos os negócios, fora da equipe Norte

        var formulario = IdDe(await CriarAsync(admin, "/odata/Formularios", new { Nome = Unico("Formulário seções"), EntidadeAlvo = "Negocio" }));
        var secaoRestrita = IdDe(await CriarAsync(admin, "/odata/SecoesFormulario", new { FormularioId = formulario, Nome = "Financeiro", Ordem = 1, VisivelParaEquipes = new[] { C.EquipeNorte } }));
        var secaoLivre = IdDe(await CriarAsync(admin, "/odata/SecoesFormulario", new { FormularioId = formulario, Nome = "Geral", Ordem = 2 }));

        var soNaRestrita = await NovoCampoAsync(admin, "Texto");
        var nasDuas = await NovoCampoAsync(admin, "Texto");
        var foraDeForm = await NovoCampoAsync(admin, "Texto");
        await CriarAsync(admin, "/odata/CamposFormulario", new { FormularioId = formulario, SecaoFormularioId = secaoRestrita, CampoId = soNaRestrita, Ordem = 1, Visivel = true });
        await CriarAsync(admin, "/odata/CamposFormulario", new { FormularioId = formulario, SecaoFormularioId = secaoRestrita, CampoId = nasDuas, Ordem = 2, Visivel = true });
        await CriarAsync(admin, "/odata/CamposFormulario", new { FormularioId = formulario, SecaoFormularioId = secaoLivre, CampoId = nasDuas, Ordem = 1, Visivel = true });

        var negocio = await NovoNegocioAsync(C.Ana);
        foreach (var c in new[] { soNaRestrita, nasDuas, foraDeForm })
            await EsperarAsync(await GravarAsync(ana, negocio, c, "valor " + c), HttpStatusCode.NoContent);

        // Quem está na equipe e o administrador veem tudo.
        foreach (var quem in new[] { ana, admin })
        {
            var todos = await LerJsonAsync(await quem.GetAsync($"/api/valores-campo/Negocio/{negocio}"));
            Assert.True(todos.TryGetProperty(soNaRestrita.ToString(), out _));
        }
        // Dora não vê o valor do campo exclusivo da seção; vê o que também está em seção liberada e o que não está em formulário.
        var daDora = await LerJsonAsync(await dora.GetAsync($"/api/valores-campo/Negocio/{negocio}"));
        Assert.False(daDora.TryGetProperty(soNaRestrita.ToString(), out _));
        Assert.True(daDora.TryGetProperty(nasDuas.ToString(), out _));
        Assert.True(daDora.TryGetProperty(foraDeForm.ToString(), out _));
        // Gravar no campo escondido é recusado; o estado do campo diz que está oculto.
        await EsperarAsync(await GravarAsync(dora, negocio, soNaRestrita, "invasão"), HttpStatusCode.Forbidden);
        var estado = await LerJsonAsync(await dora.GetAsync($"/api/formulas/estado/Negocio/{negocio}"));
        var chave = await Api.NoBancoAsync(C.EmpresaA, db => db.Campos.AsNoTracking().Where(c => c.Id == soNaRestrita).Select(c => c.Chave).SingleAsync());
        Assert.True(Prop(Prop(estado, chave), "oculto").GetBoolean());

        // A seção e os campos dela somem da lista de quem não pode ver (OData), e não somem para o administrador.
        var secoesDora = (await ListaAsync(dora, $"/odata/SecoesFormulario?$filter=FormularioId eq {formulario}")).Select(IdDe).ToList();
        Assert.Equal([secaoLivre], secoesDora);
        var camposDora = (await ListaAsync(dora, $"/odata/CamposFormulario?$filter=FormularioId eq {formulario}")).Select(c => Prop(c, "SecaoFormularioId").GetInt64()).Distinct().ToList();
        Assert.Equal([secaoLivre], camposDora);
        Assert.Equal(2, (await ListaAsync(admin, $"/odata/SecoesFormulario?$filter=FormularioId eq {formulario}")).Count);
        Assert.Equal(3, (await ListaAsync(admin, $"/odata/CamposFormulario?$filter=FormularioId eq {formulario}")).Count);

        // Anexo exclusivo da seção também não baixa.
        var anexo = await NovoCampoAsync(admin, "Anexo");
        await CriarAsync(admin, "/odata/CamposFormulario", new { FormularioId = formulario, SecaoFormularioId = secaoRestrita, CampoId = anexo, Ordem = 3, Visivel = true });
        var resp = await EnviarAsync(ana, negocio, anexo, "x.pdf", Pdf);
        await EsperarAsync(resp, HttpStatusCode.Created);
        var arquivoId = Prop(await LerJsonAsync(resp), "id").GetInt64();
        await EsperarAsync(await dora.GetAsync(Rota(negocio, anexo, $"/arquivos/{arquivoId}")), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.GetAsync(Rota(negocio, anexo, $"/arquivos/{arquivoId}")), HttpStatusCode.OK);

        // Ao liberar a seção (lista vazia), todos voltam a ver.
        await EsperarAsync(await PatchAsync(admin, $"/odata/SecoesFormulario({secaoRestrita})", new { VisivelParaEquipes = Array.Empty<long>() }), HttpStatusCode.OK);
        Assert.True((await LerJsonAsync(await dora.GetAsync($"/api/valores-campo/Negocio/{negocio}"))).TryGetProperty(soNaRestrita.ToString(), out _));
    }

    [Fact]
    public async Task Secao_valida_os_ids_de_visivel_para()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var formulario = IdDe(await CriarAsync(admin, "/odata/Formularios", new { Nome = Unico("Formulário seções 2"), EntidadeAlvo = "Negocio" }));
        await EsperarAsync(await admin.PostAsync("/odata/SecoesFormulario", Json(new { FormularioId = formulario, Nome = "X", VisivelParaEquipes = new[] { 999999999L } })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsync("/odata/SecoesFormulario", Json(new { FormularioId = formulario, Nome = "Y", VisivelParaPerfis = new[] { 999999999L } })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsync("/odata/SecoesFormulario", Json(new { FormularioId = formulario, Nome = "Z", VisivelParaUsuarios = new[] { C.Ana, C.Ana } })), HttpStatusCode.Created);
    }
}
