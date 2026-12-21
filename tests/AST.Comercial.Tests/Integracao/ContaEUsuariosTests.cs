using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Domain.Autorizacao;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Fusos;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Conta e usuários: fuso horário da empresa (e o horário do "Periodicamente"), transferência da carteira ao inativar
/// e permissões gerais do perfil (exportar, importar, ver atividades de todos, etiquetas, abas e colunas).
/// </summary>
public class ContaEUsuariosTests(ApiFixture api) : TesteApi(api)
{
    // ------------------------------------------------------------------ fuso da conta

    private async Task DefinirFusoAsync(HttpClient adminB, string fuso, HttpStatusCode esperado = HttpStatusCode.OK)
        => await EsperarAsync(await PatchAsync(adminB, $"/odata/Empresas({C.EmpresaB})", new { FusoHorario = fuso }), esperado);

    private static async Task<DateTime> ValorDaFormulaAsync(HttpClient http, string formula)
    {
        var resp = await http.PostAsJsonAsync("/api/formulas/testar", new { entidade = "Negocio", formula, tipoCampo = "DataHora" });
        await EsperarAsync(resp, HttpStatusCode.OK);
        var json = await LerJsonAsync(resp);
        Assert.True(Prop(json, "sucesso").GetBoolean(), json.ToString());
        return Prop(json, "valor").GetDateTime().ToUniversalTime();
    }

    [Fact]
    public async Task Fuso_da_empresa_muda_o_resultado_das_formulas_e_volta_ao_padrao()
    {
        using var adminB = await Api.ClienteAsync(Cenario.EmailAdminB);
        const string formula = "new Date(2026, 0, 1, 12, 0, 0)";
        try
        {
            // Padrão (Brasília): 12:00 locais = 15:00Z.
            Assert.Equal(new DateTime(2026, 1, 1, 15, 0, 0, DateTimeKind.Utc), await ValorDaFormulaAsync(adminB, formula));

            await DefinirFusoAsync(adminB, "America/Manaus");
            Assert.Equal(new DateTime(2026, 1, 1, 16, 0, 0, DateTimeKind.Utc), await ValorDaFormulaAsync(adminB, formula));

            var minhas = await LerJsonAsync(await adminB.GetAsync("/api/permissoes/minhas"));
            Assert.Equal("America/Manaus", Prop(minhas, "fusoHorario").GetString());

            // Id do Windows é aceito e gravado como IANA.
            await DefinirFusoAsync(adminB, "E. South America Standard Time");
            var empresa = await LerJsonAsync(await adminB.GetAsync($"/odata/Empresas({C.EmpresaB})"));
            Assert.Equal("America/Sao_Paulo", Prop(empresa, "FusoHorario").GetString());
            Assert.Equal(new DateTime(2026, 1, 1, 15, 0, 0, DateTimeKind.Utc), await ValorDaFormulaAsync(adminB, formula));
        }
        finally
        {
            await DefinirFusoAsync(adminB, "America/Sao_Paulo");
        }
    }

    [Fact]
    public async Task Fuso_invalido_e_recusado()
    {
        using var adminB = await Api.ClienteAsync(Cenario.EmailAdminB);
        var erro = await EsperarAsync(await PatchAsync(adminB, $"/odata/Empresas({C.EmpresaB})", new { FusoHorario = "Marte/Olimpo" }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Fuso horário inválido", erro);
    }

    [Fact]
    public async Task Lista_de_fusos_traz_o_Brasil_com_a_hora_atual_e_vale_para_qualquer_usuario()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        var lista = await ListaAsync(ana, "/api/fusos-horario");
        Assert.Contains(lista, f => Prop(f, "id").GetString() == "America/Sao_Paulo" && Prop(f, "grupo").GetString() == "Brasil");
        Assert.Contains(lista, f => Prop(f, "id").GetString() == "America/Manaus");
        Assert.All(lista, f => Assert.Matches(@"^\d{2}:\d{2}$", Prop(f, "horaAtual").GetString()!));
    }

    [Fact]
    public async Task Periodicamente_usa_o_relogio_da_conta_e_acompanha_a_troca_de_fuso()
    {
        using var adminB = await Api.ClienteAsync(Cenario.EmailAdminB);
        try
        {
            var criada = await CriarAsync(adminB, "/api/automacoes", new
            {
                nome = Unico("Diária"), entidadeAlvo = "Negocio", gatilho = "Periodicamente", horarioExecucao = "09:00", ativo = true,
                acoes = new[] { new { tipo = "CriarTarefa", configuracao = new { titulo = "Rotina", tipoAtividadeId = C.TipoTarefaEmpresaB, prazo = 1 } } },
            });
            var id = IdDe(criada);

            // 09:00 em Brasília (UTC-3) = 12:00Z.
            Assert.Equal(12, (await ProximaExecucaoAsync(id)).Hour);

            await DefinirFusoAsync(adminB, "America/Manaus");
            var manaus = await ProximaExecucaoAsync(id);
            Assert.Equal(13, manaus.Hour); // 09:00 em Manaus (UTC-4)
            Assert.Equal(0, manaus.Minute);

            // A tela mostra o mesmo HH:mm: o horário gravado não muda, só o instante.
            var dto = await LerJsonAsync(await adminB.GetAsync($"/api/automacoes/{id}"));
            Assert.Equal("09:00", Prop(dto, "horarioExecucao").GetString());
        }
        finally
        {
            await DefinirFusoAsync(adminB, "America/Sao_Paulo");
        }
    }

    private Task<DateTime> ProximaExecucaoAsync(long automacaoId)
        => Api.NoBancoAsync(C.EmpresaB, async db => (await db.Automacoes.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.Id == automacaoId).Select(a => a.ProximaExecucao).SingleAsync())!.Value.ToUniversalTime());

    [Fact]
    public async Task Resolucao_do_fuso_da_empresa_usa_o_cache_e_o_padrao()
    {
        var fuso = await Api.NoBancoAsync(C.EmpresaA, db => FusoHorarioEmpresa.ObterAsync(db, C.EmpresaA));
        Assert.Equal(TimeSpan.FromHours(-3), fuso.GetUtcOffset(new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc)));
        var inexistente = await Api.NoBancoAsync(C.EmpresaA, db => FusoHorarioEmpresa.ObterAsync(db, 987654321));
        Assert.Equal(FusoHorarioEmpresa.Brasilia.Id, inexistente.Id);
    }

    // ------------------------------------------------------------------ carteira do usuário

    private sealed record NovoUsuario(long Id, string Email);

    private Task<NovoUsuario> NovoUsuarioAsync(string nome, long? perfilAcessoId = null, bool ativo = true)
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var perfil = perfilAcessoId ?? C.PerfilVendedor;
            var baseDoPerfil = await db.PerfisAcesso.Where(p => p.Id == perfil).Select(p => p.Base).SingleAsync();
            var email = $"{Guid.NewGuid():N}@conta.teste";
            var u = new Usuario
            {
                EmpresaId = C.EmpresaA, Nome = nome, Email = email, SenhaHash = BCrypt.Net.BCrypt.HashPassword(ApiFixture.SenhaPadrao),
                Tipo = TipoUsuario.Normal, Perfil = baseDoPerfil, PerfilAcessoId = perfil, EmailConfirmado = true, Ativo = ativo,
            };
            db.Usuarios.Add(u);
            await db.SaveChangesAsync();
            return new NovoUsuario(u.Id, email);
        });

    private sealed record Carteira(long[] Clientes, long Aberto, long Fechado, long[] AtividadesAbertas, long AtividadeConcluida,
        long PropostaAberta, long PropostaAceita, long Modelo);

    /// <summary>2 clientes ativos (+1 inativo), 1 negócio aberto (+1 ganho), 2 atividades abertas (+1 concluída), 1 proposta aguardando (+1 aceita, +1 modelo).</summary>
    private async Task<Carteira> MontarCarteiraAsync(long responsavel)
    {
        var aberto = await NovoNegocioAsync(responsavel, 1000m, "Carteira aberto");
        var fechado = await NovoNegocioAsync(responsavel, 1000m, "Carteira ganho",
            ajuste: n => { n.StatusId = C.StatusGanho; n.FechadoEm = DateTime.UtcNow; });
        return await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            Cliente Cli(string nome, bool ativo = true) => new() { EmpresaId = C.EmpresaA, Nome = $"{nome} {Guid.NewGuid():N}", ResponsavelId = responsavel, Ativo = ativo };
            var clientes = new[] { Cli("Cliente 1"), Cli("Cliente 2"), Cli("Cliente inativo", ativo: false) };
            db.Clientes.AddRange(clientes);
            Atividade Ati(string t, bool concluida) => new()
            {
                EmpresaId = C.EmpresaA, Titulo = t, ResponsavelId = responsavel, Concluida = concluida,
                ConcluidaEm = concluida ? DateTime.UtcNow : null, TipoAtividadeId = C.TipoTarefa,
            };
            var a1 = Ati("Ligar", false); var a2 = Ati("Enviar", false); var a3 = Ati("Feito", true);
            db.Atividades.AddRange(a1, a2, a3);
            Proposta Prop(string t, StatusRespostaProposta s, bool modelo = false) => new()
            {
                EmpresaId = C.EmpresaA, Titulo = t, NegocioId = aberto, ClienteId = C.ClienteA, ResponsavelId = responsavel,
                StatusResposta = s, IsTemplate = modelo,
            };
            var p1 = Prop("Aguardando", StatusRespostaProposta.Aguardando);
            var p2 = Prop("Aceita", StatusRespostaProposta.Aceita);
            var p3 = Prop("Modelo", StatusRespostaProposta.Aguardando, modelo: true);
            db.Propostas.AddRange(p1, p2, p3);
            await db.SaveChangesAsync();
            return new Carteira([clientes[0].Id, clientes[1].Id], aberto, fechado, [a1.Id, a2.Id], a3.Id, p1.Id, p2.Id, p3.Id);
        });
    }

    private Task<long?> ResponsavelDeAsync(string tabela, long id)
        => Api.NoBancoAsync(C.EmpresaA, db => tabela switch
        {
            "cliente" => db.Clientes.IgnoreQueryFilters().Where(x => x.Id == id).Select(x => x.ResponsavelId).SingleAsync(),
            "negocio" => db.Negocios.IgnoreQueryFilters().Where(x => x.Id == id).Select(x => x.ResponsavelId).SingleAsync(),
            "atividade" => db.Atividades.IgnoreQueryFilters().Where(x => x.Id == id).Select(x => x.ResponsavelId).SingleAsync(),
            _ => db.Propostas.IgnoreQueryFilters().Where(x => x.Id == id).Select(x => x.ResponsavelId).SingleAsync(),
        });

    [Fact]
    public async Task Carteira_conta_so_o_que_esta_em_andamento()
    {
        var origem = await NovoUsuarioAsync("Origem contagem");
        await MontarCarteiraAsync(origem.Id);
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        var json = await LerJsonAsync(await admin.GetAsync($"/api/usuarios/{origem.Id}/carteira"));
        Assert.Equal(2, Prop(json, "clientes").GetInt32());
        Assert.Equal(1, Prop(json, "negociosAbertos").GetInt32());
        Assert.Equal(2, Prop(json, "atividadesAbertas").GetInt32());
        Assert.Equal(1, Prop(json, "propostasAbertas").GetInt32());

        await EsperarAsync(await admin.GetAsync("/api/usuarios/999999999/carteira"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Transferir_carteira_move_so_os_tipos_escolhidos_e_so_o_que_esta_aberto()
    {
        var origem = await NovoUsuarioAsync("Origem transferência");
        var destino = await NovoUsuarioAsync("Destino transferência");
        var c = await MontarCarteiraAsync(origem.Id);
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        // Só clientes.
        var parcial = await admin.PostAsJsonAsync($"/api/usuarios/{origem.Id}/transferir-carteira",
            new { destinoId = destino.Id, clientes = true, negocios = false, atividades = false, propostas = false });
        await EsperarAsync(parcial, HttpStatusCode.OK);
        var r1 = await LerJsonAsync(parcial);
        Assert.Equal(2, Prop(r1, "clientes").GetInt32());
        Assert.Equal(0, Prop(r1, "negocios").GetInt32());
        Assert.All(c.Clientes, id => Assert.Equal(destino.Id, ResponsavelDeAsync("cliente", id).Result));
        Assert.Equal(origem.Id, await ResponsavelDeAsync("negocio", c.Aberto));
        Assert.Equal(origem.Id, await ResponsavelDeAsync("atividade", c.AtividadesAbertas[0]));

        // O resto.
        var resto = await admin.PostAsJsonAsync($"/api/usuarios/{origem.Id}/transferir-carteira",
            new { destinoId = destino.Id, clientes = true, negocios = true, atividades = true, propostas = true });
        await EsperarAsync(resto, HttpStatusCode.OK);
        var r2 = await LerJsonAsync(resto);
        Assert.Equal(0, Prop(r2, "clientes").GetInt32());
        Assert.Equal(1, Prop(r2, "negocios").GetInt32());
        Assert.Equal(2, Prop(r2, "atividades").GetInt32());
        Assert.Equal(1, Prop(r2, "propostas").GetInt32());

        Assert.Equal(destino.Id, await ResponsavelDeAsync("negocio", c.Aberto));
        Assert.Equal(destino.Id, await ResponsavelDeAsync("proposta", c.PropostaAberta));
        Assert.All(c.AtividadesAbertas, id => Assert.Equal(destino.Id, ResponsavelDeAsync("atividade", id).Result));
        // O que já terminou fica com quem trabalhou nele.
        Assert.Equal(origem.Id, await ResponsavelDeAsync("negocio", c.Fechado));
        Assert.Equal(origem.Id, await ResponsavelDeAsync("atividade", c.AtividadeConcluida));
        Assert.Equal(origem.Id, await ResponsavelDeAsync("proposta", c.PropostaAceita));
        Assert.Equal(origem.Id, await ResponsavelDeAsync("proposta", c.Modelo));

        // A transferência fica no histórico de alterações de cada registro.
        var depois = await Api.NoBancoAsync(C.EmpresaA, db => db.RegistrosAlteracao.AsNoTracking()
            .Where(r => r.EmpresaId == C.EmpresaA && r.EntidadeAlvo == EntidadeAlvo.Negocio && r.RegistroId == c.Aberto)
            .Select(r => r.DadosDepois).ToListAsync());
        var historico = depois.Any(d => d != null && System.Text.RegularExpressions.Regex.IsMatch(d, $"\"ResponsavelId\"\\s*:\\s*{destino.Id}\\b"));        Assert.True(historico);

        var vazia = await LerJsonAsync(await admin.GetAsync($"/api/usuarios/{origem.Id}/carteira"));
        Assert.Equal(0, Prop(vazia, "clientes").GetInt32() + Prop(vazia, "negociosAbertos").GetInt32()
            + Prop(vazia, "atividadesAbertas").GetInt32() + Prop(vazia, "propostasAbertas").GetInt32());
    }

    [Fact]
    public async Task Transferir_carteira_valida_o_destino_e_nao_muda_nada_quando_recusa()
    {
        var origem = await NovoUsuarioAsync("Origem recusa");
        var inativo = await NovoUsuarioAsync("Destino inativo", ativo: false);
        var c = await MontarCarteiraAsync(origem.Id);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        string Url(long id) => $"/api/usuarios/{id}/transferir-carteira";

        var semTipo = await EsperarAsync(await admin.PostAsJsonAsync(Url(origem.Id), new { destinoId = C.Ana }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Escolha o que transferir", semTipo);
        await EsperarAsync(await admin.PostAsJsonAsync(Url(origem.Id), new { clientes = true }), HttpStatusCode.UnprocessableEntity);
        var mesmo = await EsperarAsync(await admin.PostAsJsonAsync(Url(origem.Id), new { destinoId = origem.Id, clientes = true }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("diferente", mesmo);
        var inativoMsg = await EsperarAsync(await admin.PostAsJsonAsync(Url(origem.Id), new { destinoId = inativo.Id, clientes = true }), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("inativo", inativoMsg);
        await EsperarAsync(await admin.PostAsJsonAsync(Url(origem.Id), new { destinoId = 987654321, clientes = true }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.PostAsJsonAsync(Url(999999999), new { destinoId = C.Ana, clientes = true }), HttpStatusCode.NotFound);

        Assert.All(c.Clientes, id => Assert.Equal(origem.Id, ResponsavelDeAsync("cliente", id).Result));
    }

    [Fact]
    public async Task Transferir_carteira_exige_permissao_para_editar_usuarios()
    {
        var origem = await NovoUsuarioAsync("Origem permissão");
        await MontarCarteiraAsync(origem.Id);
        using var ana = await ComoAsync(Cenario.EmailAna);

        await EsperarAsync(await ana.GetAsync($"/api/usuarios/{origem.Id}/carteira"), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.PostAsJsonAsync($"/api/usuarios/{origem.Id}/transferir-carteira",
            new { destinoId = C.Ana, clientes = true, negocios = true, atividades = true, propostas = true }), HttpStatusCode.Forbidden);
        Assert.Equal(origem.Id, await Api.NoBancoAsync(C.EmpresaA, db => db.Negocios.IgnoreQueryFilters()
            .Where(n => n.Titulo == "Carteira aberto" && n.ResponsavelId == origem.Id).Select(n => n.ResponsavelId!.Value).FirstAsync()));
    }

    [Fact]
    public async Task Usuario_inativado_continua_na_lista_de_inativos_e_pode_ser_reativado()
    {
        var u = await NovoUsuarioAsync("Vai e volta");
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        await EsperarAsync(await PatchAsync(admin, $"/odata/Usuarios({u.Id})", new { Ativo = false }), HttpStatusCode.OK);
        var inativos = await ListaAsync(admin, "/odata/Usuarios@Todos?$filter=Ativo eq false&$select=Id");
        Assert.Contains(u.Id, inativos.Select(IdDe));
        Assert.DoesNotContain(u.Id, (await ListaAsync(admin, "/odata/Usuarios?$select=Id")).Select(IdDe));

        await EsperarAsync(await PatchAsync(admin, $"/odata/Usuarios({u.Id})", new { Ativo = true }), HttpStatusCode.OK);
        Assert.Contains(u.Id, (await ListaAsync(admin, "/odata/Usuarios?$select=Id")).Select(IdDe));
    }

    // ------------------------------------------------------------------ permissões gerais do perfil

    private sealed record UsuarioComGerais(long PerfilId, NovoUsuario Usuario);

    /// <summary>Perfil copiado do Gestor, com acesso total a etiquetas, importação, atividades e negócios (escopo Todos) e as cinco gerais desligadas.</summary>
    private async Task<UsuarioComGerais> UsuarioSemGeraisAsync()
    {
        var perfilId = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var gestor = await db.PerfisAcesso.Where(p => p.Padrao && p.Base == PerfilUsuario.Gerente).SingleAsync();
            var perfil = new PerfilAcesso
            {
                EmpresaId = C.EmpresaA, Nome = Unico("Sem gerais"), Base = gestor.Base, Ordem = 20,
                PodeExportar = false, PodeImportar = false, VerAtividadesDeTodos = false, PodeConfigurarEtiquetas = false, PodeConfigurarGrades = false,
            };
            db.PerfisAcesso.Add(perfil);
            await db.SaveChangesAsync();
            var linhas = await db.PermissoesPerfil.AsNoTracking().Where(p => p.PerfilAcessoId == gestor.Id).ToListAsync();
            string[] total = [CatalogoEntidades.Etiqueta, CatalogoEntidades.Importacao, CatalogoEntidades.Atividade, CatalogoEntidades.Negocio];
            foreach (var o in linhas)
            {
                var cheio = total.Contains(o.Entidade);
                db.PermissoesPerfil.Add(new PermissaoPerfil
                {
                    EmpresaId = C.EmpresaA, Perfil = gestor.Base, PerfilAcessoId = perfil.Id, Entidade = o.Entidade,
                    PodeVer = cheio || o.PodeVer, PodeCriar = cheio || o.PodeCriar, PodeEditar = cheio || o.PodeEditar, PodeExcluir = cheio || o.PodeExcluir,
                    Escopo = cheio ? EscopoVisibilidade.Todos : o.Escopo, EscopoEditar = cheio ? EscopoVisibilidade.Todos : o.EscopoEditar,
                    EscopoExcluir = cheio ? EscopoVisibilidade.Todos : o.EscopoExcluir,
                    PodeGanharPerder = o.PodeGanharPerder, PodeReabrir = o.PodeReabrir, PodeRemanejar = o.PodeRemanejar,
                });
            }
            await db.SaveChangesAsync();
            return perfil.Id;
        });
        return new UsuarioComGerais(perfilId, await NovoUsuarioAsync("Sem gerais", perfilId));
    }

    private static Task<HttpResponseMessage> LigarGeraisAsync(HttpClient admin, long perfilId,
        bool exportar = false, bool importar = false, bool atividades = false, bool etiquetas = false, bool grades = false)
        => admin.PutAsJsonAsync($"/api/permissoes/perfis/{perfilId}/gerais",
            new { exportar, importar, verAtividadesDeTodos = atividades, configurarEtiquetas = etiquetas, configurarGrades = grades });

    [Fact]
    public async Task Exportar_desligado_recusa_as_buscas_de_exportacao_no_servidor()
    {
        var u = await UsuarioSemGeraisAsync();
        using var usuario = await ComoAsync(u.Usuario.Email);
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        HttpRequestMessage Busca() { var r = new HttpRequestMessage(HttpMethod.Get, "/odata/Negocios?$top=1&$select=Id"); r.Headers.Add("X-Exportacao", "csv"); return r; }

        var erro = await EsperarAsync(await usuario.SendAsync(Busca()), HttpStatusCode.Forbidden);
        Assert.Contains("exportar", erro);
        // A busca normal da grade continua.
        await EsperarAsync(await usuario.GetAsync("/odata/Negocios?$top=1&$select=Id"), HttpStatusCode.OK);
        // O administrador exporta sempre.
        await EsperarAsync(await admin.SendAsync(Busca()), HttpStatusCode.OK);

        await EsperarAsync(await LigarGeraisAsync(admin, u.PerfilId, exportar: true), HttpStatusCode.OK);
        await EsperarAsync(await usuario.SendAsync(Busca()), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Importar_desligado_recusa_a_importacao_mas_nao_o_historico()
    {
        var u = await UsuarioSemGeraisAsync();
        using var usuario = await ComoAsync(u.Usuario.Email);
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        foreach (var rota in new[] { "analisar", "validar", "executar" })
        {
            var erro = await EsperarAsync(await usuario.PostAsync($"/api/importacoes/{rota}", new MultipartFormDataContent()), HttpStatusCode.Forbidden);
            Assert.Contains("importar planilhas", erro);
        }
        await EsperarAsync(await usuario.GetAsync("/api/importacoes"), HttpStatusCode.OK);

        await EsperarAsync(await LigarGeraisAsync(admin, u.PerfilId, importar: true), HttpStatusCode.OK);
        var liberada = await usuario.PostAsync("/api/importacoes/analisar", new MultipartFormDataContent());
        Assert.NotEqual(HttpStatusCode.Forbidden, liberada.StatusCode); // sem arquivo é 400, não 403
    }

    [Fact]
    public async Task Etiquetas_desligado_recusa_criar_editar_e_excluir_marcadores_mas_nao_aplicar()
    {
        var u = await UsuarioSemGeraisAsync();
        using var usuario = await ComoAsync(u.Usuario.Email);
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        var erro = await EsperarAsync(await usuario.PostAsync("/odata/Etiquetas", Json(new { Nome = Unico("Marca"), Cor = "#112233" })), HttpStatusCode.Forbidden);
        Assert.Contains("marcadores", erro);
        await EsperarAsync(await PatchAsync(usuario, $"/odata/Etiquetas({C.EtiquetaVip})", new { Nome = "Outro nome" }), HttpStatusCode.Forbidden);
        await EsperarAsync(await usuario.DeleteAsync($"/odata/Etiquetas({C.EtiquetaVip})"), HttpStatusCode.Forbidden);
        // Ver os marcadores e aplicá-los a um negócio continua valendo.
        await EsperarAsync(await usuario.GetAsync("/odata/Etiquetas?$select=Id"), HttpStatusCode.OK);
        var negocio = await NovoNegocioAsync(C.AdminA);
        await EsperarAsync(await usuario.PutAsJsonAsync($"/api/negocios/{negocio}/etiquetas", new { etiquetaIds = new[] { C.EtiquetaVip } }), HttpStatusCode.OK);

        await EsperarAsync(await LigarGeraisAsync(admin, u.PerfilId, etiquetas: true), HttpStatusCode.OK);
        await EsperarAsync(await usuario.PostAsync("/odata/Etiquetas", Json(new { Nome = Unico("Marca"), Cor = "#112233" })), HttpStatusCode.Created);
    }

    [Fact]
    public async Task Grades_desligado_recusa_criar_aba_e_alterar_colunas_mas_nao_ler()
    {
        var u = await UsuarioSemGeraisAsync();
        using var usuario = await ComoAsync(u.Usuario.Email);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var abaDoAdmin = IdDe(await CriarAsync(admin, "/odata/Visualizacoes", new { Nome = Unico("Aba"), EntidadeAlvo = "Negocio" }));

        var erro = await EsperarAsync(await usuario.PostAsync("/odata/Visualizacoes", Json(new { Nome = Unico("Aba"), EntidadeAlvo = "Negocio" })), HttpStatusCode.Forbidden);
        Assert.Contains("abas", erro);
        await EsperarAsync(await PatchAsync(usuario, $"/odata/Visualizacoes({abaDoAdmin})", new { Nome = "Mudou" }), HttpStatusCode.Forbidden);
        await EsperarAsync(await usuario.DeleteAsync($"/odata/Visualizacoes({abaDoAdmin})"), HttpStatusCode.Forbidden);
        Assert.Contains(abaDoAdmin, (await ListaAsync(usuario, "/odata/Visualizacoes?$select=Id")).Select(IdDe));

        await EsperarAsync(await LigarGeraisAsync(admin, u.PerfilId, grades: true), HttpStatusCode.OK);
        await EsperarAsync(await usuario.PostAsync("/odata/Visualizacoes", Json(new { Nome = Unico("Aba"), EntidadeAlvo = "Negocio" })), HttpStatusCode.Created);
    }

    [Fact]
    public async Task Ver_atividades_de_todos_desligado_limita_o_escopo_a_equipe_mesmo_com_escopo_Todos()
    {
        var u = await UsuarioSemGeraisAsync();
        using var usuario = await ComoAsync(u.Usuario.Email);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var daAna = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var a = new Atividade { EmpresaId = C.EmpresaA, Titulo = "Da Ana", ResponsavelId = C.Ana, TipoAtividadeId = C.TipoTarefa };
            var propria = new Atividade { EmpresaId = C.EmpresaA, Titulo = "Do usuário", ResponsavelId = u.Usuario.Id, TipoAtividadeId = C.TipoTarefa };
            db.Atividades.AddRange(a, propria);
            await db.SaveChangesAsync();
            return (Ana: a.Id, Propria: propria.Id);
        });

        // O perfil diz "ver atividades de Todos"; sem a permissão geral, o servidor mostra só as próprias (e as da equipe).
        var vistas = (await ListaAsync(usuario, "/odata/Atividades?$select=Id&$top=100")).Select(IdDe).ToHashSet();
        Assert.Contains(daAna.Propria, vistas);
        Assert.DoesNotContain(daAna.Ana, vistas);

        var minhas = await LerJsonAsync(await usuario.GetAsync("/api/permissoes/minhas"));
        var atividade = Prop(minhas, "permissoes").EnumerateArray().Single(p => Prop(p, "entidade").GetString() == "Atividade");
        Assert.Equal("Equipe", Prop(atividade, "escopo").GetString());
        Assert.False(Prop(Prop(minhas, "gerais"), "verAtividadesDeTodos").GetBoolean());

        await EsperarAsync(await LigarGeraisAsync(admin, u.PerfilId, atividades: true), HttpStatusCode.OK);
        var depois = (await ListaAsync(usuario, "/odata/Atividades?$select=Id&$top=100")).Select(IdDe).ToHashSet();
        Assert.Contains(daAna.Ana, depois);
    }

    [Fact]
    public async Task Perfil_novo_e_o_administrador_tem_todas_as_gerais_ligadas()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var minhas = await LerJsonAsync(await admin.GetAsync("/api/permissoes/minhas"));
        var gerais = Prop(minhas, "gerais");
        foreach (var chave in new[] { "exportar", "importar", "verAtividadesDeTodos", "configurarEtiquetas", "configurarGrades" })
            Assert.True(Prop(gerais, chave).GetBoolean(), chave);

        // Padrão de um perfil novo: tudo ligado (nada muda para quem já usa o sistema).
        var copia = await CriarAsync(admin, "/api/permissoes/perfis", new { nome = Unico("Padrão"), copiarDeId = C.PerfilVendedor }, HttpStatusCode.OK);
        var g = Prop(copia, "gerais");
        Assert.True(Prop(g, "exportar").GetBoolean() && Prop(g, "importar").GetBoolean() && Prop(g, "verAtividadesDeTodos").GetBoolean()
            && Prop(g, "configurarEtiquetas").GetBoolean() && Prop(g, "configurarGrades").GetBoolean());

        // Copiar um perfil leva as gerais dele junto.
        var u = await UsuarioSemGeraisAsync();
        var copiaDeRestrito = await CriarAsync(admin, "/api/permissoes/perfis", new { nome = Unico("Cópia"), copiarDeId = u.PerfilId }, HttpStatusCode.OK);
        Assert.False(Prop(Prop(copiaDeRestrito, "gerais"), "exportar").GetBoolean());
    }

    [Fact]
    public async Task Salvar_gerais_e_so_do_administrador_e_nao_vale_para_o_perfil_administrador()
    {
        var u = await UsuarioSemGeraisAsync();
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var gil = await ComoAsync(Cenario.EmailGil);
        var perfilAdmin = await Api.NoBancoAsync(C.EmpresaA, db => db.PerfisAcesso.Where(p => p.Administrador).Select(p => p.Id).FirstAsync());

        await EsperarAsync(await LigarGeraisAsync(gil, u.PerfilId, exportar: true), HttpStatusCode.Forbidden);
        await EsperarAsync(await LigarGeraisAsync(admin, perfilAdmin), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await LigarGeraisAsync(admin, 999999999), HttpStatusCode.NotFound);
    }
}
