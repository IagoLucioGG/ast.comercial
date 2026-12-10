using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Telas de configuração pela API: perfis e matriz de permissões, usuários, equipes,
/// campos personalizados (com fórmula e opções) e cadastros auxiliares.
/// Cada teste cria os próprios perfis/usuários para não mexer no cenário compartilhado.
/// </summary>
public class AdministracaoTests(ApiFixture api) : TesteApi(api)
{
    private async Task<long> PerfilVendedorAsync()
        => await Api.NoBancoAsync(C.EmpresaA, db => db.PerfisAcesso.Where(p => p.Padrao && p.Base == Domain.Entidades.PerfilUsuario.Vendedor).Select(p => p.Id).SingleAsync());

    private async Task<long> PerfilAdministradorAsync()
        => await Api.NoBancoAsync(C.EmpresaA, db => db.PerfisAcesso.Where(p => p.Administrador).Select(p => p.Id).SingleAsync());

    /// <summary>Perfil novo (cópia do Vendedor) e um usuário nele, criados pela API como o admin faria.</summary>
    private async Task<(long Perfil, long Usuario, string Email)> PerfilComUsuarioAsync(HttpClient admin)
    {
        var resp = await admin.PostAsJsonAsync("/api/permissoes/perfis", new { nome = Unico("Perfil"), descricao = "teste", copiarDeId = await PerfilVendedorAsync() });
        await EsperarAsync(resp, HttpStatusCode.OK);
        var perfil = IdDe(await LerJsonAsync(resp));

        var email = $"{Guid.NewGuid():N}@teste.local";
        var usuario = IdDe(await CriarAsync(admin, "/odata/Usuarios", new { Nome = "Usuário de teste", Email = email, Senha = ApiFixture.SenhaPadrao, PerfilAcessoId = perfil }));
        return (perfil, usuario, email);
    }

    private static object Linha(long perfil, string entidade, string escopo, string? escopoEditar = null, bool excluir = false)
        => new { perfilId = perfil, entidade, podeVer = true, podeCriar = true, podeEditar = true, podeExcluir = excluir, escopo, escopoEditar, escopoExcluir = escopoEditar };

    // ---- Perfis e matriz ----

    [Fact]
    public async Task Mudar_a_matriz_vale_na_hora_para_o_usuario()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (perfil, usuario, email) = await PerfilComUsuarioAsync(admin);
        var doCaio = await NovoNegocioAsync(C.Caio);
        using var novo = await Api.ClienteAsync(email);
        Assert.Empty(await IdsVisiveisAsync(novo, doCaio)); // cópia do Vendedor: só os próprios

        await EsperarAsync(await admin.PutAsJsonAsync("/api/permissoes", new { permissoes = new[] { Linha(perfil, "Negocio", "Todos", "Proprios") } }), HttpStatusCode.OK);

        Assert.Equal([doCaio], await IdsVisiveisAsync(novo, doCaio));
        await EsperarAsync(await PatchAsync(novo, $"/odata/Negocios({doCaio})", new { Titulo = "x" }), HttpStatusCode.Forbidden);
        _ = usuario;
    }

    [Fact]
    public async Task Tirar_o_ver_bloqueia_a_tela_inteira()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (perfil, _, email) = await PerfilComUsuarioAsync(admin);
        using var novo = await Api.ClienteAsync(email);
        await EsperarAsync(await novo.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);

        var sem = new { perfilId = perfil, entidade = "Cliente", podeVer = false, podeCriar = false, podeEditar = false, podeExcluir = false, escopo = "Todos" };
        await EsperarAsync(await admin.PutAsJsonAsync("/api/permissoes", new { permissoes = new[] { sem } }), HttpStatusCode.OK);

        var corpo = await EsperarAsync(await novo.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.Forbidden);
        Assert.Contains("Sem permissão para ver", corpo);
    }

    [Fact]
    public async Task Escopo_de_edicao_maior_que_o_de_ver_e_recusado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (perfil, _, _) = await PerfilComUsuarioAsync(admin);

        await EsperarAsync(await admin.PutAsJsonAsync("/api/permissoes", new { permissoes = new[] { Linha(perfil, "Negocio", "Proprios", "Todos") } }), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Perfil_administrador_nao_pode_ser_restringido_nem_excluido()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var perfilAdmin = await PerfilAdministradorAsync();

        await EsperarAsync(await admin.PutAsJsonAsync("/api/permissoes", new { permissoes = new[] { Linha(perfilAdmin, "Negocio", "Proprios") } }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.DeleteAsync($"/api/permissoes/perfis/{perfilAdmin}"), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Excluir_perfil_com_usuarios_exige_transferir()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (perfil, usuario, _) = await PerfilComUsuarioAsync(admin);
        var destino = await PerfilVendedorAsync();

        await EsperarAsync(await admin.DeleteAsync($"/api/permissoes/perfis/{perfil}"), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.DeleteAsync($"/api/permissoes/perfis/{perfil}?transferirPara={destino}"), HttpStatusCode.NoContent);

        var u = await Api.NoBancoAsync(C.EmpresaA, db => db.Usuarios.AsNoTracking().SingleAsync(x => x.Id == usuario));
        Assert.Equal(destino, u.PerfilAcessoId);
    }

    [Fact]
    public async Task Perfil_com_nome_repetido_e_recusado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var nome = Unico("Repetido");
        await EsperarAsync(await admin.PostAsJsonAsync("/api/permissoes/perfis", new { nome }), HttpStatusCode.OK);
        await EsperarAsync(await admin.PostAsJsonAsync("/api/permissoes/perfis", new { nome }), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Vendedor_nao_gerencia_perfis_mas_le_as_proprias_permissoes()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);

        await EsperarAsync(await ana.GetAsync("/api/permissoes/perfis"), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.PostAsJsonAsync("/api/permissoes/perfis", new { nome = "Golpe" }), HttpStatusCode.Forbidden);

        var minhas = await ana.GetAsync("/api/permissoes/minhas");
        await EsperarAsync(minhas, HttpStatusCode.OK);
        Assert.Contains("Negocio", await minhas.Content.ReadAsStringAsync());
    }

    // ---- Usuários ----

    [Theory]
    [InlineData("curta1", "senha")]
    [InlineData("", "nome")]
    public async Task Usuario_invalido_e_recusado(string senha, string caso)
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var nome = caso == "nome" ? "" : "Fulano";
        await EsperarAsync(await admin.PostAsync("/odata/Usuarios", Json(new { Nome = nome, Email = $"{Guid.NewGuid():N}@teste.local", Senha = senha == "" ? ApiFixture.SenhaPadrao : senha })),
            HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Email_invalido_ou_repetido_e_recusado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await EsperarAsync(await admin.PostAsync("/odata/Usuarios", Json(new { Nome = "X", Email = "sem-arroba", Senha = ApiFixture.SenhaPadrao })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsync("/odata/Usuarios", Json(new { Nome = "X", Email = Cenario.EmailAna, Senha = ApiFixture.SenhaPadrao })), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Senha_nunca_volta_na_api()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var texto = await (await admin.GetAsync($"/odata/Usuarios({C.Ana})")).Content.ReadAsStringAsync();
        var todos = await (await admin.GetAsync("/odata/Usuarios@Todos")).Content.ReadAsStringAsync();

        Assert.DoesNotContain("SenhaHash", texto);
        Assert.DoesNotContain("$2", texto); // prefixo do hash BCrypt
        Assert.DoesNotContain("senhaHash", todos, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Usuario_desativado_perde_o_acesso_na_hora()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (_, usuario, email) = await PerfilComUsuarioAsync(admin);
        using var novo = await Api.ClienteAsync(email);
        await EsperarAsync(await novo.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);

        await EsperarAsync(await admin.DeleteAsync($"/odata/Usuarios({usuario})"), HttpStatusCode.NoContent);

        await EsperarAsync(await novo.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.Unauthorized);
        using var anonimo = Api.ClienteAnonimo();
        await EsperarAsync(await anonimo.PostAsJsonAsync("/api/autenticacao/login", new { email, senha = ApiFixture.SenhaPadrao }), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Ultimo_administrador_nao_pode_ser_removido()
    {
        using var adminB = await ComoAsync(Cenario.EmailAdminB);
        var id = await Api.NoBancoAsync(C.EmpresaB, db => db.Usuarios.Where(u => u.Email == Cenario.EmailAdminB).Select(u => u.Id).SingleAsync());

        await EsperarAsync(await adminB.DeleteAsync($"/odata/Usuarios({id})"), HttpStatusCode.UnprocessableEntity);
        Assert.True(await Api.NoBancoAsync(C.EmpresaB, db => db.Usuarios.AnyAsync(u => u.Id == id && u.Ativo)));
    }

    [Fact]
    public async Task Troca_de_senha_exige_a_senha_atual()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (_, usuario, email) = await PerfilComUsuarioAsync(admin);
        using var novo = await Api.ClienteAsync(email);

        await EsperarAsync(await novo.PostAsync($"/odata/Usuarios({usuario})/AlterarSenha", Json(new { SenhaAtual = "errada", NovaSenha = "NovaSenha@2026" })), HttpStatusCode.BadRequest);
        await EsperarAsync(await novo.PostAsync($"/odata/Usuarios({usuario})/AlterarSenha", Json(new { SenhaAtual = ApiFixture.SenhaPadrao, NovaSenha = "NovaSenha@2026" })), HttpStatusCode.NoContent);

        using var anonimo = Api.ClienteAnonimo();
        await EsperarAsync(await anonimo.PostAsJsonAsync("/api/autenticacao/login", new { email, senha = "NovaSenha@2026" }), HttpStatusCode.OK);
    }

    // ---- Equipes ----

    [Fact]
    public async Task Equipe_com_nome_repetido_e_recusada()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var nome = Unico("Equipe");
        await CriarAsync(admin, "/odata/Equipes", new { Nome = nome });
        await EsperarAsync(await admin.PostAsync("/odata/Equipes", Json(new { Nome = nome })), HttpStatusCode.UnprocessableEntity);
    }

    // ---- Campos personalizados ----

    [Fact]
    public async Task Campo_novo_ganha_chave_legivel_e_vira_variavel_de_formula()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var nome = "Pontuação " + Guid.NewGuid().ToString("N")[..4];

        var json = await CriarAsync(admin, "/odata/Campos", new { Nome = nome, Tipo = "Numero", EntidadeAlvo = "Negocio" });

        Assert.StartsWith("Negocio_Pontuacao", json.GetProperty("Chave").GetString());
        var esquema = await (await admin.GetAsync("/odata/Campos@Esquema(Negocio)")).Content.ReadAsStringAsync();
        Assert.Contains(json.GetProperty("Chave").GetString()!, esquema);
    }

    [Fact]
    public async Task Formula_nova_calcula_os_registros_que_ja_existem()
    {
        var existente = await NovoNegocioAsync(C.Ana, valor: 300m);
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        var campo = IdDe(await CriarAsync(admin, "/odata/Campos", new
        {
            Nome = Unico("Dobro"), Tipo = "Decimal", EntidadeAlvo = "Negocio", Formula = "$registro.Valor * 2",
        }));

        var valores = await LerJsonAsync(await admin.GetAsync($"/api/valores-campo/negocio/{existente}"));
        Assert.Equal(600m, valores.GetProperty(campo.ToString()).GetDecimal());

        // Mudar a fórmula recalcula de novo; remover ("") deixa de calcular.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Campos({campo})", new { Formula = "$registro.Valor * 3" }), HttpStatusCode.OK);
        valores = await LerJsonAsync(await admin.GetAsync($"/api/valores-campo/negocio/{existente}"));
        Assert.Equal(900m, valores.GetProperty(campo.ToString()).GetDecimal());
    }

    [Theory]
    [InlineData("Decimal", "$registro.Valor * ", "sintaxe")]
    [InlineData("Lista", "1", "lista")]
    public async Task Formula_invalida_ou_em_tipo_sem_calculo_da_422(string tipo, string formula, string caso)
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var corpo = await EsperarAsync(await admin.PostAsync("/odata/Campos", Json(new { Nome = Unico(caso), Tipo = tipo, EntidadeAlvo = "Negocio", Formula = formula })),
            HttpStatusCode.UnprocessableEntity);
        Assert.Contains(caso == "lista" ? "não aceita fórmula" : "Fórmula de cálculo", corpo);
    }

    [Fact]
    public async Task Opcoes_de_lista_sao_criadas_e_editadas()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var campo = IdDe(await CriarAsync(admin, "/odata/Campos", new { Nome = Unico("Segmento"), Tipo = "Lista", EntidadeAlvo = "Cliente" }));

        var opcao = await CriarAsync(admin, "/odata/Campos@Opcoes", new { CampoId = campo, Rotulo = "Varejo", Valor = "varejo", Ordem = 1 });
        await EsperarAsync(await PatchAsync(admin, $"/odata/Campos@Opcoes({IdDe(opcao)})", new { Rotulo = "Varejo alimentar" }), HttpStatusCode.OK);

        var opcoes = await ListaAsync(admin, $"/odata/Campos@Opcoes?$filter=CampoId eq {campo}");
        Assert.Equal("Varejo alimentar", Prop(Assert.Single(opcoes), "Rotulo").GetString());
    }

    [Fact]
    public async Task Vendedor_nao_cria_campo()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.PostAsync("/odata/Campos", Json(new { Nome = "Meu campo", Tipo = "Texto", EntidadeAlvo = "Negocio" })), HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("$registro.Valor * 2", 2000)]
    [InlineData("$registro.ResponsavelId == 0 ? 1 : 2", 2)] // "onsavelId ==" não pode ser confundido com evento HTML
    public async Task Testar_formula_num_registro_real(string formula, double esperado)
    {
        var negocio = await NovoNegocioAsync(C.AdminA, valor: 1000m);
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        var resp = await admin.PostAsJsonAsync("/api/formulas/testar", new { entidade = "Negocio", formula, registroId = negocio, tipoCampo = "Decimal" });
        await EsperarAsync(resp, HttpStatusCode.OK);
        var json = await LerJsonAsync(resp);

        Assert.True(json.GetProperty("sucesso").GetBoolean(), json.ToString());
        Assert.Equal((decimal)esperado, json.GetProperty("valor").GetDecimal());
    }

    // ---- Cadastros auxiliares ----

    [Fact]
    public async Task Motivo_de_perda_cadastrado_editado_e_arquivado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var nome = Unico("Sem orçamento");

        var resp = await admin.PostAsJsonAsync("/odata/AdminCadastros/motivos-perda", new { nome, ordem = 5 });
        await EsperarAsync(resp, HttpStatusCode.OK);
        var id = IdDe(await LerJsonAsync(resp));

        await EsperarAsync(await admin.PatchAsJsonAsync($"/odata/AdminCadastros/motivos-perda/{id}", new { nome = nome + " (editado)" }), HttpStatusCode.OK);
        var lista = await ListaAsync(admin, "/odata/AdminCadastros/motivos-perda");
        Assert.Contains(lista, m => m.GetProperty("nome").GetString() == nome + " (editado)");

        await EsperarAsync(await admin.DeleteAsync($"/odata/AdminCadastros/motivos-perda/{id}"), HttpStatusCode.NoContent);
        lista = await ListaAsync(admin, "/odata/AdminCadastros/motivos-perda");
        Assert.DoesNotContain(lista, m => m.GetProperty("id").GetInt64() == id);
    }

    [Fact]
    public async Task Cadastro_desconhecido_ou_cor_invalida_e_recusado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await EsperarAsync(await admin.GetAsync("/odata/AdminCadastros/nao-existe"), HttpStatusCode.NotFound);
        await EsperarAsync(await admin.PostAsJsonAsync("/odata/AdminCadastros/status-cliente", new { nome = "Quente", cor = "vermelho" }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsJsonAsync("/odata/AdminCadastros/origens", new { nome = "  " }), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Status_de_negocio_padrao_e_unico()
    {
        using var adminB = await ComoAsync(Cenario.EmailAdminB);
        var resp = await adminB.PostAsJsonAsync("/odata/AdminCadastros/status-negocio", new { nome = Unico("Em análise"), tipoBase = "Aberto", padrao = true, cor = "#123456" });
        await EsperarAsync(resp, HttpStatusCode.OK);

        var padroes = (await ListaAsync(adminB, "/odata/AdminCadastros/status-negocio")).Count(s => s.GetProperty("padrao").GetBoolean());
        Assert.Equal(1, padroes);
    }

    [Fact]
    public async Task Vendedor_nao_mexe_em_cadastros_auxiliares()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.PostAsJsonAsync("/odata/AdminCadastros/origens", new { nome = "Indicação da Ana" }), HttpStatusCode.Forbidden);
    }
}
