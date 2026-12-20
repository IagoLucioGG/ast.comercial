using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AST.Comercial.Application.IntegracoesProntas;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using AST.Comercial.Infrastructure.Integracoes;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Destinos falsos dos REST hooks: guarda o que seria enviado e responde com o status escolhido pelo teste.</summary>
public sealed class DestinosHookFalsos : IFabricaHttpDestino
{
    public sealed record Requisicao(string Url, Dictionary<string, string> Cabecalhos, string Corpo);

    public ConcurrentQueue<Requisicao> Recebidas { get; } = new();
    /// <summary>Status por URL (padrão 200).</summary>
    public ConcurrentDictionary<string, HttpStatusCode> Respostas { get; } = new();

    public HttpMessageHandler CriarHandler() => new Falso(this);

    public List<Requisicao> Para(string url) => [.. Recebidas.Where(r => r.Url == url)];

    private sealed class Falso(DestinosHookFalsos pai) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            var cab = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
            var corpo = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            pai.Recebidas.Enqueue(new Requisicao(url, cab, corpo));
            return new HttpResponseMessage(pai.Respostas.TryGetValue(url, out var s) ? s : HttpStatusCode.OK);
        }
    }
}

/// <summary>
/// Integrações prontas: RD Station (entrada de leads), chaves de API, REST hooks (Zapier, Make, n8n), agenda .ics
/// e deduplicação por usuário de integração. Cada teste cria a própria empresa.
/// </summary>
public class IntegracoesProntasTests(ApiFixture api) : TesteApi(api)
{
    private const string Cnpj1 = "11.222.333/0001-81";
    private const string Cnpj2 = "11.444.777/0001-61";

    private sealed record Ambiente(long EmpresaId, HttpClient Admin, long AdminId, long VendedorId, long Funil, long Etapa, long Etiqueta, long PerfilAdmin, long PerfilVisualizador);

    private async Task<Ambiente> NovoAmbienteAsync(string? fuso = null)
    {
        var email = $"admin-{Guid.NewGuid():N}@integracoes.teste";
        long adminId = 0, vendedorId = 0, funil = 0, etapa = 0, etiqueta = 0, perfilAdmin = 0, perfilVisualizador = 0;
        var empresaId = await Api.NoBancoAsync(0, async db =>
        {
            var empresa = new Empresa { Nome = Unico("Empresa integrações"), Ativo = true };
            if (fuso is not null) empresa.FusoHorario = fuso;
            db.Empresas.Add(empresa);
            await db.SaveChangesAsync();
            db.EmpresaIdAtual = empresa.Id;
            Usuario Novo(string nome, string e, PerfilUsuario perfil) => new()
            {
                EmpresaId = empresa.Id, Nome = nome, Email = e, SenhaHash = BCrypt.Net.BCrypt.HashPassword(ApiFixture.SenhaPadrao),
                Tipo = TipoUsuario.Normal, Perfil = perfil, EmailConfirmado = true, Ativo = true,
            };
            var admin = Novo("Admin integrações", email, PerfilUsuario.Administrador);
            var vendedor = Novo("Vendedor integrações", $"vend-{Guid.NewGuid():N}@integracoes.teste", PerfilUsuario.Vendedor);
            db.Usuarios.AddRange(admin, vendedor);
            await db.SaveChangesAsync();
            (adminId, vendedorId) = (admin.Id, vendedor.Id);
            await SeedDados.CriarDadosPadraoEmpresaAsync(db, empresa.Id);
            await SeedPermissoes.SeedAsync(db, empresa.Id);
            var f = await db.Funis.OrderBy(x => x.Id).FirstAsync();
            funil = f.Id;
            etapa = (await db.EtapasFunil.Where(x => x.FunilId == f.Id).OrderBy(x => x.Id).FirstAsync()).Id;
            var etq = new Etiqueta { EmpresaId = empresa.Id, Nome = "RD", Cor = "#ef4444" };
            db.Etiquetas.Add(etq);
            await db.SaveChangesAsync();
            etiqueta = etq.Id;
            perfilAdmin = (await db.PerfisAcesso.FirstAsync(p => p.Padrao && p.Base == PerfilUsuario.Administrador)).Id;
            perfilVisualizador = (await db.PerfisAcesso.FirstAsync(p => p.Padrao && p.Base == PerfilUsuario.Visualizador)).Id;
            return empresa.Id;
        });
        return new Ambiente(empresaId, await Api.ClienteAsync(email), adminId, vendedorId, funil, etapa, etiqueta, perfilAdmin, perfilVisualizador);
    }

    private Task<long> NovoUsuarioIntegracaoAsync(Ambiente a, long perfilAcessoId, bool deduplicar = false, bool ativo = true)
        => Api.NoBancoAsync(a.EmpresaId, async db =>
        {
            var perfil = await db.PerfisAcesso.FirstAsync(p => p.Id == perfilAcessoId);
            var u = new Usuario
            {
                EmpresaId = a.EmpresaId, Nome = Unico("Integração"), Email = $"integ-{Guid.NewGuid():N}@integracoes.teste", Tipo = TipoUsuario.Integracao,
                Perfil = perfil.Administrador ? PerfilUsuario.Administrador : perfil.Base, PerfilAcessoId = perfilAcessoId, EmailConfirmado = true,
                Ativo = ativo, DeduplicarCriacao = deduplicar, TokenIntegracao = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            };
            db.Usuarios.Add(u);
            await db.SaveChangesAsync();
            return u.Id;
        });

    /// <summary>Cria a chave pela API do administrador e devolve (id, valor).</summary>
    private async Task<(long Id, string Valor)> NovaChaveAsync(Ambiente a, long usuarioIntegracaoId, string? nome = null)
    {
        var json = await CriarAsync(a.Admin, "/api/integracoes-prontas/chaves-api", new { nome = nome ?? Unico("Zapier"), usuarioId = usuarioIntegracaoId });
        return (Prop(Prop(json, "chave"), "id").GetInt64(), Prop(json, "valor").GetString()!);
    }

    private HttpClient ComChave(string chave)
    {
        var http = Api.ClienteAnonimo();
        http.DefaultRequestHeaders.Add("X-Api-Key", chave);
        return http;
    }

    // ================================================================== RD Station

    private static object EntradaRd(Ambiente a, string nome, object? mapeamento = null, object? extra = null)
    {
        var d = new Dictionary<string, object?>
        {
            ["nome"] = nome, ["funilId"] = a.Funil, ["etapaId"] = a.Etapa, ["responsavelId"] = a.AdminId, ["etiquetaId"] = a.Etiqueta,
            ["duplicados"] = "UsarExistente", ["mapeamento"] = mapeamento,
        };
        if (extra is not null)
            foreach (var p in JsonSerializer.SerializeToElement(extra).EnumerateObject()) d[p.Name] = p.Value;
        return d;
    }

    private async Task<(long Id, string Token)> NovaConexaoRdAsync(Ambiente a, object? mapeamento = null, object? extra = null)
    {
        var json = await CriarAsync(a.Admin, "/api/integracoes-prontas/rd-station", EntradaRd(a, Unico("RD"), mapeamento, extra));
        return (IdDe(json), Prop(json, "token").GetString()!);
    }

    private static object Lead(string uuid, string email, string nome = "Maria Souza", string empresa = "Padaria Pão Quente", string conversao = "formulario-site",
        string criada = "2026-03-10T12:00:00.000-03:00", object? customFields = null)
        => new
        {
            leads = new[]
            {
                new Dictionary<string, object?>
                {
                    ["id"] = "123", ["uuid"] = uuid, ["email"] = email, ["name"] = nome, ["company"] = empresa, ["job_title"] = "Gerente",
                    ["personal_phone"] = "(11) 99999-1234", ["city"] = "São Paulo", ["state"] = "SP", ["tags"] = new[] { "quente", "site" },
                    ["custom_fields"] = customFields ?? new { cf_segmento = "Alimentos" },
                    ["last_conversion"] = new { content = new { identifier = conversao }, created_at = criada, source = "Site" },
                },
            },
        };

    [Fact]
    public async Task Rd_cria_cliente_contato_negocio_e_nota_com_o_mapeamento()
    {
        var a = await NovoAmbienteAsync();
        var campoId = await Api.NoBancoAsync(a.EmpresaId, async db =>
        {
            var c = new Campo { EmpresaId = a.EmpresaId, Nome = "Segmento", Tipo = TipoCampo.Texto, EntidadeAlvo = EntidadeAlvo.Cliente, Visivel = true, Ativo = true };
            c.GerarChave();
            db.Campos.Add(c);
            await db.SaveChangesAsync();
            return c.Id;
        });
        var (_, token) = await NovaConexaoRdAsync(a, new object[]
        {
            new { origem = "name", destino = "PessoaContato.Nome" }, new { origem = "email", destino = "PessoaContato.Email" },
            new { origem = "personal_phone", destino = "PessoaContato.Telefone" }, new { origem = "job_title", destino = "PessoaContato.Cargo" },
            new { origem = "company", destino = "Cliente.Nome" }, new { origem = "city", destino = "Cliente.Cidade" },
            new { origem = "custom_fields.cf_segmento", destino = $"Campo.{campoId}" },
        });

        var resp = await Api.ClienteAnonimo().PostAsJsonAsync($"/api/publico/rd-station/{token}", Lead("uuid-1", "maria@padaria.com.br"));
        await EsperarAsync(resp, HttpStatusCode.OK);
        var corpo = await LerJsonAsync(resp);
        Assert.Equal(1, Prop(corpo, "criados").GetInt32());

        await Api.NoBancoAsync(a.EmpresaId, async db =>
        {
            var cliente = await db.Clientes.AsNoTracking().SingleAsync();
            Assert.Equal("Padaria Pão Quente", cliente.Nome);
            Assert.Equal("São Paulo", cliente.Cidade);
            Assert.Equal(a.AdminId, cliente.ResponsavelId);
            var contato = await db.PessoasContato.AsNoTracking().SingleAsync();
            Assert.Equal(("Maria Souza", "maria@padaria.com.br", "Gerente"), (contato.Nome, contato.Email, contato.Cargo));
            Assert.Equal("(11) 99999-1234", contato.Telefone);
            Assert.Equal(cliente.Id, contato.ClienteId);
            var negocio = await db.Negocios.AsNoTracking().SingleAsync();
            Assert.Equal((a.Funil, a.Etapa, cliente.Id, contato.Id, a.AdminId), (negocio.FunilId, negocio.EtapaId, negocio.ClienteId, negocio.PessoaContatoId, negocio.ResponsavelId));
            Assert.True(await db.EtiquetasRegistro.AnyAsync(e => e.EntidadeAlvo == EntidadeAlvo.Negocio && e.RegistroId == negocio.Id && e.EtiquetaId == a.Etiqueta));
            var valor = await db.ValoresCampo.AsNoTracking().SingleAsync(v => v.CampoId == campoId && v.RegistroId == cliente.Id);
            Assert.Equal("Alimentos", valor.ValorTexto);
            var nota = await db.Atividades.AsNoTracking().SingleAsync(x => x.NegocioId == negocio.Id);
            Assert.Contains("formulario-site", nota.Descricao);
            Assert.Contains("Origem: RD Station", nota.Descricao);
            Assert.True(nota.Concluida);
            return true;
        });
    }

    [Fact]
    public async Task Rd_deduplica_por_email_e_por_cnpj_e_cria_so_o_negocio()
    {
        var a = await NovoAmbienteAsync();
        var (_, token) = await NovaConexaoRdAsync(a, new object[]
        {
            new { origem = "name", destino = "PessoaContato.Nome" }, new { origem = "email", destino = "PessoaContato.Email" },
            new { origem = "company", destino = "Cliente.Nome" }, new { origem = "custom_fields.cnpj", destino = "Cliente.Documento" },
        });
        var anonimo = Api.ClienteAnonimo();
        // 1º lead cria tudo; 2º tem outro uuid e o mesmo e-mail (empresa escrita diferente); 3º chega com o mesmo CNPJ e outro e-mail.
        await EsperarAsync(await anonimo.PostAsJsonAsync($"/api/publico/rd-station/{token}", Lead("u-a", "ana@x.com", empresa: "Loja A", customFields: new { cnpj = Cnpj1 })), HttpStatusCode.OK);
        await EsperarAsync(await anonimo.PostAsJsonAsync($"/api/publico/rd-station/{token}", Lead("u-b", "ANA@x.com", empresa: "Loja A Ltda", conversao: "ebook")), HttpStatusCode.OK);
        await EsperarAsync(await anonimo.PostAsJsonAsync($"/api/publico/rd-station/{token}", Lead("u-c", "outro@x.com", nome: "Outro", empresa: "Loja A (matriz)", customFields: new { cnpj = Cnpj1 })), HttpStatusCode.OK);

        await Api.NoBancoAsync(a.EmpresaId, async db =>
        {
            Assert.Equal(1, await db.Clientes.CountAsync());
            Assert.Equal(2, await db.PessoasContato.CountAsync()); // Ana (reaproveitada) e Outro
            Assert.Equal(3, await db.Negocios.CountAsync());
            return true;
        });
    }

    [Fact]
    public async Task Rd_e_idempotente_por_lead_e_conversao()
    {
        var a = await NovoAmbienteAsync();
        var (id, token) = await NovaConexaoRdAsync(a);
        var anonimo = Api.ClienteAnonimo();
        var r1 = await LerJsonAsync(await anonimo.PostAsJsonAsync($"/api/publico/rd-station/{token}", Lead("u-idem", "i@x.com")));
        var r2 = await LerJsonAsync(await anonimo.PostAsJsonAsync($"/api/publico/rd-station/{token}", Lead("u-idem", "i@x.com")));
        Assert.Equal((1, 0), (Prop(r1, "criados").GetInt32(), Prop(r1, "duplicados").GetInt32()));
        Assert.Equal((0, 1), (Prop(r2, "criados").GetInt32(), Prop(r2, "duplicados").GetInt32()));
        // Outra conversão do mesmo lead é um envio novo.
        var r3 = await LerJsonAsync(await anonimo.PostAsJsonAsync($"/api/publico/rd-station/{token}", Lead("u-idem", "i@x.com", conversao: "webinar", criada: "2026-03-11T10:00:00.000-03:00")));
        Assert.Equal(1, Prop(r3, "criados").GetInt32());
        await Api.NoBancoAsync(a.EmpresaId, async db =>
        {
            Assert.Equal(2, await db.Negocios.CountAsync());
            Assert.Equal(2, (await db.ConexoesRdStation.SingleAsync(c => c.Id == id)).TotalRecebidos);
            return true;
        });
    }

    [Fact]
    public async Task Rd_token_errado_ou_conexao_desligada_responde_404_e_formato_invalido_422()
    {
        var a = await NovoAmbienteAsync();
        var (id, token) = await NovaConexaoRdAsync(a);
        var anonimo = Api.ClienteAnonimo();
        await EsperarAsync(await anonimo.PostAsJsonAsync($"/api/publico/rd-station/{new string('x', 43)}", Lead("u-1", "a@x.com")), HttpStatusCode.NotFound);
        await EsperarAsync(await anonimo.PostAsJsonAsync("/api/publico/rd-station/curto", Lead("u-1", "a@x.com")), HttpStatusCode.NotFound);
        await EsperarAsync(await anonimo.PostAsJsonAsync($"/api/publico/rd-station/{token}", new { naoELead = true }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await anonimo.PostAsync($"/api/publico/rd-station/{token}", new StringContent("{ não é json", Encoding.UTF8, "application/json")), HttpStatusCode.BadRequest);
        await EsperarAsync(await a.Admin.PostAsync($"/api/integracoes-prontas/rd-station/{id}/desativar", null), HttpStatusCode.OK);
        await EsperarAsync(await anonimo.PostAsJsonAsync($"/api/publico/rd-station/{token}", Lead("u-1", "a@x.com")), HttpStatusCode.NotFound);
        // Regenerar o token invalida a URL antiga.
        await EsperarAsync(await a.Admin.PostAsync($"/api/integracoes-prontas/rd-station/{id}/ativar", null), HttpStatusCode.OK);
        var novo = Prop(await LerJsonAsync(await a.Admin.PostAsync($"/api/integracoes-prontas/rd-station/{id}/regenerar-token", null)), "token").GetString()!;
        Assert.NotEqual(token, novo);
        await EsperarAsync(await anonimo.PostAsJsonAsync($"/api/publico/rd-station/{token}", Lead("u-1", "a@x.com")), HttpStatusCode.NotFound);
        await EsperarAsync(await anonimo.PostAsJsonAsync($"/api/publico/rd-station/{novo}", Lead("u-1", "a@x.com")), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Rd_rodizio_alterna_os_responsaveis_e_a_configuracao_exige_administrador()
    {
        var a = await NovoAmbienteAsync();
        var (_, token) = await NovaConexaoRdAsync(a, extra: new { responsavelId = (long?)null, usuariosRodizio = new[] { a.AdminId, a.VendedorId } });
        var anonimo = Api.ClienteAnonimo();
        for (var i = 0; i < 4; i++)
            await EsperarAsync(await anonimo.PostAsJsonAsync($"/api/publico/rd-station/{token}", Lead($"u-rod-{i}", $"rod{i}@x.com")), HttpStatusCode.OK);
        var donos = await Api.NoBancoAsync(a.EmpresaId, db => db.Negocios.AsNoTracking().OrderBy(n => n.Id).Select(n => n.ResponsavelId).ToListAsync());
        Assert.Equal([a.AdminId, a.VendedorId, a.AdminId, a.VendedorId], donos);

        var vendedor = await Api.NoBancoAsync(a.EmpresaId, db => db.Usuarios.AsNoTracking().Where(u => u.Id == a.VendedorId).Select(u => u.Email).SingleAsync());
        var comoVendedor = await Api.ClienteAsync(vendedor);
        await EsperarAsync(await comoVendedor.GetAsync("/api/integracoes-prontas/rd-station"), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Rd_valida_funil_etapa_e_mapeamento_na_configuracao()
    {
        var a = await NovoAmbienteAsync();
        var etapaErrada = await Api.NoBancoAsync(a.EmpresaId, db => db.EtapasFunil.Where(e => e.FunilId != a.Funil).Select(e => (long?)e.Id).FirstOrDefaultAsync());
        if (etapaErrada is { } e)
            await EsperarAsync(await a.Admin.PostAsJsonAsync("/api/integracoes-prontas/rd-station", EntradaRd(a, "X", extra: new { etapaId = e })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await a.Admin.PostAsJsonAsync("/api/integracoes-prontas/rd-station", EntradaRd(a, "X", new[] { new { origem = "name", destino = "Cliente.Inexistente" } })), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await a.Admin.PostAsJsonAsync("/api/integracoes-prontas/rd-station", EntradaRd(a, "X", new[] { new { origem = "a[0]", destino = "Cliente.Nome" } })), HttpStatusCode.UnprocessableEntity);
        var campos = await LerJsonAsync(await a.Admin.GetAsync("/api/integracoes-prontas/rd-station/campos"));
        Assert.True(Prop(campos, "origens").GetArrayLength() > 5 && Prop(campos, "destinos").GetArrayLength() > 10);
    }

    // ================================================================== Chaves de API

    [Fact]
    public async Task Chave_de_api_aparece_uma_vez_guarda_so_o_hash_e_autentica_nas_rotas_odata()
    {
        var a = await NovoAmbienteAsync();
        var usuario = await NovoUsuarioIntegracaoAsync(a, a.PerfilAdmin);
        var (id, valor) = await NovaChaveAsync(a, usuario);
        Assert.StartsWith("astk_", valor);

        var lista = await a.Admin.GetStringAsync("/api/integracoes-prontas/chaves-api");
        Assert.DoesNotContain(valor, lista);
        Assert.DoesNotContain("hash", lista, StringComparison.OrdinalIgnoreCase);
        var guardado = await Api.NoBancoAsync(a.EmpresaId, db => db.ChavesApi.AsNoTracking().SingleAsync(c => c.Id == id));
        Assert.NotEqual(valor, guardado.Hash);
        Assert.Equal(64, guardado.Hash.Length);

        using var http = ComChave(valor);
        var cliente = await CriarAsync(http, "/odata/Clientes", new { Nome = Unico("Cliente via chave") });
        var lido = await ListaAsync(http, $"/odata/Clientes?$filter=Id eq {IdDe(cliente)}");
        Assert.Single(lido);
        // O registro fica em nome do usuário de integração, na empresa da chave.
        Assert.Equal(a.EmpresaId, Prop(cliente, "EmpresaId").GetInt64());
        using var errada = ComChave("astk_" + new string('a', 43));
        await EsperarAsync(await errada.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.Unauthorized);
        await EsperarAsync(await Api.ClienteAnonimo().GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Chave_revogada_ou_de_usuario_inativo_e_recusada()
    {
        var a = await NovoAmbienteAsync();
        var usuario = await NovoUsuarioIntegracaoAsync(a, a.PerfilAdmin);
        var (id, valor) = await NovaChaveAsync(a, usuario);
        using var http = ComChave(valor);
        await EsperarAsync(await http.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);
        await EsperarAsync(await a.Admin.DeleteAsync($"/api/integracoes-prontas/chaves-api/{id}"), HttpStatusCode.NoContent);
        await EsperarAsync(await http.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.Unauthorized);

        var inativo = await NovoUsuarioIntegracaoAsync(a, a.PerfilAdmin);
        var (_, valor2) = await NovaChaveAsync(a, inativo);
        await Api.NoBancoAsync(a.EmpresaId, db => db.Usuarios.Where(u => u.Id == inativo).ExecuteUpdateAsync(s => s.SetProperty(u => u.Ativo, false)));
        using var http2 = ComChave(valor2);
        await EsperarAsync(await http2.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.Unauthorized);
        // Só usuário de integração ativo pode ter chave; usuário normal não.
        await EsperarAsync(await a.Admin.PostAsJsonAsync("/api/integracoes-prontas/chaves-api", new { nome = "x", usuarioId = a.VendedorId }), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Chave_respeita_as_permissoes_do_usuario_de_integracao()
    {
        var a = await NovoAmbienteAsync();
        var somenteLeitura = await NovoUsuarioIntegracaoAsync(a, a.PerfilVisualizador);
        var admin = await NovoUsuarioIntegracaoAsync(a, a.PerfilAdmin);
        var (_, chaveLeitura) = await NovaChaveAsync(a, somenteLeitura);
        var (_, chaveAdmin) = await NovaChaveAsync(a, admin);

        using var leitura = ComChave(chaveLeitura);
        await EsperarAsync(await leitura.GetAsync("/odata/Clientes?$top=1"), HttpStatusCode.OK);
        var negado = await EsperarAsync(await leitura.PostAsync("/odata/Clientes", Json(new { Nome = "Não pode" })), HttpStatusCode.Forbidden);
        Assert.Contains("Sem permissão", negado);
        await EsperarAsync(await leitura.GetAsync("/odata/Integracoes?$top=1"), HttpStatusCode.Forbidden);
        await EsperarAsync(await leitura.GetAsync("/api/integracoes-prontas/chaves-api"), HttpStatusCode.Forbidden);

        using var total = ComChave(chaveAdmin);
        await EsperarAsync(await total.PostAsync("/odata/Clientes", Json(new { Nome = Unico("Pode") })), HttpStatusCode.Created);
        await EsperarAsync(await total.GetAsync("/api/integracoes-prontas/chaves-api"), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Chaves_sao_isoladas_por_empresa()
    {
        var a = await NovoAmbienteAsync();
        var b = await NovoAmbienteAsync();
        var usuarioB = await NovoUsuarioIntegracaoAsync(b, b.PerfilAdmin);
        // A empresa A não consegue criar chave para o usuário da empresa B, e a lista de A não mostra as de B.
        await EsperarAsync(await a.Admin.PostAsJsonAsync("/api/integracoes-prontas/chaves-api", new { nome = "x", usuarioId = usuarioB }), HttpStatusCode.UnprocessableEntity);
        var (idB, valorB) = await NovaChaveAsync(b, usuarioB);
        var listaA = await LerJsonAsync(await a.Admin.GetAsync("/api/integracoes-prontas/chaves-api"));
        Assert.Empty(listaA.EnumerateArray());
        await EsperarAsync(await a.Admin.DeleteAsync($"/api/integracoes-prontas/chaves-api/{idB}"), HttpStatusCode.NotFound);
        using var http = ComChave(valorB);
        var cliente = await CriarAsync(http, "/odata/Clientes", new { Nome = Unico("Cliente B") });
        Assert.Equal(b.EmpresaId, Prop(cliente, "EmpresaId").GetInt64());
    }

    // ================================================================== REST hooks

    private async Task<(HttpClient Http, long UsuarioId)> ClienteComChaveAdminAsync(Ambiente a)
    {
        var usuario = await NovoUsuarioIntegracaoAsync(a, a.PerfilAdmin);
        var (_, valor) = await NovaChaveAsync(a, usuario);
        return (ComChave(valor), usuario);
    }

    [Fact]
    public async Task Hook_assina_dispara_com_hmac_e_cancela()
    {
        var a = await NovoAmbienteAsync();
        var (zap, _) = await ClienteComChaveAdminAsync(a);
        var url = $"https://hooks.exemplo.test/catch/{Guid.NewGuid():N}";

        var criado = await CriarAsync(zap, "/api/hooks", new { evento = "Criado", entidade = "Cliente", url });
        var hookId = IdDe(criado);
        var segredo = Prop(criado, "segredo").GetString()!;
        Assert.True(segredo.Length >= 32);
        Assert.DoesNotContain("segredo", await zap.GetStringAsync("/api/hooks"), StringComparison.OrdinalIgnoreCase);

        var nome = Unico("Cliente hook");
        await EsperarAsync(await a.Admin.PostAsync("/odata/Clientes", Json(new { Nome = nome })), HttpStatusCode.Created);
        Assert.Equal(1, await Api.ProcessarHooksAsync());

        var recebida = Assert.Single(Api.DestinosHook.Para(url));
        Assert.Equal("Cliente.Criado", recebida.Cabecalhos["X-AST-Event"]);
        var timestamp = recebida.Cabecalhos["X-AST-Timestamp"];
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(segredo));
        var esperado = "sha256=" + Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{recebida.Corpo}"))).ToLowerInvariant();
        Assert.Equal(esperado, recebida.Cabecalhos["X-AST-Signature"]);
        Assert.Equal(recebida.Cabecalhos["X-AST-Delivery"], Prop(JsonDocument.Parse(recebida.Corpo).RootElement, "id").GetString());
        var dados = JsonDocument.Parse(recebida.Corpo).RootElement;
        Assert.Equal("Criado", Prop(dados, "evento").GetString());
        Assert.Equal("Cliente", Prop(dados, "entidade").GetString());
        Assert.Equal(nome, Prop(Prop(dados, "dados"), "nome").GetString());
        Assert.False(Prop(dados, "dados").EnumerateObject().Any(p => p.Name == "empresaId"), "o corpo não deve levar a empresa");

        // Outro evento (Editado) não dispara este hook.
        Assert.Equal(0, await Api.ProcessarHooksAsync());

        await EsperarAsync(await zap.DeleteAsync($"/api/hooks/{hookId}"), HttpStatusCode.NoContent);
        await EsperarAsync(await zap.DeleteAsync($"/api/hooks/{hookId}"), HttpStatusCode.NotFound);
        await EsperarAsync(await a.Admin.PostAsync("/odata/Clientes", Json(new { Nome = Unico("Depois do cancelamento") })), HttpStatusCode.Created);
        Assert.Equal(0, await Api.ProcessarHooksAsync());
        Assert.Single(Api.DestinosHook.Para(url));
    }

    [Theory]
    [InlineData("http://localhost/hook")]
    [InlineData("http://127.0.0.1:8080/hook")]
    [InlineData("http://10.0.0.5/hook")]
    [InlineData("https://192.168.1.10/hook")]
    [InlineData("http://169.254.169.254/latest/meta-data")]
    [InlineData("http://[::1]/hook")]
    [InlineData("http://servidor.internal/hook")]
    [InlineData("ftp://hooks.exemplo.test/hook")]
    [InlineData("https://usuario:senha@hooks.exemplo.test/hook")]
    public async Task Hook_recusa_destino_interno_ou_invalido(string url)
    {
        var a = await NovoAmbienteAsync();
        var (zap, _) = await ClienteComChaveAdminAsync(a);
        var erro = await EsperarAsync(await zap.PostAsJsonAsync("/api/hooks", new { evento = "Criado", entidade = "Cliente", url }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Destino recusado", erro);
    }

    [Fact]
    public async Task Hook_valida_evento_e_so_o_dono_ou_o_admin_cancela()
    {
        var a = await NovoAmbienteAsync();
        var (zap1, _) = await ClienteComChaveAdminAsync(a);
        // Quem não é administrador só enxerga e cancela as próprias assinaturas.
        var emailVendedor = await Api.NoBancoAsync(a.EmpresaId, db => db.Usuarios.AsNoTracking().Where(u => u.Id == a.VendedorId).Select(u => u.Email).SingleAsync());
        var zap2 = await Api.ClienteAsync(emailVendedor);
        var url = $"https://hooks.exemplo.test/catch/{Guid.NewGuid():N}";
        await EsperarAsync(await zap1.PostAsJsonAsync("/api/hooks", new { evento = "Inventado", entidade = "Cliente", url }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await zap1.PostAsJsonAsync("/api/hooks", new { evento = "Criado", entidade = "Produto", url }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await zap1.PostAsJsonAsync("/api/hooks", new { evento = "Concluido", entidade = "Atividade", url }), HttpStatusCode.Created);
        var id = IdDe(await CriarAsync(zap1, "/api/hooks", new { evento = "EtapaMudou", entidade = "negocio", url }));

        await EsperarAsync(await zap2.DeleteAsync($"/api/hooks/{id}"), HttpStatusCode.NotFound);
        Assert.Empty((await LerJsonAsync(await zap2.GetAsync("/api/hooks"))).EnumerateArray());
        await EsperarAsync(await a.Admin.DeleteAsync($"/api/integracoes-prontas/hooks/{id}"), HttpStatusCode.NoContent);
        Assert.Single((await LerJsonAsync(await zap1.GetAsync("/api/hooks"))).EnumerateArray());
    }

    [Fact]
    public async Task Hook_repete_com_espera_e_registra_a_falha()
    {
        var a = await NovoAmbienteAsync();
        var (zap, _) = await ClienteComChaveAdminAsync(a);
        var url = $"https://hooks.exemplo.test/falha/{Guid.NewGuid():N}";
        Api.DestinosHook.Respostas[url] = HttpStatusCode.InternalServerError;
        var hookId = IdDe(await CriarAsync(zap, "/api/hooks", new { evento = "Criado", entidade = "Cliente", url }));
        await EsperarAsync(await a.Admin.PostAsync("/odata/Clientes", Json(new { Nome = Unico("Cliente falha") })), HttpStatusCode.Created);

        Assert.Equal(1, await Api.ProcessarHooksAsync());
        var entrega = await Api.NoBancoAsync(a.EmpresaId, db => db.EntregasHook.AsNoTracking().SingleAsync(e => e.AssinaturaHookId == hookId));
        Assert.Equal((StatusEntregaHook.Pendente, 1, 500), (entrega.Status, entrega.Tentativas, entrega.UltimoStatusHttp));
        Assert.Contains("500", entrega.UltimoErro);
        Assert.True(entrega.ProximaTentativaEm > DateTime.UtcNow.AddSeconds(30)); // espera antes de repetir
        Assert.Equal(0, await Api.ProcessarHooksAsync());

        // Vence a espera: a entrega destino volta a responder 200 e sai.
        Api.DestinosHook.Respostas[url] = HttpStatusCode.OK;
        await Api.NoBancoAsync(a.EmpresaId, db => db.EntregasHook.IgnoreQueryFilters().Where(e => e.Id == entrega.Id).ExecuteUpdateAsync(s => s.SetProperty(e => e.ProximaTentativaEm, DateTime.UtcNow.AddSeconds(-1))));
        Assert.Equal(1, await Api.ProcessarHooksAsync());
        var enviada = await Api.NoBancoAsync(a.EmpresaId, db => db.EntregasHook.AsNoTracking().SingleAsync(e => e.Id == entrega.Id));
        Assert.Equal((StatusEntregaHook.Enviada, 2), (enviada.Status, enviada.Tentativas));
        Assert.Equal(entrega.Identificador.ToString(), Api.DestinosHook.Para(url).Last().Cabecalhos["X-AST-Delivery"]);

        // Destino que nunca responde bem: depois de 6 tentativas a entrega fica como falha.
        var url2 = $"https://hooks.exemplo.test/falha/{Guid.NewGuid():N}";
        Api.DestinosHook.Respostas[url2] = HttpStatusCode.BadGateway;
        var hook2 = IdDe(await CriarAsync(zap, "/api/hooks", new { evento = "Criado", entidade = "Cliente", url = url2 }));
        await EsperarAsync(await a.Admin.PostAsync("/odata/Clientes", Json(new { Nome = Unico("Cliente falha 2") })), HttpStatusCode.Created);
        for (var i = 0; i < EntregadorHooks.MaxTentativas; i++)
        {
            await Api.NoBancoAsync(a.EmpresaId, db => db.EntregasHook.IgnoreQueryFilters().Where(e => e.AssinaturaHookId == hook2 && e.Status == StatusEntregaHook.Pendente)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.ProximaTentativaEm, DateTime.UtcNow.AddSeconds(-1))));
            await Api.ProcessarHooksAsync();
        }
        var falhou = await Api.NoBancoAsync(a.EmpresaId, db => db.EntregasHook.AsNoTracking().SingleAsync(e => e.AssinaturaHookId == hook2));
        Assert.Equal((StatusEntregaHook.Falhou, EntregadorHooks.MaxTentativas, 502), (falhou.Status, falhou.Tentativas, falhou.UltimoStatusHttp));
        var entregas = await LerJsonAsync(await a.Admin.GetAsync($"/api/integracoes-prontas/hooks/{hook2}/entregas"));
        Assert.Equal("Falhou", Prop(entregas[0], "status").GetString());
    }

    [Fact]
    public async Task Hook_cancelado_pelo_destino_com_410()
    {
        var a = await NovoAmbienteAsync();
        var (zap, _) = await ClienteComChaveAdminAsync(a);
        var url = $"https://hooks.exemplo.test/gone/{Guid.NewGuid():N}";
        Api.DestinosHook.Respostas[url] = HttpStatusCode.Gone;
        var hookId = IdDe(await CriarAsync(zap, "/api/hooks", new { evento = "Criado", entidade = "Cliente", url }));
        await EsperarAsync(await a.Admin.PostAsync("/odata/Clientes", Json(new { Nome = Unico("Cliente 410") })), HttpStatusCode.Created);
        await Api.ProcessarHooksAsync();
        Assert.Empty((await LerJsonAsync(await zap.GetAsync("/api/hooks"))).EnumerateArray());
        Assert.False((await Api.NoBancoAsync(a.EmpresaId, db => db.AssinaturasHook.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == hookId))).Ativo);
    }

    [Fact]
    public async Task Hook_dispara_para_eventos_de_negocio_e_atividade_e_a_chave_revogada_cancela_as_assinaturas()
    {
        var a = await NovoAmbienteAsync();
        var usuario = await NovoUsuarioIntegracaoAsync(a, a.PerfilAdmin);
        var (chaveId, valor) = await NovaChaveAsync(a, usuario);
        using var zap = ComChave(valor);
        var url = $"https://hooks.exemplo.test/multi/{Guid.NewGuid():N}";
        await CriarAsync(zap, "/api/hooks", new { evento = "Criado", entidade = "Negocio", url });
        await CriarAsync(zap, "/api/hooks", new { evento = "Concluido", entidade = "Atividade", url });

        var clienteId = IdDe(await CriarAsync(a.Admin, "/odata/Clientes", new { Nome = Unico("Cliente multi") }));
        var negocio = await CriarAsync(a.Admin, "/odata/Negocios", new { Titulo = "Negócio do hook", ClienteId = clienteId, FunilId = a.Funil, EtapaId = a.Etapa });
        var atividade = await CriarAsync(a.Admin, "/odata/Atividades", new { Titulo = "Ligar", ClienteId = clienteId, DataVencimento = DateTime.UtcNow.AddDays(1) });
        await EsperarAsync(await a.Admin.PostAsync($"/odata/Atividades({IdDe(atividade)})/Concluir", null), HttpStatusCode.NoContent);
        Assert.Equal(2, await Api.ProcessarHooksAsync());
        var eventos = Api.DestinosHook.Para(url).Select(r => r.Cabecalhos["X-AST-Event"]).Order().ToList();
        Assert.Equal(["Atividade.Concluido", "Negocio.Criado"], eventos);
        var corpoNegocio = JsonDocument.Parse(Api.DestinosHook.Para(url).First(r => r.Cabecalhos["X-AST-Event"] == "Negocio.Criado").Corpo).RootElement;
        Assert.Equal(IdDe(negocio), Prop(corpoNegocio, "registroId").GetInt64());
        Assert.Equal("Negócio do hook", Prop(Prop(corpoNegocio, "dados"), "titulo").GetString());

        // Revogar a chave cancela as assinaturas feitas com ela.
        await EsperarAsync(await a.Admin.DeleteAsync($"/api/integracoes-prontas/chaves-api/{chaveId}"), HttpStatusCode.NoContent);
        await CriarAsync(a.Admin, "/odata/Negocios", new { Titulo = "Depois da revogação", ClienteId = clienteId, FunilId = a.Funil, EtapaId = a.Etapa });
        Assert.Equal(0, await Api.ProcessarHooksAsync());
    }

    [Fact]
    public async Task Hook_amostra_traz_lista_com_o_corpo_de_exemplo_e_o_catalogo_de_eventos()
    {
        var a = await NovoAmbienteAsync();
        var (zap, _) = await ClienteComChaveAdminAsync(a);
        // Sem registros: modelo vazio; com registro: o último.
        var vazia = await LerJsonAsync(await zap.GetAsync("/api/hooks/amostra/Negocio/Criado"));
        Assert.Equal(1, vazia.GetArrayLength());
        Assert.True(Prop(vazia[0], "amostra").GetBoolean());
        Assert.True(Prop(vazia[0], "dados").TryGetProperty("titulo", out _));
        var nome = Unico("Cliente amostra");
        await CriarAsync(a.Admin, "/odata/Clientes", new { Nome = nome });
        var cheia = await LerJsonAsync(await zap.GetAsync("/api/hooks/amostra/Cliente/Criado"));
        Assert.Equal(nome, Prop(Prop(cheia[0], "dados"), "nome").GetString());
        await EsperarAsync(await zap.GetAsync("/api/hooks/amostra/Cliente/Inventado"), HttpStatusCode.UnprocessableEntity);
        var eventos = await LerJsonAsync(await zap.GetAsync("/api/hooks/eventos"));
        Assert.Contains(eventos.EnumerateArray(), e => Prop(e, "entidade").GetString() == "Negocio" && Prop(e, "evento").GetString() == "EtapaMudou");
    }

    // ================================================================== Agenda .ics

    private Task<long> NovaAtividadeAsync(Ambiente a, long? responsavel, string titulo, DateTime? vencimento, bool concluida = false, DateTime? concluidaEm = null, string? descricao = null)
        => Api.NoBancoAsync(a.EmpresaId, async db =>
        {
            var x = new Atividade
            {
                EmpresaId = a.EmpresaId, Titulo = titulo, DataVencimento = vencimento, ResponsavelId = responsavel, Concluida = concluida,
                ConcluidaEm = concluidaEm, Descricao = descricao,
            };
            db.Atividades.Add(x);
            await db.SaveChangesAsync();
            return x.Id;
        });

    private static string[] Linhas(string ics) => ics.Split("\r\n");

    [Fact]
    public async Task Agenda_ics_e_valido_traz_so_as_atividades_do_dono_e_o_token_revogado_da_404()
    {
        var a = await NovoAmbienteAsync();
        var agora = DateTime.UtcNow;
        var aberta = await NovaAtividadeAsync(a, a.AdminId, "Reunião, com acento; e vírgula", agora.AddDays(2), descricao: "Linha 1\nLinha 2");
        var atrasada = await NovaAtividadeAsync(a, a.AdminId, "Atrasada", agora.AddDays(-5));
        var concluidaRecente = await NovaAtividadeAsync(a, a.AdminId, "Concluída recente", agora.AddDays(-12), true, agora.AddDays(-10));
        var concluidaAntiga = await NovaAtividadeAsync(a, a.AdminId, "Concluída antiga", agora.AddDays(-50), true, agora.AddDays(-40));
        var semData = await NovaAtividadeAsync(a, a.AdminId, "Sem data", null);
        var doOutro = await NovaAtividadeAsync(a, a.VendedorId, "Do vendedor", agora.AddDays(1));
        var tituloLongo = await NovaAtividadeAsync(a, a.AdminId, "Título muito longo " + string.Concat(Enumerable.Repeat("áéíóú ", 30)), agora.AddDays(3));

        Assert.False((await LerJsonAsync(await a.Admin.GetAsync("/api/minha-agenda"))).GetProperty("ativo").GetBoolean());
        var link = await LerJsonAsync(await a.Admin.PostAsync("/api/minha-agenda", null));
        var caminho = Prop(link, "caminho").GetString()!;
        Assert.EndsWith(".ics", caminho);
        Assert.Equal(caminho, Prop(await LerJsonAsync(await a.Admin.GetAsync("/api/minha-agenda")), "caminho").GetString());

        var resp = await Api.ClienteAnonimo().GetAsync(caminho);
        await EsperarAsync(resp, HttpStatusCode.OK);
        Assert.StartsWith("text/calendar", resp.Content.Headers.ContentType!.ToString());
        var ics = await resp.Content.ReadAsStringAsync();

        Assert.StartsWith("BEGIN:VCALENDAR\r\nVERSION:2.0\r\n", ics);
        Assert.EndsWith("END:VCALENDAR\r\n", ics);
        Assert.DoesNotContain("\n", ics.Replace("\r\n", ""));
        Assert.All(Linhas(ics), l => Assert.True(Encoding.UTF8.GetByteCount(l) <= 75, $"linha com mais de 75 octetos: {l}"));
        string Uid(long id) => $"UID:atividade-{a.EmpresaId}-{id}@astcomercial";
        foreach (var id in new[] { aberta, atrasada, concluidaRecente, tituloLongo }) Assert.Contains(Uid(id), ics);
        foreach (var id in new[] { concluidaAntiga, semData, doOutro }) Assert.DoesNotContain(Uid(id), ics);
        Assert.Equal(4, Regex.Matches(ics, "BEGIN:VEVENT").Count);
        Assert.Equal(Regex.Matches(ics, "BEGIN:VEVENT").Count, Regex.Matches(ics, "END:VEVENT").Count);
        Assert.Contains("SUMMARY:Reunião\\, com acento\\; e vírgula", ics);
        Assert.Contains("DESCRIPTION:Linha 1\\nLinha 2", ics);
        Assert.Contains("SUMMARY:✓ Concluída recente", ics);
        Assert.Contains("BEGIN:VTIMEZONE", ics);
        Assert.Matches(@"DTSTART;TZID=America/Sao_Paulo:\d{8}T\d{6}", ics);
        Assert.Contains("X-WR-TIMEZONE:America/Sao_Paulo", ics);

        // Gerar de novo troca o link: o antigo some.
        var novo = Prop(await LerJsonAsync(await a.Admin.PostAsync("/api/minha-agenda", null)), "caminho").GetString()!;
        Assert.NotEqual(caminho, novo);
        await EsperarAsync(await Api.ClienteAnonimo().GetAsync(caminho), HttpStatusCode.NotFound);
        await EsperarAsync(await Api.ClienteAnonimo().GetAsync(novo), HttpStatusCode.OK);
        await EsperarAsync(await a.Admin.DeleteAsync("/api/minha-agenda"), HttpStatusCode.NoContent);
        await EsperarAsync(await Api.ClienteAnonimo().GetAsync(novo), HttpStatusCode.NotFound);
        await EsperarAsync(await Api.ClienteAnonimo().GetAsync("/api/publico/agenda/token-que-nao-existe-123456.ics"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Agenda_aplica_o_fuso_da_conta()
    {
        var a = await NovoAmbienteAsync("Asia/Tokyo");
        // 12:00 UTC de 10/03/2026 = 21:00 em Tóquio (UTC+9).
        await NovaAtividadeAsync(a, a.AdminId, "Horário no fuso", new DateTime(2026, 3, 10, 12, 0, 0, DateTimeKind.Utc));
        var caminho = Prop(await LerJsonAsync(await a.Admin.PostAsync("/api/minha-agenda", null)), "caminho").GetString()!;
        var ics = await Api.ClienteAnonimo().GetStringAsync(caminho);
        Assert.Contains("DTSTART;TZID=Asia/Tokyo:20260310T210000", ics);
        Assert.Contains("DTEND;TZID=Asia/Tokyo:20260310T213000", ics);
        Assert.Contains("TZID:Asia/Tokyo", ics);
        Assert.Contains("TZOFFSETTO:+0900", ics);
    }

    [Fact]
    public async Task Atividade_individual_vira_ics_com_link_para_o_registro()
    {
        var a = await NovoAmbienteAsync();
        var id = await NovaAtividadeAsync(a, a.AdminId, "Enviar proposta", DateTime.UtcNow.AddDays(1), descricao: "Falar com o decisor");
        var semData = await NovaAtividadeAsync(a, a.AdminId, "Sem data", null);
        var resp = await a.Admin.GetAsync($"/api/atividades/{id}/ics");
        await EsperarAsync(resp, HttpStatusCode.OK);
        Assert.StartsWith("text/calendar", resp.Content.Headers.ContentType!.ToString());
        Assert.Equal($"atividade-{id}.ics", resp.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        var ics = await resp.Content.ReadAsStringAsync();
        Assert.Contains("SUMMARY:Enviar proposta", ics);
        Assert.Contains("Falar com o decisor", ics);
        Assert.Contains($"UID:atividade-{a.EmpresaId}-{id}@astcomercial", ics);
        await EsperarAsync(await a.Admin.GetAsync($"/api/atividades/{semData}/ics"), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await a.Admin.GetAsync("/api/atividades/999999999/ics"), HttpStatusCode.NotFound);
        await EsperarAsync(await Api.ClienteAnonimo().GetAsync($"/api/atividades/{id}/ics"), HttpStatusCode.Unauthorized);
    }

    // ================================================================== Deduplicação do usuário de integração

    [Fact]
    public async Task Usuario_de_integracao_com_deduplicacao_reaproveita_cliente_e_contato()
    {
        var a = await NovoAmbienteAsync();
        var ligado = await NovoUsuarioIntegracaoAsync(a, a.PerfilAdmin, deduplicar: true);
        var desligado = await NovoUsuarioIntegracaoAsync(a, a.PerfilAdmin, deduplicar: false);
        using var comDedup = ComChave((await NovaChaveAsync(a, ligado)).Valor);
        using var semDedup = ComChave((await NovaChaveAsync(a, desligado)).Valor);
        var email = $"dup-{Guid.NewGuid():N}@cliente.com";

        // Ligado: mesmo CNPJ (com máscara diferente) ou mesmo e-mail devolvem o cliente existente.
        var c1 = await CriarAsync(comDedup, "/odata/Clientes", new { Nome = Unico("Cliente D"), Documento = Cnpj2, Email = email });
        var c2 = await CriarAsync(comDedup, "/odata/Clientes", new { Nome = "Outro nome", Documento = "11444777000161" });
        var c3 = await CriarAsync(comDedup, "/odata/Clientes", new { Nome = "Mais um nome", Email = email.ToUpperInvariant() });
        Assert.Equal(IdDe(c1), IdDe(c2));
        Assert.Equal(IdDe(c1), IdDe(c3));
        var clienteId = IdDe(c1);
        var p1 = await CriarAsync(comDedup, "/odata/PessoasContato", new { Nome = "Contato D", Email = "contato@dup.com", ClienteId = clienteId });
        var p2 = await CriarAsync(comDedup, "/odata/PessoasContato", new { Nome = "Contato D2", Email = "CONTATO@dup.com", ClienteId = clienteId });
        Assert.Equal(IdDe(p1), IdDe(p2));
        var p3 = await CriarAsync(comDedup, "/odata/PessoasContato", new { Nome = "Contato novo", Email = "novo@dup.com", ClienteId = clienteId });
        Assert.NotEqual(IdDe(p1), IdDe(p3));

        // Desligado (padrão): cada criação gera um registro novo para o mesmo e-mail; o mesmo CNPJ continua bloqueado como sempre.
        var emailSem = $"sem-{Guid.NewGuid():N}@cliente.com";
        var s1 = await CriarAsync(semDedup, "/odata/Clientes", new { Nome = Unico("Cliente S"), Email = emailSem });
        var s2 = await CriarAsync(semDedup, "/odata/Clientes", new { Nome = Unico("Cliente S"), Email = emailSem });
        Assert.NotEqual(IdDe(s1), IdDe(s2));
        await EsperarAsync(await semDedup.PostAsync("/odata/Clientes", Json(new { Nome = Unico("Cliente CNPJ"), Documento = Cnpj2 })), HttpStatusCode.UnprocessableEntity);
        // Quem não é usuário de integração nunca deduplica (mesmo com a coluna ligada por engano).
        await EsperarAsync(await a.Admin.PostAsync("/odata/Clientes", Json(new { Nome = Unico("Pela tela"), Email = email })), HttpStatusCode.Created);
        Assert.Equal(1, await Api.NoBancoAsync(a.EmpresaId, db => db.Clientes.CountAsync(c => c.Documento != null && c.Documento.Contains("44.777"))));
    }

    [Fact]
    public async Task Opcao_de_deduplicacao_e_gravada_so_para_usuario_de_integracao()
    {
        var a = await NovoAmbienteAsync();
        var criado = await CriarAsync(a.Admin, "/odata/Usuarios", new
        {
            Nome = Unico("Integração API"), Email = $"api-{Guid.NewGuid():N}@integracoes.teste", Tipo = "Integracao", DeduplicarCriacao = true, PerfilAcessoId = a.PerfilVisualizador,
        });
        Assert.True(Prop(criado, "DeduplicarCriacao").GetBoolean());
        var id = IdDe(criado);
        await EsperarAsync(await PatchAsync(a.Admin, $"/odata/Usuarios({id})", new { DeduplicarCriacao = false }), HttpStatusCode.OK);
        Assert.False((await Api.NoBancoAsync(a.EmpresaId, db => db.Usuarios.AsNoTracking().SingleAsync(u => u.Id == id))).DeduplicarCriacao);
        await EsperarAsync(await PatchAsync(a.Admin, $"/odata/Usuarios({id})", new { DeduplicarCriacao = true }), HttpStatusCode.OK);
        var u = await Api.NoBancoAsync(a.EmpresaId, db => db.Usuarios.AsNoTracking().SingleAsync(x => x.Id == id));
        Assert.True(u.DeduplicarCriacao);
        Assert.Equal(a.PerfilVisualizador, u.PerfilAcessoId); // o perfil informado vale para as chaves de API
        // Usuário normal: a opção não existe.
        await EsperarAsync(await PatchAsync(a.Admin, $"/odata/Usuarios({a.VendedorId})", new { DeduplicarCriacao = true }), HttpStatusCode.OK);
        Assert.False((await Api.NoBancoAsync(a.EmpresaId, db => db.Usuarios.AsNoTracking().SingleAsync(x => x.Id == a.VendedorId))).DeduplicarCriacao);
    }
}

/// <summary>Gerador de iCalendar: escape, dobra de linhas e VTIMEZONE (sem banco).</summary>
public class GeradorIcsTests
{
    [Fact]
    public void Escapa_texto_e_dobra_linhas_em_75_octetos_sem_cortar_caracteres()
    {
        Assert.Equal("a\\\\b\\;c\\,d\\ne", GeradorIcs.Escapar("a\\b;c,d\ne"));
        var sb = new StringBuilder();
        GeradorIcs.Linha(sb, "SUMMARY:" + string.Concat(Enumerable.Repeat("ção😀", 40)));
        var linhas = sb.ToString().Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.True(linhas.Length > 1);
        Assert.All(linhas, l => Assert.True(Encoding.UTF8.GetByteCount(l) <= 75));
        Assert.All(linhas.Skip(1), l => Assert.StartsWith(" ", l));
        // Desdobrando, o texto volta inteiro.
        Assert.Equal("SUMMARY:" + string.Concat(Enumerable.Repeat("ção😀", 40)), string.Concat(linhas.Select((l, i) => i == 0 ? l : l[1..])));
    }

    [Fact]
    public void Vtimezone_traz_as_trocas_de_horario_de_verao_do_periodo()
    {
        var ny = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var e = new EventoIcs("u@x", "Reunião", new DateTime(2026, 7, 1, 15, 0, 0, DateTimeKind.Utc), new DateTime(2026, 7, 1, 15, 30, 0, DateTimeKind.Utc), null, null, false, null);
        var e2 = e with { Uid = "v@x", InicioUtc = new DateTime(2026, 1, 15, 15, 0, 0, DateTimeKind.Utc), FimUtc = new DateTime(2026, 1, 15, 15, 30, 0, DateTimeKind.Utc) };
        var ics = GeradorIcs.Calendario("Teste", ny, "America/New_York", [e, e2], new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Contains("BEGIN:DAYLIGHT", ics);
        Assert.Contains("TZOFFSETTO:-0400", ics);
        Assert.Contains("TZOFFSETTO:-0500", ics);
        Assert.Contains("DTSTART;TZID=America/New_York:20260701T110000", ics); // 15:00Z = 11:00 no verão
        Assert.Contains("DTSTART;TZID=America/New_York:20260115T100000", ics); // 15:00Z = 10:00 no inverno
    }
}
