using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Escopo ampliado de clientes e contatos (negócios da equipe, opção do perfil) e módulos ligados ou desligados
/// por perfil e pela empresa.
/// </summary>
public class ModulosEEscopoEquipeTests(ApiFixture api) : TesteApi(api)
{
    private static readonly string[] Modulos = ["atividades", "propostas", "pedidos", "produtos", "metas", "relatorios", "aprovacoes", "ast"];

    // ---- apoio ----

    private async Task<long> PerfilGestorAsync(HttpClient admin)
    {
        var perfis = await ListaAsync(admin, "/api/permissoes/perfis");
        return Prop(perfis.Single(p => Prop(p, "nome").GetString() == "Gestor comercial"), "id").GetInt64();
    }

    /// <summary>Perfil novo (cópia de outro) criado pela API.</summary>
    private async Task<long> CopiarPerfilAsync(HttpClient admin, long origem, string nome)
    {
        var resp = await admin.PostAsJsonAsync("/api/permissoes/perfis", new { nome = Unico(nome), copiarDeId = origem });
        await EsperarAsync(resp, HttpStatusCode.OK);
        return Prop(await LerJsonAsync(resp), "id").GetInt64();
    }

    private async Task<(long Id, string Email)> NovoUsuarioAsync(long perfilId, string nome, long? equipeId = null)
    {
        var email = $"{nome.ToLowerInvariant()}.{Guid.NewGuid().ToString("N")[..8]}@teste.local";
        var id = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var perfil = await db.PerfisAcesso.FindAsync(perfilId);
            var u = new Usuario
            {
                EmpresaId = C.EmpresaA, Nome = nome, Email = email, SenhaHash = BCrypt.Net.BCrypt.HashPassword(ApiFixture.SenhaPadrao),
                Tipo = TipoUsuario.Normal, Perfil = perfil!.Base, PerfilAcessoId = perfilId, EmailConfirmado = true, Ativo = true,
            };
            db.Usuarios.Add(u);
            await db.SaveChangesAsync();
            if (equipeId is { } eq)
            {
                db.MembrosEquipe.Add(new MembroEquipe { EmpresaId = C.EmpresaA, EquipeId = eq, UsuarioId = u.Id, Papel = PapelEquipe.Membro });
                await db.SaveChangesAsync();
            }
            return u.Id;
        });
        return (id, email);
    }

    private async Task<JsonElement> MinhasAsync(HttpClient http)
    {
        var resp = await http.GetAsync("/api/permissoes/minhas");
        await EsperarAsync(resp, HttpStatusCode.OK);
        return await LerJsonAsync(resp);
    }

    private static async Task DefinirModulosPerfilAsync(HttpClient admin, long perfilId, params string[] desativados)
        => Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/permissoes/perfis/{perfilId}/modulos", new { desativados })).StatusCode);

    private static async Task DefinirModulosEmpresaAsync(HttpClient admin, params string[] desativados)
        => Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync("/api/permissoes/modulos", new { desativados })).StatusCode);

    // ---- 3.6: clientes e contatos de negócios da equipe ----

    /// <summary>Perfil com escopo Equipe em clientes, contatos e negócios (cópia do Vendedor).</summary>
    private async Task<long> PerfilEscopoEquipeAsync(HttpClient admin)
    {
        var perfilId = await CopiarPerfilAsync(admin, C.PerfilVendedor, "Equipe amplia");
        var itens = new[] { "Cliente", "PessoaContato", "Negocio" }.Select(e => new
        {
            perfilId, entidade = e, podeVer = true, podeCriar = false, podeEditar = false, podeExcluir = false,
            escopo = "Equipe", escopoEditar = "Equipe", escopoExcluir = "Equipe",
        });
        await EsperarAsync(await admin.PutAsJsonAsync("/api/permissoes", new { permissoes = itens }), HttpStatusCode.OK);
        return perfilId;
    }

    private static Task<HttpResponseMessage> Gerais(HttpClient admin, long perfilId, bool ampliar)
        => admin.PutAsJsonAsync($"/api/permissoes/perfis/{perfilId}/gerais", new
        {
            exportar = true, importar = true, verAtividadesDeTodos = true, configurarEtiquetas = true, configurarGrades = true,
            clientesDeNegociosDaEquipe = ampliar,
        });

    private static async Task<HashSet<long>> IdsAsync(HttpClient http, string conjunto, params long[] ids)
    {
        var lista = await ListaAsync(http, $"/odata/{conjunto}?$select=Id&$filter=Id in ({string.Join(",", ids)})");
        return lista.Select(v => v.GetProperty("Id").GetInt64()).ToHashSet();
    }

    [Fact]
    public async Task Escopo_equipe_inclui_clientes_e_contatos_de_negocios_da_equipe_so_com_a_opcao()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var perfilId = await PerfilEscopoEquipeAsync(admin);
        var equipe = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var e = new Equipe { EmpresaId = C.EmpresaA, Nome = Unico("Equipe ampla") };
            db.Equipes.Add(e);
            await db.SaveChangesAsync();
            return e.Id;
        });
        var (eu, emailEu) = await NovoUsuarioAsync(perfilId, "Eva", equipe);
        var (colega, _) = await NovoUsuarioAsync(perfilId, "Davi", equipe);
        var (fora, _) = await NovoUsuarioAsync(perfilId, "Zeca");

        // Todos os clientes são de quem está fora da equipe; só o negócio liga o cliente à equipe.
        var (doColega, doColaborador, dePessoaDeFora, semNegocio, contatoDoColega) = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            Cliente Cli(string n) => new() { EmpresaId = C.EmpresaA, Nome = Unico(n), ResponsavelId = fora };
            var a = Cli("Cliente do colega"); var b = Cli("Cliente do colaborador"); var c = Cli("Cliente de fora"); var d = Cli("Cliente sem negócio");
            db.Clientes.AddRange(a, b, c, d);
            await db.SaveChangesAsync();
            var contato = new PessoaContato { EmpresaId = C.EmpresaA, Nome = Unico("Contato"), ClienteId = a.Id };
            db.PessoasContato.Add(contato);
            Negocio Neg(Cliente cli, long responsavel) => new()
            {
                EmpresaId = C.EmpresaA, Titulo = Unico("Negócio"), ClienteId = cli.Id, FunilId = C.FunilPadrao, EtapaId = C.EtapaPadrao,
                StatusId = C.StatusAberto, ResponsavelId = responsavel,
            };
            var n1 = Neg(a, colega);
            var n2 = Neg(b, fora);
            var n3 = Neg(c, fora);
            db.Negocios.AddRange(n1, n2, n3);
            await db.SaveChangesAsync();
            db.ColaboradoresNegocio.Add(new ColaboradorNegocio { NegocioId = n2.Id, UsuarioId = colega });
            await db.SaveChangesAsync();
            return (a.Id, b.Id, c.Id, d.Id, contato.Id);
        });

        using var http = await ComoAsync(emailEu);
        var clientes = new[] { doColega, doColaborador, dePessoaDeFora, semNegocio };

        // Padrão: desligado, nada muda.
        Assert.Empty(await IdsAsync(http, "Clientes", clientes));
        Assert.Empty(await IdsAsync(http, "PessoasContato", contatoDoColega));
        Assert.False(Prop(Prop(await MinhasAsync(http), "gerais"), "clientesDeNegociosDaEquipe").GetBoolean());

        // Ligada: vê o cliente do negócio do colega e o do negócio em que o colega colabora; não vê o resto.
        await EsperarAsync(await Gerais(admin, perfilId, true), HttpStatusCode.OK);
        Assert.Equal(new HashSet<long> { doColega, doColaborador }, await IdsAsync(http, "Clientes", clientes));
        Assert.Equal(new HashSet<long> { contatoDoColega }, await IdsAsync(http, "PessoasContato", contatoDoColega));
        await EsperarAsync(await http.GetAsync($"/odata/Clientes({doColega})"), HttpStatusCode.OK);
        await EsperarAsync(await http.GetAsync($"/odata/Clientes({dePessoaDeFora})"), HttpStatusCode.NotFound);
        Assert.True(Prop(Prop(await MinhasAsync(http), "gerais"), "clientesDeNegociosDaEquipe").GetBoolean());

        // Desligada de novo: volta ao que era.
        await EsperarAsync(await Gerais(admin, perfilId, false), HttpStatusCode.OK);
        Assert.Empty(await IdsAsync(http, "Clientes", clientes));
    }

    [Fact]
    public async Task Escopo_proprios_inclui_clientes_dos_negocios_do_proprio_usuario()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var perfilId = await CopiarPerfilAsync(admin, C.PerfilVendedor, "Proprios amplia");
        var itens = new[] { "Cliente", "PessoaContato" }.Select(e => new
        {
            perfilId, entidade = e, podeVer = true, podeCriar = false, podeEditar = false, podeExcluir = false,
            escopo = "Proprios", escopoEditar = "Proprios", escopoExcluir = "Proprios",
        });
        await EsperarAsync(await admin.PutAsJsonAsync("/api/permissoes", new { permissoes = itens }), HttpStatusCode.OK);
        var (eu, email) = await NovoUsuarioAsync(perfilId, "Pia");
        var (outro, _) = await NovoUsuarioAsync(perfilId, "Otto");

        var (meu, doOutro) = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var a = new Cliente { EmpresaId = C.EmpresaA, Nome = Unico("Cliente de negócio meu"), ResponsavelId = outro };
            var b = new Cliente { EmpresaId = C.EmpresaA, Nome = Unico("Cliente de negócio alheio"), ResponsavelId = outro };
            db.Clientes.AddRange(a, b);
            await db.SaveChangesAsync();
            Negocio Neg(Cliente cli, long responsavel) => new()
            {
                EmpresaId = C.EmpresaA, Titulo = Unico("Negócio"), ClienteId = cli.Id, FunilId = C.FunilPadrao, EtapaId = C.EtapaPadrao,
                StatusId = C.StatusAberto, ResponsavelId = responsavel,
            };
            db.Negocios.AddRange(Neg(a, eu), Neg(b, outro));
            await db.SaveChangesAsync();
            return (a.Id, b.Id);
        });

        using var http = await ComoAsync(email);
        Assert.Empty(await IdsAsync(http, "Clientes", meu, doOutro));
        await EsperarAsync(await Gerais(admin, perfilId, true), HttpStatusCode.OK);
        Assert.Equal(new HashSet<long> { meu }, await IdsAsync(http, "Clientes", meu, doOutro));
    }

    [Fact]
    public async Task Perfis_padrao_nascem_sem_a_opcao_de_escopo()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var perfis = await ListaAsync(admin, "/api/permissoes/perfis");
        Assert.All(perfis.Where(p => Prop(p, "padrao").GetBoolean()), p => Assert.False(Prop(Prop(p, "gerais"), "clientesDeNegociosDaEquipe").GetBoolean()));
    }

    // ---- 3.9: módulos por perfil ----

    [Fact]
    public async Task Padrao_deixa_todos_os_modulos_ligados()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        foreach (var email in new[] { Cenario.EmailAdminA, Cenario.EmailGil })
        {
            var http = email == Cenario.EmailAdminA ? admin : await ComoAsync(email);
            var modulos = Prop(await MinhasAsync(http), "modulos");
            foreach (var m in Modulos) Assert.True(Prop(modulos, m).GetBoolean(), $"{email}: {m}");
        }

        var resp = await admin.GetAsync("/api/permissoes/modulos");
        await EsperarAsync(resp, HttpStatusCode.OK);
        var lista = Prop(await LerJsonAsync(resp), "modulos").EnumerateArray().ToList();
        Assert.Equal(Modulos, lista.Select(m => Prop(m, "chave").GetString()).ToArray());
        Assert.All(lista, m => Assert.True(Prop(m, "ativo").GetBoolean()));
    }

    public static IEnumerable<object[]> RotasDosModulos =>
    [
        ["atividades", "/odata/Atividades?$top=1"],
        ["propostas", "/odata/Propostas?$top=1"],
        ["pedidos", "/odata/Pedidos?$top=1"],
        ["produtos", "/odata/Produtos?$top=1"],
        ["metas", "/api/metas/progresso"],
        ["relatorios", "/api/relatorios/paineis"],
        ["aprovacoes", "/odata/FluxosAprovacao?$top=1"],
        ["ast", "/api/ast/status"],
    ];

    [Theory]
    [MemberData(nameof(RotasDosModulos))]
    public async Task Modulo_desligado_no_perfil_da_403_some_do_minhas_e_nao_afeta_os_outros(string modulo, string rota)
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var perfilId = await CopiarPerfilAsync(admin, await PerfilGestorAsync(admin), "Sem modulo");
        var (_, email) = await NovoUsuarioAsync(perfilId, "Modulo");
        using var http = await ComoAsync(email);
        await EsperarAsync(await http.GetAsync(rota), HttpStatusCode.OK);

        await DefinirModulosPerfilAsync(admin, perfilId, modulo);

        var corpo = await EsperarAsync(await http.GetAsync(rota), HttpStatusCode.Forbidden);
        Assert.Contains("módulo", corpo);
        var modulos = Prop(await MinhasAsync(http), "modulos");
        foreach (var m in Modulos) Assert.Equal(m != modulo, Prop(modulos, m).GetBoolean());

        // O administrador e outros perfis continuam com o módulo.
        await EsperarAsync(await admin.GetAsync(rota), HttpStatusCode.OK);

        await DefinirModulosPerfilAsync(admin, perfilId);
        await EsperarAsync(await http.GetAsync(rota), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Aprovacao_de_proposta_e_negocio_segue_o_modulo_aprovacoes()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var perfilId = await CopiarPerfilAsync(admin, await PerfilGestorAsync(admin), "Sem aprovacoes");
        var (_, email) = await NovoUsuarioAsync(perfilId, "Aprov");
        using var http = await ComoAsync(email);
        await DefinirModulosPerfilAsync(admin, perfilId, "aprovacoes");

        var corpo = await EsperarAsync(await http.PostAsync("/odata/Negocios(1)/SolicitarAprovacao", Json(new { })), HttpStatusCode.Forbidden);
        Assert.Contains("módulo Aprovações", corpo);
        corpo = await EsperarAsync(await http.PostAsync("/odata/Propostas(1)/SolicitarAprovacao", Json(new { })), HttpStatusCode.Forbidden);
        Assert.Contains("módulo Aprovações", corpo);
    }

    [Fact]
    public async Task Perfil_administrador_nao_pode_ter_modulos_desligados_e_modulo_invalido_e_recusado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var perfis = await ListaAsync(admin, "/api/permissoes/perfis");
        var adminId = Prop(perfis.Single(p => Prop(p, "administrador").GetBoolean()), "id").GetInt64();
        await EsperarAsync(await admin.PutAsJsonAsync($"/api/permissoes/perfis/{adminId}/modulos", new { desativados = new[] { "metas" } }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PutAsJsonAsync($"/api/permissoes/perfis/{C.PerfilVendedor}/modulos", new { desativados = new[] { "inexistente" } }), HttpStatusCode.BadRequest);
        await EsperarAsync(await admin.PutAsJsonAsync("/api/permissoes/modulos", new { desativados = new[] { "inexistente" } }), HttpStatusCode.BadRequest);

        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.PutAsJsonAsync("/api/permissoes/modulos", new { desativados = new[] { "metas" } }), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.GetAsync("/api/permissoes/modulos"), HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Copiar_perfil_leva_os_modulos_e_a_opcao_de_escopo()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var origem = await CopiarPerfilAsync(admin, C.PerfilVendedor, "Origem");
        await DefinirModulosPerfilAsync(admin, origem, "metas", "ast");
        await EsperarAsync(await Gerais(admin, origem, true), HttpStatusCode.OK);

        var copia = await CopiarPerfilAsync(admin, origem, "Copia");

        var perfil = (await ListaAsync(admin, "/api/permissoes/perfis")).Single(p => Prop(p, "id").GetInt64() == copia);
        Assert.Equal(["metas", "ast"], Prop(perfil, "modulosDesativados").EnumerateArray().Select(m => m.GetString()).ToArray());
        Assert.True(Prop(Prop(perfil, "gerais"), "clientesDeNegociosDaEquipe").GetBoolean());
    }

    // ---- 6.7: módulos da empresa ----

    [Theory]
    [MemberData(nameof(RotasDosModulos))]
    public async Task Modulo_desligado_na_empresa_vale_para_todos_inclusive_o_administrador(string modulo, string rota)
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var gil = await ComoAsync(Cenario.EmailGil);
        try
        {
            await DefinirModulosEmpresaAsync(admin, modulo);

            foreach (var http in new[] { admin, gil })
            {
                var corpo = await EsperarAsync(await http.GetAsync(rota), HttpStatusCode.Forbidden);
                Assert.Contains("desativado para a empresa", corpo);
                var modulos = Prop(await MinhasAsync(http), "modulos");
                foreach (var m in Modulos) Assert.Equal(m != modulo, Prop(modulos, m).GetBoolean());
            }

            var estado = Prop(await LerJsonAsync(await admin.GetAsync("/api/permissoes/modulos")), "modulos").EnumerateArray().ToList();
            Assert.False(Prop(estado.Single(m => Prop(m, "chave").GetString() == modulo), "ativo").GetBoolean());
        }
        finally
        {
            await DefinirModulosEmpresaAsync(admin);
        }
        await EsperarAsync(await admin.GetAsync(rota), HttpStatusCode.OK);
        await EsperarAsync(await gil.GetAsync(rota), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Pedidos_com_vendas_integradas_ao_erp_continua_indisponivel_mesmo_com_o_modulo_ligado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        try
        {
            await Api.NoBancoAsync(C.EmpresaA, async db =>
            {
                var e = await db.Empresas.FindAsync(C.EmpresaA);
                e!.VendasIntegradasErp = true;
                await db.SaveChangesAsync();
            });
            // O cache de módulos vale 30 s: grava pela API para invalidar.
            await DefinirModulosEmpresaAsync(admin);

            await EsperarAsync(await admin.GetAsync("/odata/Pedidos?$top=1"), HttpStatusCode.NotFound);
            var modulos = Prop(await MinhasAsync(admin), "modulos");
            Assert.False(Prop(modulos, "pedidos").GetBoolean());
            var estado = Prop(await LerJsonAsync(await admin.GetAsync("/api/permissoes/modulos")), "modulos").EnumerateArray()
                .Single(m => Prop(m, "chave").GetString() == "pedidos");
            Assert.True(Prop(estado, "bloqueadoPeloErp").GetBoolean());
        }
        finally
        {
            await Api.NoBancoAsync(C.EmpresaA, async db =>
            {
                var e = await db.Empresas.FindAsync(C.EmpresaA);
                e!.VendasIntegradasErp = false;
                await db.SaveChangesAsync();
            });
            await DefinirModulosEmpresaAsync(admin);
        }
        await EsperarAsync(await admin.GetAsync("/odata/Pedidos?$top=1"), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Empresa_nao_altera_os_modulos_pelo_patch_de_empresas()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var resp = await PatchAsync(admin, $"/odata/Empresas({C.EmpresaA})", new { ModulosDesativados = "metas" });
        Assert.True(resp.IsSuccessStatusCode, await resp.Content.ReadAsStringAsync());
        await EsperarAsync(await admin.GetAsync("/api/metas/progresso"), HttpStatusCode.OK);
    }
}
