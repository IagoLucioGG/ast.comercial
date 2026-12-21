using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Lacunas do roteiro de aceite de campos, formulários e produtos (docs/aceite/03-campos-formularios-produtos.md):
/// obrigatório simples, texto informativo, estrutura do formulário de cadastro, redirecionamento do formulário externo
/// e o ciclo de produtos, famílias e grupos. Cada teste cria os próprios dados e limpa o que poderia atrapalhar os outros.
/// </summary>
public class AceiteCamposTests(ApiFixture api) : TesteApi(api)
{
    private static Task<HttpResponseMessage> GravarValoresAsync(HttpClient http, string entidade, long registro, Dictionary<long, object?> valores)
        => http.PutAsJsonAsync($"/api/valores-campo/{entidade}/{registro}", new { valores = valores.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value) });

    // ------------------------------------------------------------------ campos

    [Fact]
    public async Task Obrigatorio_simples_exige_o_valor_mesmo_quando_a_tela_nao_envia_e_nao_deixa_apagar()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var produto = IdDe(await CriarAsync(admin, "/odata/Produtos", new { Nome = Unico("Produto com obrigatório"), Preco = 10m }));
        var opcional = IdDe(await CriarAsync(admin, "/odata/Campos", new { Nome = Unico("Observação"), Tipo = "Texto", EntidadeAlvo = "Produto", Visivel = true }));
        var nomeObrigatorio = Unico("Garantia");
        var obrigatorio = IdDe(await CriarAsync(admin, "/odata/Campos", new { Nome = nomeObrigatorio, Tipo = "Texto", EntidadeAlvo = "Produto", Visivel = true, Obrigatorio = true }));
        try
        {
            // A tela enviou só o campo opcional: o servidor exige o obrigatório que faltou.
            var faltou = await EsperarAsync(await GravarValoresAsync(admin, "Produto", produto, new() { [opcional] = "algo" }), HttpStatusCode.UnprocessableEntity);
            Assert.Contains("Preencha o campo", faltou);

            // Enviar o obrigatório vazio é recusado com o nome do campo.
            var vazio = await EsperarAsync(await GravarValoresAsync(admin, "Produto", produto, new() { [obrigatorio] = "  " }), HttpStatusCode.UnprocessableEntity);
            Assert.Contains($"Preencha o campo \"{nomeObrigatorio}\"", vazio);

            await EsperarAsync(await GravarValoresAsync(admin, "Produto", produto, new() { [obrigatorio] = "12 meses", [opcional] = "algo" }), HttpStatusCode.NoContent);
            var gravados = await LerJsonAsync(await admin.GetAsync($"/api/valores-campo/Produto/{produto}"));
            Assert.Equal("12 meses", gravados.GetProperty(obrigatorio.ToString()).GetString());

            // Depois de preenchido, não dá para apagar.
            await EsperarAsync(await GravarValoresAsync(admin, "Produto", produto, new() { [obrigatorio] = "" }), HttpStatusCode.UnprocessableEntity);
            // O opcional pode ser apagado normalmente.
            await EsperarAsync(await GravarValoresAsync(admin, "Produto", produto, new() { [obrigatorio] = "12 meses", [opcional] = "" }), HttpStatusCode.NoContent);
        }
        finally
        {
            await admin.DeleteAsync($"/odata/Campos({obrigatorio})");
            await admin.DeleteAsync($"/odata/Campos({opcional})");
        }
    }

    [Fact]
    public async Task Campo_guarda_o_texto_informativo_e_so_o_administrador_cria_campos()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = await CriarAsync(admin, "/odata/Campos", new
        {
            Nome = Unico("Campo com dica"), Tipo = "Texto", EntidadeAlvo = "Produto", Visivel = true,
            Descricao = "Informe o código do fabricante, sem espaços.",
        });
        var id = IdDe(campo);
        try
        {
            var lido = await LerJsonAsync(await admin.GetAsync($"/odata/Campos({id})"));
            Assert.Equal("Informe o código do fabricante, sem espaços.", Prop(lido, "Descricao").GetString());

            await EsperarAsync(await PatchAsync(admin, $"/odata/Campos({id})", new { Descricao = "Novo texto." }), HttpStatusCode.OK);
            lido = await LerJsonAsync(await admin.GetAsync($"/odata/Campos({id})"));
            Assert.Equal("Novo texto.", Prop(lido, "Descricao").GetString());

            using var ana = await ComoAsync(Cenario.EmailAna);
            await EsperarAsync(await ana.PostAsync("/odata/Campos", Json(new { Nome = Unico("Proibido"), Tipo = "Texto", EntidadeAlvo = "Produto" })), HttpStatusCode.Forbidden);
            await EsperarAsync(await PatchAsync(ana, $"/odata/Campos({id})", new { Descricao = "Hack" }), HttpStatusCode.Forbidden);
        }
        finally { await admin.DeleteAsync($"/odata/Campos({id})"); }
    }

    // ------------------------------------------------------------------ formulários de cadastro

    [Fact]
    public async Task Formulario_de_cadastro_guarda_secao_largura_dica_e_obrigatorio_e_so_o_administrador_cria()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var formulario = IdDe(await CriarAsync(admin, "/odata/Formularios", new { Nome = Unico("Clientes (aceite)"), EntidadeAlvo = "Cliente", Padrao = false }));
        try
        {
            var secao = IdDe(await CriarAsync(admin, "/odata/SecoesFormulario", new { FormularioId = formulario, Nome = "Dados legais", Ordem = 1, Colunas = 3 }));
            var campoId = IdDe(await CriarAsync(admin, "/odata/CamposFormulario", new
            {
                FormularioId = formulario, SecaoFormularioId = secao, NomeCampoFixo = "Nome", Rotulo = "Razão social", Dica = "Use o nome que consta no CNPJ.",
                LarguraColunas = 2, Obrigatorio = true, Visivel = true, Ordem = 1,
            }));

            var secaoLida = Assert.Single(await ListaAsync(admin, $"/odata/SecoesFormulario?$filter=Id eq {secao}"));
            Assert.Equal(3, Prop(secaoLida, "Colunas").GetInt32());
            var campoLido = Assert.Single(await ListaAsync(admin, $"/odata/CamposFormulario?$filter=Id eq {campoId}"));
            Assert.Equal("Razão social", Prop(campoLido, "Rotulo").GetString());
            Assert.Equal("Use o nome que consta no CNPJ.", Prop(campoLido, "Dica").GetString());
            Assert.Equal(2, Prop(campoLido, "LarguraColunas").GetInt32());
            Assert.True(Prop(campoLido, "Obrigatorio").GetBoolean());
            Assert.Equal(secao, Prop(campoLido, "SecaoFormularioId").GetInt64());

            using var ana = await ComoAsync(Cenario.EmailAna);
            await EsperarAsync(await ana.PostAsync("/odata/Formularios", Json(new { Nome = Unico("Proibido"), EntidadeAlvo = "Cliente" })), HttpStatusCode.Forbidden);
            await EsperarAsync(await ana.DeleteAsync($"/odata/Formularios({formulario})"), HttpStatusCode.Forbidden);
        }
        finally { await admin.DeleteAsync($"/odata/Formularios({formulario})"); }
    }

    // ------------------------------------------------------------------ formulário externo: agradecimento e redirecionamento

    private sealed record Ambiente(long EmpresaId, HttpClient Admin, long AdminId, long Funil, long Etapa);

    private async Task<Ambiente> NovoAmbienteAsync()
    {
        var email = $"admin-{Guid.NewGuid():N}@aceite.teste";
        long adminId = 0, funil = 0, etapa = 0;
        var empresaId = await Api.NoBancoAsync(0, async db =>
        {
            var empresa = new Empresa { Nome = Unico("Empresa aceite"), Ativo = true };
            db.Empresas.Add(empresa);
            await db.SaveChangesAsync();
            db.EmpresaIdAtual = empresa.Id;
            var admin = new Usuario
            {
                EmpresaId = empresa.Id, Nome = "Admin aceite", Email = email, SenhaHash = BCrypt.Net.BCrypt.HashPassword(ApiFixture.SenhaPadrao),
                Tipo = TipoUsuario.Normal, Perfil = PerfilUsuario.Administrador, EmailConfirmado = true, Ativo = true,
            };
            db.Usuarios.Add(admin);
            await db.SaveChangesAsync();
            adminId = admin.Id;
            await SeedDados.CriarDadosPadraoEmpresaAsync(db, empresa.Id);
            await SeedPermissoes.SeedAsync(db, empresa.Id);
            var f = await db.Funis.OrderBy(x => x.Id).FirstAsync();
            funil = f.Id;
            etapa = (await db.EtapasFunil.Where(x => x.FunilId == f.Id).OrderBy(x => x.Id).FirstAsync()).Id;
            return empresa.Id;
        });
        return new Ambiente(empresaId, await Api.ClienteAsync(email), adminId, funil, etapa);
    }

    private static Dictionary<string, object?> EntradaFormulario(Ambiente a, string nome, string? mensagem, string? redireciona) => new()
    {
        ["nome"] = nome, ["titulo"] = nome, ["mensagemAgradecimento"] = mensagem, ["urlRedirecionamento"] = redireciona,
        ["funilId"] = a.Funil, ["etapaId"] = a.Etapa, ["responsavelId"] = a.AdminId, ["duplicados"] = "UsarExistente",
        ["campos"] = new object[] { new { chave = "Cliente.Nome", obrigatorio = true } },
    };

    private static Task<HttpResponseMessage> EnviarAsync(HttpClient anonimo, string token, string nomeCliente)
        => anonimo.PostAsJsonAsync($"/api/publico/formularios/{token}/enviar", new { valores = new Dictionary<string, object?> { ["Cliente.Nome"] = nomeCliente }, website = (string?)null });

    [Fact]
    public async Task Formulario_externo_valida_o_redirecionamento_e_devolve_agradecimento_e_endereco_no_envio()
    {
        var a = await NovoAmbienteAsync();

        // Só http e https: outros esquemas (ftp, javascript, data) são recusados.
        foreach (var invalido in new[] { "ftp://exemplo.com/obrigado", "www.exemplo.com/obrigado" })
        {
            var msg = await EsperarAsync(await a.Admin.PostAsync("/api/formularios-externos", Json(EntradaFormulario(a, Unico("Inválido"), "Obrigado", invalido))), HttpStatusCode.UnprocessableEntity);
            Assert.Contains("http", msg);
        }
        // "javascript:" é barrado antes, pela proteção contra conteúdo perigoso da API (400).
        await EsperarAsync(await a.Admin.PostAsync("/api/formularios-externos", Json(EntradaFormulario(a, Unico("Script"), "Obrigado", "javascript:alert(1)"))), HttpStatusCode.BadRequest);

        // Com mensagem e endereço: o envio devolve os dois e a página decide (o front redireciona).
        const string destino = "https://www.exemplo.com.br/obrigado";
        var comRedirecionamento = await CriarAsync(a.Admin, "/api/formularios-externos", EntradaFormulario(a, Unico("Com redirecionamento"), "Valeu! Ligamos em breve.", destino));
        Assert.Equal(destino, Prop(comRedirecionamento, "urlRedirecionamento").GetString());
        using var anonimo = Api.ClienteAnonimo();
        var resp = await EnviarAsync(anonimo, Prop(comRedirecionamento, "token").GetString()!, Unico("Cliente redireciona"));
        var corpo = await LerJsonAsync(resp);
        await EsperarAsync(resp, HttpStatusCode.OK);
        Assert.Equal("Valeu! Ligamos em breve.", Prop(corpo, "mensagem").GetString());
        Assert.Equal(destino, Prop(corpo, "urlRedirecionamento").GetString());

        // Sem mensagem e sem endereço: agradecimento padrão e nenhum redirecionamento.
        var simples = await CriarAsync(a.Admin, "/api/formularios-externos", EntradaFormulario(a, Unico("Simples"), null, null));
        var resp2 = await EnviarAsync(anonimo, Prop(simples, "token").GetString()!, Unico("Cliente simples"));
        var corpo2 = await LerJsonAsync(resp2);
        await EsperarAsync(resp2, HttpStatusCode.OK);
        Assert.Equal("Recebemos suas informações. Obrigado!", Prop(corpo2, "mensagem").GetString());
        Assert.Equal(JsonValueKind.Null, Prop(corpo2, "urlRedirecionamento").ValueKind);

        // Editar o formulário e tirar o endereço também vale no envio seguinte.
        var id = IdDe(simples);
        var edit = await a.Admin.PutAsync($"/api/formularios-externos/{id}", Json(EntradaFormulario(a, Unico("Simples editado"), "Texto novo", destino)));
        await EsperarAsync(edit, HttpStatusCode.OK);
        var resp3 = await EnviarAsync(anonimo, Prop(simples, "token").GetString()!, Unico("Cliente editado"));
        var corpo3 = await LerJsonAsync(resp3);
        Assert.Equal(destino, Prop(corpo3, "urlRedirecionamento").GetString());
        Assert.Equal("Texto novo", Prop(corpo3, "mensagem").GetString());
    }

    // ------------------------------------------------------------------ produtos, famílias e grupos

    private static async Task<long> NovoCadastroAsync(HttpClient http, string tipo, object corpo)
    {
        var resp = await http.PostAsync($"/odata/AdminCadastros/{tipo}", Json(corpo));
        await EsperarAsync(resp, HttpStatusCode.OK);
        return IdDe(await LerJsonAsync(resp));
    }

    private static async Task<List<JsonElement>> CadastroAsync(HttpClient http, string tipo, long id)
        => (await ListaAsync(http, $"/odata/AdminCadastros/{tipo}")).Where(x => Prop(x, "Id").GetInt64() == id).ToList();

    [Fact]
    public async Task Produto_familia_e_grupo_criam_editam_filtram_e_somem_ao_excluir()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var familia = await NovoCadastroAsync(admin, "familias-produto", new { nome = Unico("Família") });
        var grupo = await NovoCadastroAsync(admin, "grupos-produto", new { nome = Unico("Grupo"), familiaProdutoId = familia });
        var outroGrupo = await NovoCadastroAsync(admin, "grupos-produto", new { nome = Unico("Outro grupo"), familiaProdutoId = familia });
        Assert.Equal(familia, Prop(Assert.Single(await CadastroAsync(admin, "grupos-produto", grupo)), "FamiliaProdutoId").GetInt64());

        var produto = IdDe(await CriarAsync(admin, "/odata/Produtos", new
        {
            Nome = Unico("Caixa de aceite"), Codigo = Unico("ACE"), Preco = 199.9m, PrecoCusto = 80m, Unidade = "pacote",
            FamiliaProdutoId = familia, GrupoProdutoId = grupo, MoedaId = C.MoedaBrl,
        }));
        var lido = await LerJsonAsync(await admin.GetAsync($"/odata/Produtos({produto})"));
        Assert.Equal(199.9m, Prop(lido, "Preco").GetDecimal());
        Assert.Equal(80m, Prop(lido, "PrecoCusto").GetDecimal());
        Assert.Equal("pacote", Prop(lido, "Unidade").GetString());
        Assert.Equal((familia, grupo), (Prop(lido, "FamiliaProdutoId").GetInt64(), Prop(lido, "GrupoProdutoId").GetInt64()));

        // Edição: preço, unidade da lista e troca de grupo.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Produtos({produto})", new { Preco = 250.5m, Unidade = "h", GrupoProdutoId = outroGrupo }), HttpStatusCode.OK);
        lido = await LerJsonAsync(await admin.GetAsync($"/odata/Produtos({produto})"));
        Assert.Equal((250.5m, "h", outroGrupo), (Prop(lido, "Preco").GetDecimal(), Prop(lido, "Unidade").GetString(), Prop(lido, "GrupoProdutoId").GetInt64()));
        Assert.Empty(await ListaAsync(admin, $"/odata/Produtos?$filter=GrupoProdutoId eq {grupo}"));
        Assert.Single(await ListaAsync(admin, $"/odata/Produtos?$filter=GrupoProdutoId eq {outroGrupo}"));

        // O produto também lista famílias e grupos pelo cadastro dos produtos (usado no formulário do produto).
        Assert.Contains(await ListaAsync(admin, "/odata/Produtos@Grupos"), g => Prop(g, "Id").GetInt64() == grupo);
        Assert.Contains(await ListaAsync(admin, "/odata/Produtos@Familias"), f => Prop(f, "Id").GetInt64() == familia);

        // Renomear o grupo.
        await EsperarAsync(await PatchAsync(admin, $"/odata/AdminCadastros/grupos-produto/{outroGrupo}", new { nome = "Grupo renomeado" }), HttpStatusCode.OK);
        Assert.Equal("Grupo renomeado", Prop(Assert.Single(await CadastroAsync(admin, "grupos-produto", outroGrupo)), "Nome").GetString());

        // A família com grupos ativos não pode ser excluída.
        var recusa = await EsperarAsync(await admin.DeleteAsync($"/odata/AdminCadastros/familias-produto/{familia}"), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("grupos", recusa);

        // Outra empresa não enxerga o produto nem os grupos.
        using var adminB = await ComoAsync(Cenario.EmailAdminB);
        await EsperarAsync(await adminB.GetAsync($"/odata/Produtos({produto})"), HttpStatusCode.NotFound);
        Assert.Empty(await CadastroAsync(adminB, "grupos-produto", grupo));

        // Vendedor consulta, mas não cadastra, não edita e não exclui.
        using var ana = await ComoAsync(Cenario.EmailAna);
        Assert.Single(await ListaAsync(ana, $"/odata/Produtos?$filter=Id eq {produto}"));
        await EsperarAsync(await ana.PostAsync("/odata/AdminCadastros/familias-produto", Json(new { nome = "Proibida" })), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.PostAsync("/odata/AdminCadastros/grupos-produto", Json(new { nome = "Proibido" })), HttpStatusCode.Forbidden);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Produtos({produto})", new { Preco = 1m }), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.DeleteAsync($"/odata/Produtos({produto})"), HttpStatusCode.Forbidden);

        // Excluir: o produto, os grupos e, por último, a família saem das listas e das consultas diretas.
        await EsperarAsync(await admin.DeleteAsync($"/odata/Produtos({produto})"), HttpStatusCode.NoContent);
        await EsperarAsync(await admin.GetAsync($"/odata/Produtos({produto})"), HttpStatusCode.NotFound);
        Assert.Empty(await ListaAsync(admin, $"/odata/Produtos?$filter=Id eq {produto}"));
        await EsperarAsync(await admin.DeleteAsync($"/odata/Produtos({produto})"), HttpStatusCode.NotFound);
        await EsperarAsync(await admin.DeleteAsync($"/odata/AdminCadastros/grupos-produto/{grupo}"), HttpStatusCode.NoContent);
        await EsperarAsync(await admin.DeleteAsync($"/odata/AdminCadastros/grupos-produto/{outroGrupo}"), HttpStatusCode.NoContent);
        Assert.Empty(await CadastroAsync(admin, "grupos-produto", grupo));
        await EsperarAsync(await admin.DeleteAsync($"/odata/AdminCadastros/familias-produto/{familia}"), HttpStatusCode.NoContent);
        Assert.Empty(await CadastroAsync(admin, "familias-produto", familia));
    }
}
