using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Pendências técnicas: logout que revoga só a sessão atual, QR code do MFA, anexo obrigatório exigido pelo servidor
/// e registro de interação feito à mão.
/// </summary>
public class PendenciasTecnicasLote3Tests(ApiFixture api) : TesteApi(api)
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj\n<< /Type /Catalog >>\nendobj\ntrailer\n%%EOF\n");

    // ------------------------------------------------------------------ logout

    private async Task<(string Token, string Refresh)> NovaSessaoAsync(string email, string senha)
    {
        using var http = Api.ClienteAnonimo();
        var resp = await http.PostAsJsonAsync("/api/autenticacao/login", new { email, senha });
        await EsperarAsync(resp, HttpStatusCode.OK);
        var json = await LerJsonAsync(resp);
        return (Prop(json, "token").GetString()!, Prop(json, "refreshToken").GetString()!);
    }

    private HttpClient ComToken(string token)
    {
        var http = Api.ClienteAnonimo();
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return http;
    }

    private async Task<HttpStatusCode> RenovarAsync(string refresh)
    {
        using var http = Api.ClienteAnonimo();
        var resp = await http.PostAsJsonAsync("/api/autenticacao/refresh", new { refreshToken = refresh });
        return resp.StatusCode;
    }

    [Fact]
    public async Task Logout_com_o_refresh_token_revoga_so_aquela_sessao()
    {
        var s1 = await NovaSessaoAsync(Cenario.EmailAdminA, Cenario.SenhaAdminA);
        var s2 = await NovaSessaoAsync(Cenario.EmailAdminA, Cenario.SenhaAdminA);
        var s3 = await NovaSessaoAsync(Cenario.EmailAdminA, Cenario.SenhaAdminA);

        using (var http = ComToken(s1.Token))
            await EsperarAsync(await http.PostAsJsonAsync("/api/autenticacao/logout", new { refreshToken = s1.Refresh }), HttpStatusCode.NoContent);

        Assert.Equal(HttpStatusCode.Unauthorized, await RenovarAsync(s1.Refresh));
        Assert.Equal(HttpStatusCode.OK, await RenovarAsync(s2.Refresh));
        Assert.Equal(HttpStatusCode.OK, await RenovarAsync(s3.Refresh));
    }

    [Fact]
    public async Task Logout_sem_corpo_revoga_a_sessao_do_token_enviado()
    {
        var s1 = await NovaSessaoAsync(Cenario.EmailAdminA, Cenario.SenhaAdminA);
        var s2 = await NovaSessaoAsync(Cenario.EmailAdminA, Cenario.SenhaAdminA);

        using (var http = ComToken(s1.Token))
            await EsperarAsync(await http.PostAsync("/api/autenticacao/logout", null), HttpStatusCode.NoContent);

        Assert.Equal(HttpStatusCode.Unauthorized, await RenovarAsync(s1.Refresh));
        Assert.Equal(HttpStatusCode.OK, await RenovarAsync(s2.Refresh));
    }

    [Fact]
    public async Task Logout_nao_revoga_refresh_token_de_outro_usuario()
    {
        var admin = await NovaSessaoAsync(Cenario.EmailAdminA, Cenario.SenhaAdminA);
        var ana = await NovaSessaoAsync(Cenario.EmailAna, ApiFixture.SenhaPadrao);

        using (var http = ComToken(admin.Token))
            await EsperarAsync(await http.PostAsJsonAsync("/api/autenticacao/logout", new { refreshToken = ana.Refresh }), HttpStatusCode.NoContent);

        Assert.Equal(HttpStatusCode.OK, await RenovarAsync(ana.Refresh));
    }

    // ------------------------------------------------------------------ QR code do MFA

    [Fact]
    public async Task Configurar_mfa_devolve_o_qr_code_do_link_para_o_proprio_usuario()
    {
        var email = $"qr-{Guid.NewGuid():N}@pendencias.teste";
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            db.Usuarios.Add(new Usuario
            {
                EmpresaId = C.EmpresaA, Nome = "Usuário QR", Email = email, SenhaHash = BCrypt.Net.BCrypt.HashPassword(ApiFixture.SenhaPadrao),
                Tipo = TipoUsuario.Normal, Perfil = PerfilUsuario.Administrador, EmailConfirmado = true, Ativo = true,
            });
            await db.SaveChangesAsync();
        });
        var sessao = await NovaSessaoAsync(email, ApiFixture.SenhaPadrao);
        using var http = ComToken(sessao.Token);

        var resp = await http.PostAsync("/api/mfa/configurar", null);
        await EsperarAsync(resp, HttpStatusCode.OK);
        var json = await LerJsonAsync(resp);

        Assert.StartsWith("otpauth://totp/", Prop(json, "uriOtpAuth").GetString());
        var qr = Prop(json, "qrCode").GetString()!;
        const string prefixo = "data:image/svg+xml;base64,";
        Assert.StartsWith(prefixo, qr);
        var svg = Encoding.UTF8.GetString(Convert.FromBase64String(qr[prefixo.Length..]));
        Assert.Contains("<svg", svg);

        // O QR não é guardado: o status não o devolve.
        var status = await LerJsonAsync(await http.GetAsync("/api/mfa/status"));
        Assert.DoesNotContain("qr", status.ToString(), StringComparison.OrdinalIgnoreCase);
    }

    // ------------------------------------------------------------------ anexo obrigatório

    private static Task<HttpResponseMessage> EnviarArquivoAsync(HttpClient http, long negocio, long campo)
    {
        var form = new MultipartFormDataContent();
        var parte = new ByteArrayContent(Pdf);
        parte.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(parte, "arquivo", "contrato.pdf");
        return http.PostAsync($"/api/valores-campo/Negocio/{negocio}/{campo}/arquivos", form);
    }

    private static Task<HttpResponseMessage> GravarAsync(HttpClient http, long negocio, Dictionary<long, object?> valores)
        => http.PutAsJsonAsync($"/api/valores-campo/Negocio/{negocio}", new { valores = valores.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value) });

    private async Task<long> NovoCampoAsync(HttpClient admin, string tipo, object? extras = null)
    {
        var corpo = new Dictionary<string, object?> { ["Nome"] = Unico("Campo " + tipo), ["Tipo"] = tipo, ["EntidadeAlvo"] = "Negocio", ["Visivel"] = true };
        foreach (var p in extras?.GetType().GetProperties() ?? []) corpo[p.Name] = p.GetValue(extras);
        return IdDe(await CriarAsync(admin, "/odata/Campos", corpo));
    }

    private static Task LiberarAsync(HttpClient admin, long campo)
        => PatchAsync(admin, $"/odata/Campos({campo})", new { Obrigatorio = false, ObrigatorioParaUsuarios = Array.Empty<long>() });

    [Fact]
    public async Task Anexo_obrigatorio_e_exigido_ao_gravar_os_valores_do_registro()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var anexo = await NovoCampoAsync(admin, "Anexo", new { Obrigatorio = true });
        try
        {
            var texto = await NovoCampoAsync(admin, "Texto");
            var negocio = await NovoNegocioAsync(C.AdminA);

            // Sem arquivo: gravar outro campo, ou o próprio anexo vazio, é recusado.
            Assert.Contains("Preencha o campo", await EsperarAsync(await GravarAsync(admin, negocio, new() { [texto] = "x" }), HttpStatusCode.UnprocessableEntity));
            Assert.Contains("Preencha o campo", await EsperarAsync(await GravarAsync(admin, negocio, new() { [anexo] = Array.Empty<long>() }), HttpStatusCode.UnprocessableEntity));

            // Com o arquivo enviado (na criação, o formulário envia antes de gravar os valores), passa.
            await EsperarAsync(await EnviarArquivoAsync(admin, negocio, anexo), HttpStatusCode.Created);
            await EsperarAsync(await GravarAsync(admin, negocio, new() { [texto] = "x" }), HttpStatusCode.NoContent);
        }
        finally { await LiberarAsync(admin, anexo); }
    }

    [Fact]
    public async Task Anexo_obrigatorio_para_um_usuario_so_vale_para_ele()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var anexo = await NovoCampoAsync(admin, "Anexo", new { Obrigatorio = true, ObrigatorioParaUsuarios = new[] { C.Ana } });
        try
        {
            var texto = await NovoCampoAsync(admin, "Texto");
            var negocio = await NovoNegocioAsync(C.Ana);

            await EsperarAsync(await GravarAsync(ana, negocio, new() { [texto] = "x" }), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await GravarAsync(admin, negocio, new() { [texto] = "x" }), HttpStatusCode.NoContent);

            await EsperarAsync(await EnviarArquivoAsync(ana, negocio, anexo), HttpStatusCode.Created);
            await EsperarAsync(await GravarAsync(ana, negocio, new() { [texto] = "y" }), HttpStatusCode.NoContent);
        }
        finally { await LiberarAsync(admin, anexo); }
    }

    [Fact]
    public async Task Anexo_obrigatorio_por_regra_de_campo_so_vale_quando_a_condicao_e_atendida()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var origem = await NovoCampoAsync(admin, "Texto");
        var anexo = await NovoCampoAsync(admin, "Anexo");
        await EsperarAsync(await admin.PostAsync("/odata/Campos@Regras",
            Json(new { CampoId = anexo, CampoOrigemId = origem, Operador = "Igual", ValorComparacao = "exige", Acao = "TornarObrigatorio" })), HttpStatusCode.Created);
        var negocio = await NovoNegocioAsync(C.AdminA);

        await EsperarAsync(await GravarAsync(admin, negocio, new() { [origem] = "comum" }), HttpStatusCode.NoContent);
        Assert.Contains("Preencha o campo", await EsperarAsync(await GravarAsync(admin, negocio, new() { [origem] = "exige" }), HttpStatusCode.UnprocessableEntity));

        await EsperarAsync(await EnviarArquivoAsync(admin, negocio, anexo), HttpStatusCode.Created);
        await EsperarAsync(await GravarAsync(admin, negocio, new() { [origem] = "exige" }), HttpStatusCode.NoContent);
    }

    // ------------------------------------------------------------------ registrar interação

    private async Task<long> TipoAsync(HttpClient http)
        => IdDe((await ListaAsync(http, "/odata/TiposInteracao?$orderby=Ordem")).First());

    private static object Corpo(long? tipo, string? texto, DateTime? quando = null)
        => new { tipoInteracaoId = tipo, dataHora = quando ?? DateTime.UtcNow.AddMinutes(-30), texto };

    private async Task<List<JsonElement>> InteracoesNaTimelineAsync(HttpClient http, string entidade, long registro)
        => await ListaAsync(http, $"/odata/RegistrosAlteracao?$filter=EntidadeAlvo eq '{entidade}' and RegistroId eq {registro} and Acao eq 'Interacao'&$orderby=Id");

    [Fact]
    public async Task Interacao_manual_aparece_na_timeline_com_o_tipo_e_o_texto()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        var negocio = await NovoNegocioAsync(C.Ana);
        var tipo = await TipoAsync(ana);

        var resp = await ana.PostAsJsonAsync($"/api/negocios/{negocio}/interacoes", Corpo(tipo, "  Visita ao cliente.\nFalamos do contrato.  "));
        await EsperarAsync(resp, HttpStatusCode.Created);
        var criada = await LerJsonAsync(resp);
        Assert.Equal("Visita ao cliente.\nFalamos do contrato.", Prop(criada, "texto").GetString());

        var linha = Assert.Single(await InteracoesNaTimelineAsync(ana, "Negocio", negocio));
        Assert.Equal(tipo, Prop(linha, "TipoInteracaoId").GetInt64());
        Assert.Equal(C.Ana, Prop(linha, "UsuarioId").GetInt64());
        Assert.Equal("Visita ao cliente. Falamos do contrato.", Prop(linha, "Titulo").GetString());
        Assert.Contains("Falamos do contrato", Prop(linha, "DadosDepois").GetString());
    }

    [Fact]
    public async Task Interacao_vale_para_cliente_e_recusa_dados_invalidos()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var tipo = await TipoAsync(admin);
        var rota = $"/api/clientes/{C.ClienteA}/interacoes";

        await EsperarAsync(await admin.PostAsJsonAsync(rota, Corpo(tipo, "Ligação feita.")), HttpStatusCode.Created);
        // Sem tipo, usa o padrão da empresa.
        await EsperarAsync(await admin.PostAsJsonAsync(rota, Corpo(null, "Sem tipo escolhido.")), HttpStatusCode.Created);

        await EsperarAsync(await admin.PostAsJsonAsync(rota, Corpo(tipo, "   ")), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsJsonAsync(rota, Corpo(tipo, new string('a', 4001))), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsJsonAsync(rota, Corpo(tipo, "No futuro.", DateTime.UtcNow.AddDays(2))), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsJsonAsync(rota, Corpo(long.MaxValue, "Tipo que não existe.")), HttpStatusCode.UnprocessableEntity);
        // Tipo inativo não pode ser escolhido.
        var inativo = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var t = new TipoInteracao { EmpresaId = C.EmpresaA, Nome = Unico("Tipo inativo"), Ativo = false };
            db.TiposInteracao.Add(t);
            await db.SaveChangesAsync();
            return t.Id;
        });
        await EsperarAsync(await admin.PostAsJsonAsync(rota, Corpo(inativo, "Tipo inativo.")), HttpStatusCode.UnprocessableEntity);
        // Registro que não existe.
        await EsperarAsync(await admin.PostAsJsonAsync("/api/contatos/999999999/interacoes", Corpo(tipo, "x")), HttpStatusCode.NotFound);
        // Texto com script é barrado pela sanitização.
        await EsperarAsync(await admin.PostAsJsonAsync(rota, Corpo(tipo, "<script>alert(1)</script>")), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsJsonAsync(rota, Corpo(tipo, "<img src=x onerror=alert(1)>")), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Interacao_so_o_autor_ou_o_administrador_edita_e_exclui()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var negocio = await NovoNegocioAsync(C.Ana);
        var tipo = await TipoAsync(ana);
        var rota = $"/api/negocios/{negocio}/interacoes";

        // Ana edita a dela; o administrador edita e exclui a de qualquer um.
        var deAna = IdDe(await LerJsonAsync(await EsperarCriadaAsync(ana.PostAsJsonAsync(rota, Corpo(tipo, "Primeiro texto.")))));
        var editada = await ana.PutAsJsonAsync($"{rota}/{deAna}", Corpo(tipo, "Texto corrigido."));
        await EsperarAsync(editada, HttpStatusCode.OK);
        Assert.Equal("Texto corrigido.", Prop(await LerJsonAsync(editada), "texto").GetString());
        await EsperarAsync(await admin.PutAsJsonAsync($"{rota}/{deAna}", Corpo(tipo, "Revisado pelo admin.")), HttpStatusCode.OK);

        // Ana não mexe na interação do administrador, mesmo podendo editar o negócio.
        var doAdmin = IdDe(await LerJsonAsync(await EsperarCriadaAsync(admin.PostAsJsonAsync(rota, Corpo(tipo, "Nota do admin.")))));
        await EsperarAsync(await ana.PutAsJsonAsync($"{rota}/{doAdmin}", Corpo(tipo, "Tentativa.")), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.DeleteAsync($"{rota}/{doAdmin}"), HttpStatusCode.Forbidden);
        Assert.Equal(2, (await InteracoesNaTimelineAsync(admin, "Negocio", negocio)).Count);

        await EsperarAsync(await ana.DeleteAsync($"{rota}/{deAna}"), HttpStatusCode.NoContent);
        await EsperarAsync(await admin.DeleteAsync($"{rota}/{doAdmin}"), HttpStatusCode.NoContent);
        Assert.Empty(await InteracoesNaTimelineAsync(admin, "Negocio", negocio));
        await EsperarAsync(await admin.DeleteAsync($"{rota}/{doAdmin}"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Interacao_exige_ver_o_registro_e_nao_mexe_em_registro_de_automacao_nem_de_outro_registro()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var caio = await ComoAsync(Cenario.EmailCaio);
        var negocio = await NovoNegocioAsync(C.Ana);
        var outro = await NovoNegocioAsync(C.Ana);
        var tipo = await TipoAsync(admin);

        // Quem não vê o negócio não registra nele.
        var barrado = await caio.PostAsJsonAsync($"/api/negocios/{negocio}/interacoes", Corpo(tipo, "Não deveria."));
        Assert.True(barrado.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Forbidden, $"veio {(int)barrado.StatusCode}");

        // Linha de automação (ou de outro registro) não é editável por esta rota.
        var automacao = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var r = new RegistroAlteracao { EmpresaId = C.EmpresaA, Usuario = "Automação", Acao = "AutomacaoExecutada", EntidadeAlvo = EntidadeAlvo.Negocio, RegistroId = negocio, Titulo = "x" };
            db.RegistrosAlteracao.Add(r);
            await db.SaveChangesAsync();
            return r.Id;
        });
        await EsperarAsync(await admin.PutAsJsonAsync($"/api/negocios/{negocio}/interacoes/{automacao}", Corpo(tipo, "x")), HttpStatusCode.NotFound);
        await EsperarAsync(await admin.DeleteAsync($"/api/negocios/{negocio}/interacoes/{automacao}"), HttpStatusCode.NotFound);

        var manual = IdDe(await LerJsonAsync(await EsperarCriadaAsync(admin.PostAsJsonAsync($"/api/negocios/{negocio}/interacoes", Corpo(tipo, "Minha")))));
        await EsperarAsync(await admin.DeleteAsync($"/api/negocios/{outro}/interacoes/{manual}"), HttpStatusCode.NotFound);
    }

    private static async Task<HttpResponseMessage> EsperarCriadaAsync(Task<HttpResponseMessage> chamada)
    {
        var resp = await chamada;
        await EsperarAsync(resp, HttpStatusCode.Created);
        return resp;
    }
}
