using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Testes do roteiro de aceite de Segurança e Administração (docs/aceite/05-seguranca-administracao.md, cenários ADM-xx):
/// o que os outros arquivos de teste não cobriam: renovação do token e sessão vencida, redefinição de senha que encerra
/// sessões, renomear perfil, equipes (responsável, membros, saída do escopo), usuário de integração, auditoria sem segredos,
/// dados da empresa, áreas só do administrador e o Ast (não configurado, configuração, desligado).
/// </summary>
public class AceiteAdministracaoTests(ApiFixture api) : TesteApi(api)
{
    // ------------------------------------------------------------------ apoio

    private async Task<long> PerfilVendedorAsync()
        => await Api.NoBancoAsync(C.EmpresaA, db => db.PerfisAcesso.Where(p => p.Padrao && p.Base == PerfilUsuario.Vendedor).Select(p => p.Id).SingleAsync());

    private async Task<(long Perfil, long Usuario, string Email)> PerfilComUsuarioAsync(HttpClient admin, long? perfilExistente = null)
    {
        var perfil = perfilExistente ?? await NovoPerfilAsync(admin);
        var email = $"{Guid.NewGuid():N}@aceite.local";
        var usuario = IdDe(await CriarAsync(admin, "/odata/Usuarios", new { Nome = "Usuário de aceite", Email = email, Senha = ApiFixture.SenhaPadrao, PerfilAcessoId = perfil }));
        return (perfil, usuario, email);
    }

    private async Task<long> NovoPerfilAsync(HttpClient admin)
    {
        var resp = await admin.PostAsJsonAsync("/api/permissoes/perfis", new { nome = Unico("Perfil aceite"), descricao = "teste", copiarDeId = await PerfilVendedorAsync() });
        await EsperarAsync(resp, HttpStatusCode.OK);
        return IdDe(await LerJsonAsync(resp));
    }

    private async Task<(string Token, string Refresh)> LoginAsync(string email, string senha)
    {
        using var http = Api.ClienteAnonimo();
        var resp = await http.PostAsJsonAsync("/api/autenticacao/login", new { email, senha });
        await EsperarAsync(resp, HttpStatusCode.OK);
        var json = await LerJsonAsync(resp);
        return (Prop(json, "token").GetString()!, Prop(json, "refreshToken").GetString()!);
    }

    private async Task<HttpResponseMessage> RenovarAsync(string refresh)
    {
        using var http = Api.ClienteAnonimo();
        return await http.PostAsJsonAsync("/api/autenticacao/refresh", new { refreshToken = refresh });
    }

    private HttpClient ComToken(string token)
    {
        var http = Api.ClienteAnonimo();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    // ------------------------------------------------------------------ login e sessão

    [Fact]
    public async Task Login_sem_email_ou_sem_senha_da_400_e_usuario_desconhecido_recebe_a_mesma_mensagem_da_senha_errada()
    {
        using var http = Api.ClienteAnonimo();
        await EsperarAsync(await http.PostAsJsonAsync("/api/autenticacao/login", new { email = "", senha = "x" }), HttpStatusCode.BadRequest);
        await EsperarAsync(await http.PostAsJsonAsync("/api/autenticacao/login", new { email = Cenario.EmailAna, senha = "" }), HttpStatusCode.BadRequest);

        var senhaErrada = await EsperarAsync(await http.PostAsJsonAsync("/api/autenticacao/login", new { email = Cenario.EmailAna, senha = "errada" }), HttpStatusCode.Unauthorized);
        var desconhecido = await EsperarAsync(await http.PostAsJsonAsync("/api/autenticacao/login", new { email = $"{Guid.NewGuid():N}@nao.existe", senha = "errada" }), HttpStatusCode.Unauthorized);
        Assert.Equal("Credenciais inválidas.", senhaErrada);
        Assert.Equal(senhaErrada, desconhecido); // não revela se o e-mail existe
    }

    [Fact]
    public async Task Renovar_o_token_troca_o_refresh_e_o_refresh_antigo_deixa_de_valer()
    {
        var sessao = await LoginAsync(Cenario.EmailAna, ApiFixture.SenhaPadrao);

        var primeira = await RenovarAsync(sessao.Refresh);
        await EsperarAsync(primeira, HttpStatusCode.OK);
        var json = await LerJsonAsync(primeira);
        var novoToken = Prop(json, "token").GetString()!;
        var novoRefresh = Prop(json, "refreshToken").GetString()!;
        Assert.NotEqual(sessao.Refresh, novoRefresh);

        // O token novo abre a API; o refresh antigo foi consumido.
        using (var http = ComToken(novoToken))
            await EsperarAsync(await http.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);
        await EsperarAsync(await RenovarAsync(sessao.Refresh), HttpStatusCode.Unauthorized);
        await EsperarAsync(await RenovarAsync(novoRefresh), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Refresh_vencido_desconhecido_ou_vazio_e_recusado()
    {
        var sessao = await LoginAsync(Cenario.EmailAna, ApiFixture.SenhaPadrao);
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var t = await db.TokensAcesso.IgnoreQueryFilters().SingleAsync(x => x.RefreshToken == sessao.Refresh);
            t.RefreshExpiraEm = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        });

        await EsperarAsync(await RenovarAsync(sessao.Refresh), HttpStatusCode.Unauthorized);
        await EsperarAsync(await RenovarAsync("refresh-que-nunca-existiu"), HttpStatusCode.Unauthorized);
        await EsperarAsync(await RenovarAsync(""), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Token_de_acesso_vencido_e_recusado_com_401()
    {
        var sessao = await LoginAsync(Cenario.EmailAna, ApiFixture.SenhaPadrao);
        var chave = await Api.NoEscopoAsync(sp => Task.FromResult(sp.GetRequiredService<IConfiguration>()["Jwt:Chave"]!));
        var original = new JwtSecurityTokenHandler().ReadJwtToken(sessao.Token);
        var vencido = new JwtSecurityToken(
            issuer: original.Issuer, audience: original.Audiences.First(), claims: original.Claims,
            notBefore: DateTime.UtcNow.AddHours(-3), expires: DateTime.UtcNow.AddHours(-2),
            signingCredentials: new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(chave)), SecurityAlgorithms.HmacSha256));
        var textoVencido = new JwtSecurityTokenHandler().WriteToken(vencido);

        using (var http = ComToken(textoVencido))
            await EsperarAsync(await http.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.Unauthorized);
        // O mesmo token com a data certa passa: o que barrou foi a validade.
        using (var http = ComToken(sessao.Token))
            await EsperarAsync(await http.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);
        // E o refresh da sessão continua pedindo um token novo.
        await EsperarAsync(await RenovarAsync(sessao.Refresh), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Admin_redefine_a_senha_e_o_refresh_das_sessoes_abertas_deixa_de_valer()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (_, usuario, email) = await PerfilComUsuarioAsync(admin);
        var sessao = await LoginAsync(email, ApiFixture.SenhaPadrao);
        using (var http = ComToken(sessao.Token))
            await EsperarAsync(await http.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);

        await EsperarAsync(await admin.PostAsync($"/odata/Usuarios({usuario})/RedefinirSenha", Json(new { NovaSenha = "Redefinida@2026" })), HttpStatusCode.NoContent);

        // A sessão não se renova mais (o token de acesso já emitido vale até vencer, no máximo 60 min), e a senha antiga não entra.
        await EsperarAsync(await RenovarAsync(sessao.Refresh), HttpStatusCode.Unauthorized);
        using var anonimo = Api.ClienteAnonimo();
        await EsperarAsync(await anonimo.PostAsJsonAsync("/api/autenticacao/login", new { email, senha = ApiFixture.SenhaPadrao }), HttpStatusCode.Unauthorized);
        await EsperarAsync(await anonimo.PostAsJsonAsync("/api/autenticacao/login", new { email, senha = "Redefinida@2026" }), HttpStatusCode.OK);
    }

    // ------------------------------------------------------------------ perfis

    [Fact]
    public async Task Renomear_perfil_muda_nome_e_descricao_e_o_nome_continua_unico()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var perfil = await NovoPerfilAsync(admin);
        var outro = await NovoPerfilAsync(admin);
        var novoNome = Unico("Renomeado");

        var resp = await admin.PutAsJsonAsync($"/api/permissoes/perfis/{perfil}", new { nome = novoNome, descricao = "Nova descrição" });
        await EsperarAsync(resp, HttpStatusCode.OK);
        var json = await LerJsonAsync(resp);
        Assert.Equal(novoNome, Prop(json, "nome").GetString());
        Assert.Equal("Nova descrição", Prop(json, "descricao").GetString());

        var nomeDoOutro = (await LerJsonAsync(await admin.GetAsync("/api/permissoes/perfis"))).EnumerateArray()
            .First(p => Prop(p, "id").GetInt64() == outro);
        await EsperarAsync(await admin.PutAsJsonAsync($"/api/permissoes/perfis/{perfil}", new { nome = Prop(nomeDoOutro, "nome").GetString() }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PutAsJsonAsync($"/api/permissoes/perfis/{perfil}", new { nome = "   " }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PutAsJsonAsync("/api/permissoes/perfis/999999999", new { nome = Unico("Fantasma") }), HttpStatusCode.NotFound);

        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.PutAsJsonAsync($"/api/permissoes/perfis/{perfil}", new { nome = "Golpe" }), HttpStatusCode.Forbidden);
    }

    // ------------------------------------------------------------------ equipes

    [Fact]
    public async Task Equipe_tem_responsavel_e_membros_e_cada_regra_do_vinculo_e_aplicada()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var equipe = IdDe(await CriarAsync(admin, "/odata/Equipes", new { Nome = Unico("Equipe aceite") }));
        var (_, lider, _) = await PerfilComUsuarioAsync(admin);
        var (_, membro, _) = await PerfilComUsuarioAsync(admin);

        var vinculoLider = IdDe(await CriarAsync(admin, "/odata/Equipes@Membros", new { EquipeId = equipe, UsuarioId = lider, Papel = "Lider" }));
        var vinculoMembro = IdDe(await CriarAsync(admin, "/odata/Equipes@Membros", new { EquipeId = equipe, UsuarioId = membro, Papel = "Membro" }));

        // Já faz parte, papel inexistente e usuário de integração são recusados.
        Assert.Contains("já faz parte", await EsperarAsync(await admin.PostAsync("/odata/Equipes@Membros", Json(new { EquipeId = equipe, UsuarioId = lider, Papel = "Membro" })), HttpStatusCode.UnprocessableEntity));
        await EsperarAsync(await admin.PostAsync("/odata/Equipes@Membros", Json(new { EquipeId = equipe, UsuarioId = membro, Papel = "Chefe" })), HttpStatusCode.UnprocessableEntity);
        var integracao = IdDe(await CriarAsync(admin, "/odata/Usuarios", new { Nome = Unico("Integração equipe"), Email = $"{Guid.NewGuid():N}@integ.aceite.local", Tipo = "Integracao" }));
        Assert.Contains("integração", await EsperarAsync(await admin.PostAsync("/odata/Equipes@Membros", Json(new { EquipeId = equipe, UsuarioId = integracao, Papel = "Membro" })), HttpStatusCode.UnprocessableEntity));

        // Trocar o papel.
        var troca = await admin.PatchAsync($"/odata/Equipes@Membros({vinculoMembro})", Json(new { EquipeId = equipe, UsuarioId = membro, Papel = "Lider" }));
        await EsperarAsync(troca, HttpStatusCode.OK);
        Assert.Equal("Lider", Prop(await LerJsonAsync(troca), "papel").GetString());

        // Excluir a equipe desfaz os vínculos, mas os usuários continuam ativos.
        await EsperarAsync(await admin.DeleteAsync($"/odata/Equipes({equipe})"), HttpStatusCode.NoContent);
        var vinculos = await Api.NoBancoAsync(C.EmpresaA, db => db.MembrosEquipe.IgnoreQueryFilters().AsNoTracking().Where(m => m.EquipeId == equipe).ToListAsync());
        Assert.Equal(2, vinculos.Count);
        Assert.All(vinculos, m => Assert.False(m.Ativo));
        var usuarios = await Api.NoBancoAsync(C.EmpresaA, db => db.Usuarios.AsNoTracking().Where(u => u.Id == lider || u.Id == membro).Select(u => u.Ativo).ToListAsync());
        Assert.All(usuarios, ativo => Assert.True(ativo));
        _ = vinculoLider;
    }

    [Fact]
    public async Task Sair_da_equipe_tira_do_escopo_da_equipe_e_entrar_devolve()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var perfil = await NovoPerfilAsync(admin);
        // Escopo "Da equipe" para ver e editar negócios.
        var linha = new { perfilId = perfil, entidade = "Negocio", podeVer = true, podeCriar = true, podeEditar = true, podeExcluir = false, escopo = "Equipe", escopoEditar = "Equipe", escopoExcluir = "Equipe" };
        await EsperarAsync(await admin.PutAsJsonAsync("/api/permissoes", new { permissoes = new[] { linha } }), HttpStatusCode.OK);
        var (_, ana, emailAna) = await PerfilComUsuarioAsync(admin, perfil);
        var (_, bia, _) = await PerfilComUsuarioAsync(admin, perfil);
        var equipe = IdDe(await CriarAsync(admin, "/odata/Equipes", new { Nome = Unico("Equipe escopo") }));
        var vinculoAna = IdDe(await CriarAsync(admin, "/odata/Equipes@Membros", new { EquipeId = equipe, UsuarioId = ana, Papel = "Membro" }));
        await CriarAsync(admin, "/odata/Equipes@Membros", new { EquipeId = equipe, UsuarioId = bia, Papel = "Membro" });
        var negocioDaBia = await NovoNegocioAsync(bia);
        using var comoAna = await Api.ClienteAsync(emailAna);

        Assert.Equal([negocioDaBia], await IdsVisiveisAsync(comoAna, negocioDaBia));

        await EsperarAsync(await admin.DeleteAsync($"/odata/Equipes@Membros({vinculoAna})"), HttpStatusCode.NoContent);
        Assert.Empty(await IdsVisiveisAsync(comoAna, negocioDaBia));

        await CriarAsync(admin, "/odata/Equipes@Membros", new { EquipeId = equipe, UsuarioId = ana, Papel = "Membro" });
        Assert.Equal([negocioDaBia], await IdsVisiveisAsync(comoAna, negocioDaBia));
    }

    // ------------------------------------------------------------------ usuário de integração

    [Fact]
    public async Task Usuario_de_integracao_entra_pela_chave_e_regenerar_invalida_a_anterior()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var criado = await CriarAsync(admin, "/odata/Usuarios", new { Nome = Unico("Integração ERP"), Email = $"{Guid.NewGuid():N}@integ.aceite.local", Tipo = "Integracao", DescricaoIntegracao = "ERP" });
        var id = IdDe(criado);
        Assert.DoesNotContain("TokenIntegracao", criado.ToString(), StringComparison.OrdinalIgnoreCase); // a chave só sai ao gerar
        Assert.DoesNotContain("SenhaHash", criado.ToString(), StringComparison.OrdinalIgnoreCase);

        var primeira = Prop(await LerJsonAsync(await admin.PostAsync($"/odata/Usuarios({id})/RegenerarToken", null)), "tokenIntegracao").GetString()!;
        using (var http = Api.ClienteAnonimo())
        {
            http.DefaultRequestHeaders.Add("X-Api-Key", primeira);
            await EsperarAsync(await http.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);
        }

        var segunda = Prop(await LerJsonAsync(await admin.PostAsync($"/odata/Usuarios({id})/RegenerarToken", null)), "tokenIntegracao").GetString()!;
        Assert.NotEqual(primeira, segunda);
        using (var http = Api.ClienteAnonimo())
        {
            http.DefaultRequestHeaders.Add("X-Api-Key", primeira);
            await EsperarAsync(await http.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.Unauthorized);
        }

        // Inativado, a chave nova também para de valer; reativado, volta.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Usuarios({id})", new { Ativo = false }), HttpStatusCode.OK);
        using (var http = Api.ClienteAnonimo())
        {
            http.DefaultRequestHeaders.Add("X-Api-Key", segunda);
            await EsperarAsync(await http.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.Unauthorized);
        }
        await EsperarAsync(await PatchAsync(admin, $"/odata/Usuarios({id})", new { Ativo = true }), HttpStatusCode.OK);
        using (var http = Api.ClienteAnonimo())
        {
            http.DefaultRequestHeaders.Add("X-Api-Key", segunda);
            await EsperarAsync(await http.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);
        }

        // Usuário comum não tem token para regenerar; vendedor não regenera o de ninguém.
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.PostAsync($"/odata/Usuarios({id})/RegenerarToken", null), HttpStatusCode.Forbidden);
        Assert.NotEqual(HttpStatusCode.OK, (await admin.PostAsync($"/odata/Usuarios({C.Ana})/RegenerarToken", null)).StatusCode);
    }

    // ------------------------------------------------------------------ auditoria

    [Fact]
    public async Task Auditoria_guarda_quem_alterou_o_que_nunca_guarda_senha_e_nao_atravessa_empresas()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var nome = Unico("Auditado");
        var email = $"{Guid.NewGuid():N}@aceite.local";
        var id = IdDe(await CriarAsync(admin, "/odata/Usuarios", new { Nome = nome, Email = email, Senha = "Segredo@2026!x" }));
        await EsperarAsync(await admin.PostAsync($"/odata/Usuarios({id})/RedefinirSenha", Json(new { NovaSenha = "OutroSegredo@2026!" })), HttpStatusCode.NoContent);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Usuarios({id})", new { Nome = nome + " editado" }), HttpStatusCode.OK);

        var registros = await ListaAsync(admin, $"/odata/RegistrosAlteracao?$filter=EntidadeAlvo eq 'Usuario' and RegistroId eq {id}&$orderby=Id");
        Assert.True(registros.Count >= 2, $"esperava criação e edição, vieram {registros.Count}");
        Assert.All(registros, r => Assert.False(string.IsNullOrWhiteSpace(Prop(r, "UsuarioNome").GetString())));
        var tudo = string.Join("\n", registros.Select(r => r.ToString()));
        Assert.Contains("editado", tudo);
        foreach (var segredo in new[] { "SenhaHash", "Segredo@2026", "OutroSegredo", "$2a$", "$2b$" })
            Assert.DoesNotContain(segredo, tudo);

        // Outra empresa não enxerga esse histórico.
        using var adminB = await ComoAsync(Cenario.EmailAdminB);
        Assert.Empty(await ListaAsync(adminB, $"/odata/RegistrosAlteracao?$filter=EntidadeAlvo eq 'Usuario' and RegistroId eq {id}"));
    }

    // ------------------------------------------------------------------ áreas só do administrador

    [Theory]
    [InlineData("GET", "/api/permissoes/perfis")]
    [InlineData("GET", "/api/permissoes/modulos")]
    [InlineData("GET", "/api/suporte/liberacoes")]
    [InlineData("GET", "/api/suporte/politica")]
    [InlineData("GET", "/api/emails-enviados")]
    [InlineData("GET", "/api/emails-enviados/configuracao")]
    [InlineData("PUT", "/api/aparencia")]
    [InlineData("GET", "/api/ast/configuracao")]
    [InlineData("PUT", "/api/ast/configuracao")]
    [InlineData("POST", "/odata/Usuarios")]
    [InlineData("POST", "/odata/Equipes")]
    public async Task Vendedor_e_recusado_nas_areas_de_administracao(string metodo, string caminho)
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        var req = new HttpRequestMessage(new HttpMethod(metodo), caminho);
        if (metodo != "GET") req.Content = Json(new { });
        var resp = await ana.SendAsync(req);
        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
    }

    // ------------------------------------------------------------------ dados da empresa

    private async Task<(long EmpresaId, HttpClient Admin)> NovaEmpresaAsync()
    {
        var email = $"admin-{Guid.NewGuid():N}@aceite.teste";
        var empresaId = await Api.NoBancoAsync(0, async db =>
        {
            var empresa = new Empresa { Nome = Unico("Empresa aceite"), Ativo = true };
            db.Empresas.Add(empresa);
            await db.SaveChangesAsync();
            db.EmpresaIdAtual = empresa.Id;
            db.Usuarios.Add(new Usuario
            {
                EmpresaId = empresa.Id, Nome = "Admin aceite", Email = email, SenhaHash = BCrypt.Net.BCrypt.HashPassword(ApiFixture.SenhaPadrao),
                Tipo = TipoUsuario.Normal, Perfil = PerfilUsuario.Administrador, EmailConfirmado = true, Ativo = true,
            });
            await db.SaveChangesAsync();
            await SeedDados.CriarDadosPadraoEmpresaAsync(db, empresa.Id);
            await SeedPermissoes.SeedAsync(db, empresa.Id);
            return empresa.Id;
        });
        return (empresaId, await Api.ClienteAsync(email));
    }

    [Fact]
    public async Task Dados_da_empresa_validam_e_gravam_e_so_o_administrador_altera()
    {
        var (empresa, admin) = await NovaEmpresaAsync();
        using var adminDescartavel = admin;
        var url = $"/odata/Empresas({empresa})";

        Assert.Contains("nome da empresa", await EsperarAsync(await PatchAsync(admin, url, new { Nome = "  " }), HttpStatusCode.UnprocessableEntity), StringComparison.OrdinalIgnoreCase);
        await EsperarAsync(await PatchAsync(admin, url, new { Email = "sem-arroba" }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await PatchAsync(admin, url, new { LogoUrl = "ftp://servidor/logo.png" }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await PatchAsync(admin, url, new { Nome = new string('x', 201) }), HttpStatusCode.UnprocessableEntity);

        await EsperarAsync(await PatchAsync(admin, url, new { Nome = "Empresa Aceite Ltda", RazaoSocial = "Aceite Comércio Ltda", Cidade = "Curitiba", Estado = "PR", Email = "contato@aceite.com.br", LogoUrl = "https://aceite.com.br/logo.png" }), HttpStatusCode.OK);
        var salvo = await LerJsonAsync(await admin.GetAsync(url));
        Assert.Equal("Empresa Aceite Ltda", Prop(salvo, "Nome").GetString());
        Assert.Equal("Curitiba", Prop(salvo, "Cidade").GetString());
        Assert.Equal("https://aceite.com.br/logo.png", Prop(salvo, "LogoUrl").GetString());

        // O vendedor da empresa A não altera nem a própria empresa.
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Empresas({C.EmpresaA})", new { Nome = "Golpe" }), HttpStatusCode.Forbidden);
        // E o administrador de uma empresa não mexe na outra.
        Assert.NotEqual(HttpStatusCode.OK, (await PatchAsync(admin, $"/odata/Empresas({C.EmpresaA})", new { Nome = "Invasão" })).StatusCode);
        Assert.NotEqual("Invasão", await Api.NoBancoAsync(C.EmpresaA, async db => (await db.Empresas.IgnoreQueryFilters().AsNoTracking().SingleAsync(e => e.Id == C.EmpresaA)).Nome));
    }

    // ------------------------------------------------------------------ Ast

    [Fact]
    public async Task Ast_nasce_nao_configurado_e_a_configuracao_e_so_do_administrador()
    {
        var (empresa, admin) = await NovaEmpresaAsync();
        using var adminDescartavel = admin;
        var (_, _, emailVendedor) = await PerfilComUsuarioAsync(admin, await Api.NoBancoAsync(empresa, db => db.PerfisAcesso.Where(p => p.Padrao && p.Base == PerfilUsuario.Vendedor).Select(p => p.Id).SingleAsync()));
        using var vendedor = await Api.ClienteAsync(emailVendedor);

        // Estado inicial: desligado e sem configuração, para qualquer usuário.
        foreach (var http in new[] { admin, vendedor })
        {
            var status = await LerJsonAsync(await http.GetAsync("/api/ast/status"));
            Assert.False(Prop(status, "habilitado").GetBoolean());
            Assert.False(Prop(status, "configurado").GetBoolean());
        }
        var pergunta = await EsperarAsync(await vendedor.PostAsJsonAsync("/api/ast/perguntar", new { pergunta = "Quantos negócios abertos?" }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("ainda não está configurado", pergunta);

        // Vendedor não lê nem grava a configuração.
        await EsperarAsync(await vendedor.GetAsync("/api/ast/configuracao"), HttpStatusCode.Forbidden);
        await EsperarAsync(await vendedor.PutAsJsonAsync("/api/ast/configuracao", new { habilitado = true }), HttpStatusCode.Forbidden);
        await EsperarAsync(await vendedor.PostAsync("/api/ast/configuracao/testar", null), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Ast_configurado_guarda_a_chave_so_no_servidor_e_desligado_recusa_as_perguntas()
    {
        var (_, admin) = await NovaEmpresaAsync();
        using var adminDescartavel = admin;
        const string chave = "sk-teste-aceite-0123456789";

        // Ligar sem chave é recusado; URL sem https também.
        Assert.Contains("chave", await EsperarAsync(await admin.PutAsJsonAsync("/api/ast/configuracao",
            new { habilitado = true, urlBase = "https://api.openai.com/v1", modelo = "gpt-4o-mini", maxTokensResposta = 800 }), HttpStatusCode.UnprocessableEntity), StringComparison.OrdinalIgnoreCase);
        await EsperarAsync(await admin.PutAsJsonAsync("/api/ast/configuracao",
            new { habilitado = false, urlBase = "http://api.exemplo.com/v1", modelo = "gpt-4o-mini", maxTokensResposta = 800, chaveApi = chave }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PutAsJsonAsync("/api/ast/configuracao",
            new { habilitado = false, urlBase = "https://api.openai.com/v1", modelo = "gpt-4o-mini", maxTokensResposta = 50, chaveApi = chave }), HttpStatusCode.UnprocessableEntity);

        // Salva configurado, mas desligado: a chave não volta na resposta nem na leitura.
        var salvar = await admin.PutAsJsonAsync("/api/ast/configuracao",
            new { habilitado = false, urlBase = "https://api.openai.com/v1", modelo = "gpt-4o-mini", maxTokensResposta = 800, chaveApi = chave });
        await EsperarAsync(salvar, HttpStatusCode.OK);
        var corpoSalvar = await salvar.Content.ReadAsStringAsync();
        Assert.DoesNotContain(chave, corpoSalvar);
        Assert.True(Prop(JsonDocument.Parse(corpoSalvar).RootElement, "temChave").GetBoolean());
        var leitura = await (await admin.GetAsync("/api/ast/configuracao")).Content.ReadAsStringAsync();
        Assert.DoesNotContain(chave, leitura);

        var status = await LerJsonAsync(await admin.GetAsync("/api/ast/status"));
        Assert.False(Prop(status, "habilitado").GetBoolean());
        Assert.True(Prop(status, "configurado").GetBoolean());
        var desligado = await EsperarAsync(await admin.PostAsJsonAsync("/api/ast/perguntar", new { pergunta = "Oi" }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("desligado", desligado);

        // A chave também não entra no histórico de alterações.
        var registros = await ListaAsync(admin, "/odata/RegistrosAlteracao?$top=100&$orderby=Id desc");
        Assert.DoesNotContain(chave, string.Join("\n", registros.Select(r => r.ToString())));

        // Remover a chave volta ao "não configurado".
        await EsperarAsync(await admin.PutAsJsonAsync("/api/ast/configuracao", new { habilitado = false, removerChave = true }), HttpStatusCode.OK);
        var depois = await LerJsonAsync(await admin.GetAsync("/api/ast/status"));
        Assert.False(Prop(depois, "configurado").GetBoolean());
    }
}
