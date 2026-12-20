using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Application.Seguranca;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Política de senha por empresa, senha vencida, MFA por aplicativo autenticador (TOTP) e recuperação.
/// Cada teste cria a própria empresa: a política de uma não afeta as demais.
/// </summary>
public class SegurancaAcessoTests(ApiFixture api) : TesteApi(api)
{
    private const string Forte = "Senha@Forte12";

    private sealed record Ambiente(long EmpresaId, string AdminEmail, HttpClient Admin);

    private async Task<Ambiente> NovaEmpresaAsync(object? politica = null)
    {
        var email = $"admin-{Guid.NewGuid():N}@seguranca.teste";
        var empresaId = await Api.NoBancoAsync(0, async db =>
        {
            var empresa = new Empresa { Nome = Unico("Empresa segurança"), Ativo = true };
            db.Empresas.Add(empresa);
            await db.SaveChangesAsync();
            db.EmpresaIdAtual = empresa.Id;
            db.Usuarios.Add(new Usuario
            {
                EmpresaId = empresa.Id, Nome = "Admin seg", Email = email, SenhaHash = BCrypt.Net.BCrypt.HashPassword(ApiFixture.SenhaPadrao),
                Tipo = TipoUsuario.Normal, Perfil = PerfilUsuario.Administrador, EmailConfirmado = true, Ativo = true,
            });
            await db.SaveChangesAsync();
            await SeedDados.CriarDadosPadraoEmpresaAsync(db, empresa.Id);
            await SeedPermissoes.SeedAsync(db, empresa.Id);
            return empresa.Id;
        });
        var admin = await Api.ClienteAsync(email);
        if (politica is not null)
            await EsperarAsync(await PatchAsync(admin, $"/odata/Empresas({empresaId})", politica), HttpStatusCode.OK);
        return new Ambiente(empresaId, email, admin);
    }

    private async Task<(long Id, string Email)> NovoUsuarioAsync(Ambiente a, string? senha = null)
    {
        var email = $"u-{Guid.NewGuid():N}@seguranca.teste";
        var json = await CriarAsync(a.Admin, "/odata/Usuarios", new { Nome = "Usuário seg", Email = email, Senha = senha ?? ApiFixture.SenhaPadrao });
        return (IdDe(json), email);
    }

    private async Task<(HttpStatusCode Status, JsonElement Corpo)> LoginAsync(string email, string senha)
    {
        using var http = Api.ClienteAnonimo();
        var resp = await http.PostAsJsonAsync("/api/autenticacao/login", new { email, senha });
        return (resp.StatusCode, await LerJsonAsync(resp));
    }

    private HttpClient ComToken(string token)
    {
        var http = Api.ClienteAnonimo();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    private static string Texto(JsonElement json, string nome) => Prop(json, nome).GetString() ?? "";

    private static string CodigoAgora(string chave, int deslocamento = 0)
        => Totp.Codigo(chave, Totp.PassoDe(DateTimeOffset.UtcNow) + deslocamento);

    /// <summary>Usuário com MFA ativo: devolve a chave e os códigos de recuperação.</summary>
    private async Task<(string Email, long Id, string Chave, string[] Recuperacao)> UsuarioComMfaAsync(Ambiente a)
    {
        var (id, email) = await NovoUsuarioAsync(a);
        var (status, corpo) = await LoginAsync(email, ApiFixture.SenhaPadrao);
        Assert.Equal(HttpStatusCode.OK, status);
        using var http = ComToken(Texto(corpo, "token"));

        var config = await LerJsonAsync(await http.PostAsync("/api/mfa/configurar", null));
        var chave = Texto(config, "chave");
        Assert.StartsWith("otpauth://totp/", Texto(config, "uriOtpAuth"));
        Assert.Contains(chave, Texto(config, "uriOtpAuth"));

        var ativado = await http.PostAsJsonAsync("/api/mfa/ativar", new { codigo = CodigoAgora(chave) });
        await EsperarAsync(ativado, HttpStatusCode.OK);
        var codigos = Prop(await LerJsonAsync(ativado), "codigosRecuperacao").EnumerateArray().Select(c => c.GetString()!).ToArray();
        return (email, id, chave, codigos);
    }

    private async Task<string> DesafioAsync(string email)
    {
        var (status, corpo) = await LoginAsync(email, ApiFixture.SenhaPadrao);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.True(Prop(corpo, "mfaNecessario").GetBoolean());
        Assert.Equal("", Texto(corpo, "token")); // nenhum token antes do código
        return Texto(corpo, "desafio");
    }

    private async Task<HttpResponseMessage> EnviarCodigoAsync(string desafio, string codigo)
    {
        using var http = Api.ClienteAnonimo();
        return await http.PostAsJsonAsync("/api/autenticacao/login/mfa", new { desafio, codigo });
    }

    // ------------------------------------------------------------------ política de senha

    [Fact]
    public async Task Padrao_da_empresa_mantem_o_comportamento_anterior()
    {
        var a = await NovaEmpresaAsync();
        // Só o tamanho mínimo de 8: sem maiúscula, número ou símbolo.
        await NovoUsuarioAsync(a, "abcdefgh");
        var msg = await EsperarAsync(await a.Admin.PostAsync("/odata/Usuarios",
            Json(new { Nome = "X", Email = $"{Guid.NewGuid():N}@seguranca.teste", Senha = "curta1" })), HttpStatusCode.UnprocessableEntity);
        Assert.Equal("A senha precisa ter ao menos 8 caracteres.", msg);

        var empresa = await Api.NoBancoAsync(a.EmpresaId, db => db.Empresas.AsNoTracking().SingleAsync(e => e.Id == a.EmpresaId));
        Assert.Equal(0, empresa.SenhaExpiracaoDias);
        Assert.Equal(0, empresa.SenhaHistoricoQtd);
        Assert.False(empresa.MfaObrigatorio);
    }

    [Fact]
    public async Task Politica_e_aplicada_ao_criar_usuario_e_a_mensagem_diz_o_que_falta()
    {
        var a = await NovaEmpresaAsync(new { SenhaTamanhoMinimo = 10, SenhaExigeMaiuscula = true, SenhaExigeNumero = true, SenhaExigeSimbolo = true });
        string Email() => $"{Guid.NewGuid():N}@seguranca.teste";

        var msg = await EsperarAsync(await a.Admin.PostAsync("/odata/Usuarios", Json(new { Nome = "X", Email = Email(), Senha = "abcdef" })), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("ao menos 10 caracteres", msg);
        Assert.Contains("uma letra maiúscula", msg);
        Assert.Contains("um número", msg);
        Assert.Contains("um símbolo", msg);
        Assert.DoesNotContain("minúscula", msg);

        var soSimbolo = await EsperarAsync(await a.Admin.PostAsync("/odata/Usuarios", Json(new { Nome = "X", Email = Email(), Senha = "Abcdefghi1" })), HttpStatusCode.UnprocessableEntity);
        Assert.Equal("A senha precisa ter um símbolo (como ! @ # $).", soSimbolo);

        await CriarAsync(a.Admin, "/odata/Usuarios", new { Nome = "X", Email = Email(), Senha = Forte });
    }

    [Fact]
    public async Task Minuscula_obrigatoria_e_recusada_quando_falta()
    {
        var a = await NovaEmpresaAsync(new { SenhaExigeMinuscula = true });
        var msg = await EsperarAsync(await a.Admin.PostAsync("/odata/Usuarios",
            Json(new { Nome = "X", Email = $"{Guid.NewGuid():N}@seguranca.teste", Senha = "SEMMINUSCULA1" })), HttpStatusCode.UnprocessableEntity);
        Assert.Equal("A senha precisa ter uma letra minúscula.", msg);
    }

    [Fact]
    public async Task Troca_e_redefinicao_de_senha_seguem_a_politica()
    {
        var a = await NovaEmpresaAsync(new { SenhaExigeNumero = true, SenhaExigeMaiuscula = true });
        var (id, email) = await NovoUsuarioAsync(a, "Senha1234");
        using var usuario = await Api.ClienteAsync(email, "Senha1234");

        var fraca = await EsperarAsync(await usuario.PostAsync($"/odata/Usuarios({id})/AlterarSenha", Json(new { SenhaAtual = "Senha1234", NovaSenha = "senhasemnumero" })), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("uma letra maiúscula", fraca);
        Assert.Contains("um número", fraca);
        await EsperarAsync(await usuario.PostAsync($"/odata/Usuarios({id})/AlterarSenha", Json(new { SenhaAtual = "Senha1234", NovaSenha = "Outra1234" })), HttpStatusCode.NoContent);

        var redefinicao = await EsperarAsync(await a.Admin.PostAsync($"/odata/Usuarios({id})/RedefinirSenha", Json(new { NovaSenha = "semnada" })), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("um número", redefinicao);
        await EsperarAsync(await a.Admin.PostAsync($"/odata/Usuarios({id})/RedefinirSenha", Json(new { NovaSenha = "Admin1234" })), HttpStatusCode.NoContent);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(email, "Admin1234")).Status);
    }

    [Fact]
    public async Task Historico_impede_repetir_as_ultimas_senhas_e_guarda_so_hash()
    {
        var a = await NovaEmpresaAsync(new { SenhaHistoricoQtd = 2 });
        var (id, email) = await NovoUsuarioAsync(a, "Primeira@123");
        using var usuario = await Api.ClienteAsync(email, "Primeira@123");
        Task<HttpResponseMessage> Trocar(string atual, string nova)
            => usuario.PostAsync($"/odata/Usuarios({id})/AlterarSenha", Json(new { SenhaAtual = atual, NovaSenha = nova }));

        // A atual não pode ser repetida.
        var igual = await EsperarAsync(await Trocar("Primeira@123", "Primeira@123"), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("últimas 2 senhas", igual);

        await EsperarAsync(await Trocar("Primeira@123", "Segunda@123"), HttpStatusCode.NoContent);
        await EsperarAsync(await Trocar("Segunda@123", "Primeira@123"), HttpStatusCode.UnprocessableEntity); // ainda dentro das últimas 2
        await EsperarAsync(await Trocar("Segunda@123", "Terceira@123"), HttpStatusCode.NoContent);
        await EsperarAsync(await Trocar("Terceira@123", "Segunda@123"), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await Trocar("Terceira@123", "Primeira@123"), HttpStatusCode.NoContent); // saiu da janela de 2

        // O redefinir do admin também respeita o histórico.
        await EsperarAsync(await a.Admin.PostAsync($"/odata/Usuarios({id})/RedefinirSenha", Json(new { NovaSenha = "Primeira@123" })), HttpStatusCode.UnprocessableEntity);

        var hashes = await Api.NoBancoAsync(a.EmpresaId, db => db.HistoricosSenha.AsNoTracking().Where(h => h.UsuarioId == id).Select(h => h.Hash).ToListAsync());
        Assert.True(hashes.Count >= 4);
        Assert.All(hashes, h => { Assert.StartsWith("$2", h); Assert.DoesNotContain("@123", h); });
    }

    [Theory]
    [InlineData(2)]
    [InlineData(500)]
    public async Task Configuracao_invalida_da_politica_e_recusada(int tamanho)
    {
        var a = await NovaEmpresaAsync();
        await EsperarAsync(await PatchAsync(a.Admin, $"/odata/Empresas({a.EmpresaId})", new { SenhaTamanhoMinimo = tamanho }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await PatchAsync(a.Admin, $"/odata/Empresas({a.EmpresaId})", new { SenhaExpiracaoDias = 10, SenhaAvisoDias = 10 }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await PatchAsync(a.Admin, $"/odata/Empresas({a.EmpresaId})", new { SenhaHistoricoQtd = 99 }), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Usuario_comum_nao_altera_a_politica_da_empresa()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await PatchAsync(ana, $"/odata/Empresas({C.EmpresaA})", new { SenhaExpiracaoDias = 1 }), HttpStatusCode.Forbidden);
    }

    // ------------------------------------------------------------------ senha vencida

    [Fact]
    public async Task Senha_vencida_entra_mas_o_servidor_recusa_tudo_ate_trocar()
    {
        var a = await NovaEmpresaAsync(new { SenhaExpiracaoDias = 30, SenhaAvisoDias = 5 });
        var (id, email) = await NovoUsuarioAsync(a);
        await Api.NoBancoAsync(a.EmpresaId, db => db.Usuarios.Where(u => u.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.SenhaAlteradaEm, DateTime.UtcNow.AddDays(-31))));

        var (status, corpo) = await LoginAsync(email, ApiFixture.SenhaPadrao);
        Assert.Equal(HttpStatusCode.OK, status); // o login funciona
        Assert.Equal("senha_expirada", Texto(corpo, "restricao"));
        var refresh = Texto(corpo, "refreshToken");

        using var restrito = ComToken(Texto(corpo, "token"));
        var recusado = await restrito.GetAsync("/odata/Clientes?$top=1");
        await EsperarAsync(recusado, HttpStatusCode.Forbidden);
        Assert.Equal("senha_expirada", Texto(await LerJsonAsync(recusado), "codigo"));
        await EsperarAsync(await restrito.GetAsync("/odata/Negocios?$top=1"), HttpStatusCode.Forbidden);
        await EsperarAsync(await restrito.PostAsync("/odata/Clientes", Json(new { Nome = "Não deve criar" })), HttpStatusCode.Forbidden);
        // Trocar a senha de outra pessoa continua barrado; só a própria passa.
        await EsperarAsync(await restrito.PostAsync($"/odata/Usuarios({C.Ana})/AlterarSenha", Json(new { SenhaAtual = "x", NovaSenha = "y" })), HttpStatusCode.Forbidden);
        await EsperarAsync(await restrito.GetAsync("/api/autenticacao/sessao"), HttpStatusCode.OK);

        await EsperarAsync(await restrito.PostAsync($"/odata/Usuarios({id})/AlterarSenha", Json(new { SenhaAtual = ApiFixture.SenhaPadrao, NovaSenha = "NovaSenha@2026" })), HttpStatusCode.NoContent);

        // Renovando o token a restrição some.
        using var anonimo = Api.ClienteAnonimo();
        var renovado = await anonimo.PostAsJsonAsync("/api/autenticacao/refresh", new { refreshToken = refresh });
        await EsperarAsync(renovado, HttpStatusCode.OK);
        var novo = await LerJsonAsync(renovado);
        Assert.Equal(JsonValueKind.Null, Prop(novo, "restricao").ValueKind);
        using var livre = ComToken(Texto(novo, "token"));
        await EsperarAsync(await livre.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Senha_a_vencer_avisa_os_dias_restantes()
    {
        var a = await NovaEmpresaAsync(new { SenhaExpiracaoDias = 30, SenhaAvisoDias = 7 });
        var (id, email) = await NovoUsuarioAsync(a);

        var (_, recente) = await LoginAsync(email, ApiFixture.SenhaPadrao);
        Assert.Equal(JsonValueKind.Null, Prop(recente, "senhaExpiraEmDias").ValueKind); // fora da janela de aviso
        Assert.Equal(JsonValueKind.Null, Prop(recente, "restricao").ValueKind);

        await Api.NoBancoAsync(a.EmpresaId, db => db.Usuarios.Where(u => u.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.SenhaAlteradaEm, DateTime.UtcNow.AddDays(-25))));
        var (_, aviso) = await LoginAsync(email, ApiFixture.SenhaPadrao);
        Assert.Equal(5, Prop(aviso, "senhaExpiraEmDias").GetInt32());
        Assert.Equal(JsonValueKind.Null, Prop(aviso, "restricao").ValueKind);
        using var http = ComToken(Texto(aviso, "token"));
        await EsperarAsync(await http.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Sem_expiracao_a_senha_antiga_continua_valendo()
    {
        var a = await NovaEmpresaAsync();
        var (id, email) = await NovoUsuarioAsync(a);
        await Api.NoBancoAsync(a.EmpresaId, db => db.Usuarios.Where(u => u.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.SenhaAlteradaEm, DateTime.UtcNow.AddDays(-4000))));
        var (_, corpo) = await LoginAsync(email, ApiFixture.SenhaPadrao);
        Assert.Equal(JsonValueKind.Null, Prop(corpo, "restricao").ValueKind);
    }

    // ------------------------------------------------------------------ MFA (TOTP)

    [Fact]
    public async Task Login_com_mfa_so_emite_token_depois_do_codigo_correto()
    {
        var a = await NovaEmpresaAsync();
        var (email, _, chave, _) = await UsuarioComMfaAsync(a);

        var desafio = await DesafioAsync(email);

        await EsperarAsync(await EnviarCodigoAsync(desafio, "000000"), HttpStatusCode.Unauthorized);
        await EsperarAsync(await EnviarCodigoAsync(desafio, "abc"), HttpStatusCode.Unauthorized);

        // O código do intervalo seguinte está dentro da tolerância e é posterior ao usado na ativação.
        var certo = await EnviarCodigoAsync(desafio, CodigoAgora(chave, +1));
        await EsperarAsync(certo, HttpStatusCode.OK);
        var corpo = await LerJsonAsync(certo);
        Assert.False(string.IsNullOrEmpty(Texto(corpo, "token")));
        using var http = ComToken(Texto(corpo, "token"));
        await EsperarAsync(await http.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Codigo_ja_usado_nao_vale_duas_vezes()
    {
        var a = await NovaEmpresaAsync();
        var (email, _, chave, _) = await UsuarioComMfaAsync(a);
        var codigo = CodigoAgora(chave, +1);

        await EsperarAsync(await EnviarCodigoAsync(await DesafioAsync(email), codigo), HttpStatusCode.OK);
        await EsperarAsync(await EnviarCodigoAsync(await DesafioAsync(email), codigo), HttpStatusCode.Unauthorized);
        // O código usado na ativação também não serve para entrar.
        await EsperarAsync(await EnviarCodigoAsync(await DesafioAsync(email), CodigoAgora(chave)), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Codigo_fora_da_tolerancia_e_recusado()
    {
        var a = await NovaEmpresaAsync();
        var (email, _, chave, _) = await UsuarioComMfaAsync(a);
        await EsperarAsync(await EnviarCodigoAsync(await DesafioAsync(email), CodigoAgora(chave, +5)), HttpStatusCode.Unauthorized);
        await EsperarAsync(await EnviarCodigoAsync(await DesafioAsync(email), CodigoAgora(chave, -5)), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Codigo_de_recuperacao_vale_uma_vez_so()
    {
        var a = await NovaEmpresaAsync();
        var (email, id, _, recuperacao) = await UsuarioComMfaAsync(a);
        Assert.Equal(10, recuperacao.Length);
        Assert.Equal(10, recuperacao.Distinct().Count());

        var primeiro = recuperacao[0];
        await EsperarAsync(await EnviarCodigoAsync(await DesafioAsync(email), primeiro.ToLowerInvariant().Replace("-", " ")), HttpStatusCode.OK); // tolera caixa e separador
        await EsperarAsync(await EnviarCodigoAsync(await DesafioAsync(email), primeiro), HttpStatusCode.Unauthorized);
        await EsperarAsync(await EnviarCodigoAsync(await DesafioAsync(email), "AAAAA-AAAAA"), HttpStatusCode.Unauthorized);
        await EsperarAsync(await EnviarCodigoAsync(await DesafioAsync(email), recuperacao[1]), HttpStatusCode.OK);

        // Só o hash fica no banco.
        var guardados = await Api.NoBancoAsync(a.EmpresaId, db => db.CodigosRecuperacaoMfa.AsNoTracking().Where(c => c.UsuarioId == id).ToListAsync());
        Assert.Equal(10, guardados.Count);
        Assert.Equal(2, guardados.Count(c => c.UsadoEm is not null));
        foreach (var c in recuperacao.Select(x => x.Replace("-", "")))
            Assert.DoesNotContain(guardados, g => g.Hash.Contains(c, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Tentativas_erradas_bloqueiam_temporariamente_ate_com_o_codigo_certo()
    {
        var a = await NovaEmpresaAsync();
        var (email, id, chave, _) = await UsuarioComMfaAsync(a);
        var desafio = await DesafioAsync(email);

        for (var i = 0; i < MfaServico.MaximoTentativas; i++)
            await EsperarAsync(await EnviarCodigoAsync(desafio, "111111"), HttpStatusCode.Unauthorized);

        var bloqueado = await EnviarCodigoAsync(desafio, CodigoAgora(chave, +1));
        await EsperarAsync(bloqueado, HttpStatusCode.TooManyRequests);

        // Nem a senha leva à segunda etapa enquanto durar o bloqueio.
        using var http = Api.ClienteAnonimo();
        await EsperarAsync(await http.PostAsJsonAsync("/api/autenticacao/login", new { email, senha = ApiFixture.SenhaPadrao }), HttpStatusCode.TooManyRequests);

        // Passado o bloqueio, volta ao normal.
        await Api.NoBancoAsync(a.EmpresaId, db => db.Usuarios.Where(u => u.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.MfaBloqueadoAte, DateTime.UtcNow.AddMinutes(-1))));
        await EsperarAsync(await EnviarCodigoAsync(await DesafioAsync(email), CodigoAgora(chave, +1)), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Desafio_invalido_ou_adulterado_e_recusado()
    {
        var a = await NovaEmpresaAsync();
        var (email, _, chave, _) = await UsuarioComMfaAsync(a);
        var desafio = await DesafioAsync(email);

        var resp = await EnviarCodigoAsync("lixo", CodigoAgora(chave, +1));
        await EsperarAsync(resp, HttpStatusCode.Unauthorized);
        Assert.Equal("desafio_expirado", Texto(await LerJsonAsync(resp), "codigo"));
        await EsperarAsync(await EnviarCodigoAsync(desafio[..^3] + "abc", CodigoAgora(chave, +1)), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Ativar_exige_codigo_valido_e_o_segredo_fica_cifrado()
    {
        var a = await NovaEmpresaAsync();
        var (id, email) = await NovoUsuarioAsync(a);
        var (_, corpo) = await LoginAsync(email, ApiFixture.SenhaPadrao);
        using var http = ComToken(Texto(corpo, "token"));

        var config = await LerJsonAsync(await http.PostAsync("/api/mfa/configurar", null));
        var chave = Texto(config, "chave");
        Assert.Matches("^[A-Z2-7]{32}$", chave);

        await EsperarAsync(await http.PostAsJsonAsync("/api/mfa/ativar", new { codigo = "000000" }), HttpStatusCode.UnprocessableEntity);
        var antes = await Api.NoBancoAsync(a.EmpresaId, db => db.Usuarios.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Id == id));
        Assert.False(antes.MfaAtivo);

        await EsperarAsync(await http.PostAsJsonAsync("/api/mfa/ativar", new { codigo = CodigoAgora(chave) }), HttpStatusCode.OK);
        var depois = await Api.NoBancoAsync(a.EmpresaId, db => db.Usuarios.IgnoreQueryFilters().AsNoTracking().SingleAsync(u => u.Id == id));
        Assert.True(depois.MfaAtivo);
        Assert.False(string.IsNullOrEmpty(depois.MfaSegredoCifrado));
        Assert.DoesNotContain(chave, depois.MfaSegredoCifrado!); // cifrado, não em texto puro

        // O segredo e os códigos nunca saem pela API.
        var todos = await (await a.Admin.GetAsync("/odata/Usuarios@Todos")).Content.ReadAsStringAsync();
        var um = await (await a.Admin.GetAsync($"/odata/Usuarios({id})")).Content.ReadAsStringAsync();
        foreach (var texto in new[] { todos, um })
        {
            Assert.DoesNotContain(depois.MfaSegredoCifrado!, texto);
            Assert.DoesNotContain("MfaSegredo", texto, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("MfaUltimoPasso", texto, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task Mfa_nao_se_ativa_por_patch_no_usuario()
    {
        var a = await NovaEmpresaAsync();
        var (id, _) = await NovoUsuarioAsync(a);
        await PatchAsync(a.Admin, $"/odata/Usuarios({id})", new { MfaAtivo = true, Nome = "Renomeado" });
        var u = await Api.NoBancoAsync(a.EmpresaId, db => db.Usuarios.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == id));
        Assert.False(u.MfaAtivo);
    }

    [Fact]
    public async Task Desativar_pede_senha_ou_codigo()
    {
        var a = await NovaEmpresaAsync();
        var (email, _, chave, recuperacao) = await UsuarioComMfaAsync(a);
        var (_, corpo) = await LoginAsync(email, ApiFixture.SenhaPadrao);
        using var entrada = await ComTokenMfaAsync(email, chave);

        await EsperarAsync(await entrada.PostAsJsonAsync("/api/mfa/desativar", new { }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await entrada.PostAsJsonAsync("/api/mfa/desativar", new { senha = "errada" }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await entrada.PostAsJsonAsync("/api/mfa/desativar", new { codigo = "000000" }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await entrada.PostAsJsonAsync("/api/mfa/desativar", new { codigo = recuperacao[0] }), HttpStatusCode.NoContent);

        // Sem MFA o login volta a ser em uma etapa só.
        var (status, depois) = await LoginAsync(email, ApiFixture.SenhaPadrao);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.False(string.IsNullOrEmpty(Texto(depois, "token")));
        _ = corpo;
    }

    [Fact]
    public async Task Desativar_com_a_senha_funciona_e_apaga_os_codigos()
    {
        var a = await NovaEmpresaAsync();
        var (email, id, chave, _) = await UsuarioComMfaAsync(a);
        using var entrada = await ComTokenMfaAsync(email, chave);

        await EsperarAsync(await entrada.PostAsJsonAsync("/api/mfa/desativar", new { senha = ApiFixture.SenhaPadrao }), HttpStatusCode.NoContent);
        var u = await Api.NoBancoAsync(a.EmpresaId, db => db.Usuarios.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == id));
        Assert.False(u.MfaAtivo);
        Assert.Null(u.MfaSegredoCifrado);
        Assert.Equal(0, await Api.NoBancoAsync(a.EmpresaId, db => db.CodigosRecuperacaoMfa.CountAsync(c => c.UsuarioId == id)));
    }

    [Fact]
    public async Task Novos_codigos_de_recuperacao_invalidam_os_antigos()
    {
        var a = await NovaEmpresaAsync();
        var (email, _, chave, antigos) = await UsuarioComMfaAsync(a);
        using var entrada = await ComTokenMfaAsync(email, chave);

        await EsperarAsync(await entrada.PostAsJsonAsync("/api/mfa/codigos-recuperacao", new { senha = "errada" }), HttpStatusCode.UnprocessableEntity);
        var resp = await entrada.PostAsJsonAsync("/api/mfa/codigos-recuperacao", new { senha = ApiFixture.SenhaPadrao });
        await EsperarAsync(resp, HttpStatusCode.OK);
        var novos = Prop(await LerJsonAsync(resp), "codigosRecuperacao").EnumerateArray().Select(c => c.GetString()!).ToArray();
        Assert.Equal(10, novos.Length);
        Assert.Empty(novos.Intersect(antigos));

        await EsperarAsync(await EnviarCodigoAsync(await DesafioAsync(email), antigos[0]), HttpStatusCode.Unauthorized);
        await EsperarAsync(await EnviarCodigoAsync(await DesafioAsync(email), novos[0]), HttpStatusCode.OK);
    }

    /// <summary>Entra no usuário com MFA usando um código de recuperação novo da lista (não consome o TOTP).</summary>
    private async Task<HttpClient> ComTokenMfaAsync(string email, string chave)
    {
        // Um código do aplicativo no intervalo seguinte (o da ativação já foi usado).
        var resp = await EnviarCodigoAsync(await DesafioAsync(email), CodigoAgora(chave, +1));
        await EsperarAsync(resp, HttpStatusCode.OK);
        return ComToken(Texto(await LerJsonAsync(resp), "token"));
    }

    // ------------------------------------------------------------------ administrador redefine o MFA

    [Fact]
    public async Task Admin_redefine_o_mfa_do_usuario()
    {
        var a = await NovaEmpresaAsync();
        var (email, id, _, _) = await UsuarioComMfaAsync(a);
        await DesafioAsync(email); // exige código

        await EsperarAsync(await a.Admin.PostAsync($"/odata/Usuarios({id})/RedefinirMfa", null), HttpStatusCode.NoContent);

        var (status, corpo) = await LoginAsync(email, ApiFixture.SenhaPadrao);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.False(Prop(corpo, "mfaNecessario").GetBoolean());
        Assert.False(string.IsNullOrEmpty(Texto(corpo, "token")));
        var u = await Api.NoBancoAsync(a.EmpresaId, db => db.Usuarios.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == id));
        Assert.False(u.MfaAtivo);
        Assert.Null(u.MfaSegredoCifrado);
        Assert.Equal(0, await Api.NoBancoAsync(a.EmpresaId, db => db.CodigosRecuperacaoMfa.CountAsync(c => c.UsuarioId == id)));
    }

    [Fact]
    public async Task So_administrador_redefine_o_mfa()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.PostAsync($"/odata/Usuarios({C.Caio})/RedefinirMfa", null), HttpStatusCode.Forbidden);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        await EsperarAsync(await admin.PostAsync("/odata/Usuarios(999999999)/RedefinirMfa", null), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Admin_nao_redefine_o_mfa_de_usuario_de_outra_empresa()
    {
        var a = await NovaEmpresaAsync();
        var (_, id, _, _) = await UsuarioComMfaAsync(a);
        using var adminA = await ComoAsync(Cenario.EmailAdminA);
        await EsperarAsync(await adminA.PostAsync($"/odata/Usuarios({id})/RedefinirMfa", null), HttpStatusCode.NotFound);
        var u = await Api.NoBancoAsync(a.EmpresaId, db => db.Usuarios.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == id));
        Assert.True(u.MfaAtivo);
    }

    // ------------------------------------------------------------------ MFA obrigatório

    [Fact]
    public async Task Mfa_obrigatorio_leva_o_usuario_a_configurar_antes_de_usar_o_sistema()
    {
        var a = await NovaEmpresaAsync(new { MfaObrigatorio = true });
        var (id, email) = await NovoUsuarioAsync(a);

        var (status, corpo) = await LoginAsync(email, ApiFixture.SenhaPadrao);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("mfa_obrigatorio", Texto(corpo, "restricao"));
        var refresh = Texto(corpo, "refreshToken");
        using var http = ComToken(Texto(corpo, "token"));

        await EsperarAsync(await http.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.Forbidden);
        await EsperarAsync(await http.PostAsync("/api/mfa/desativar", Json(new { senha = ApiFixture.SenhaPadrao })), HttpStatusCode.Forbidden);

        var config = await LerJsonAsync(await http.PostAsync("/api/mfa/configurar", null));
        await EsperarAsync(await http.PostAsJsonAsync("/api/mfa/ativar", new { codigo = CodigoAgora(Texto(config, "chave")) }), HttpStatusCode.OK);

        using var anonimo = Api.ClienteAnonimo();
        var renovado = await anonimo.PostAsJsonAsync("/api/autenticacao/refresh", new { refreshToken = refresh });
        await EsperarAsync(renovado, HttpStatusCode.OK);
        var novo = await LerJsonAsync(renovado);
        Assert.Equal(JsonValueKind.Null, Prop(novo, "restricao").ValueKind);
        using var livre = ComToken(Texto(novo, "token"));
        await EsperarAsync(await livre.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);

        // Com a política ligada, o usuário não pode desativar o próprio MFA.
        await EsperarAsync(await livre.PostAsJsonAsync("/api/mfa/desativar", new { senha = ApiFixture.SenhaPadrao }), HttpStatusCode.UnprocessableEntity);
        _ = id;
    }

    [Fact]
    public async Task Mfa_opcional_por_padrao_nao_restringe_a_sessao()
    {
        var a = await NovaEmpresaAsync();
        var (_, email) = await NovoUsuarioAsync(a);
        var (_, corpo) = await LoginAsync(email, ApiFixture.SenhaPadrao);
        Assert.Equal(JsonValueKind.Null, Prop(corpo, "restricao").ValueKind);
        Assert.False(Prop(corpo, "mfaNecessario").GetBoolean());
    }

    [Fact]
    public async Task Usuarios_de_demonstracao_continuam_entrando_como_antes()
    {
        var (status, corpo) = await LoginAsync(Cenario.EmailAdminA, Cenario.SenhaAdminA);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(JsonValueKind.Null, Prop(corpo, "restricao").ValueKind);
        Assert.False(string.IsNullOrEmpty(Texto(corpo, "token")));
        (status, _) = await LoginAsync(Cenario.EmailAna, ApiFixture.SenhaPadrao);
        Assert.Equal(HttpStatusCode.OK, status);
    }
}
