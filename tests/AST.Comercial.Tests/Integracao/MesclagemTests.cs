using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Application.Mesclagem;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Mesclagem de clientes, contatos e negócios, permissão "Mesclar", regra do funil e varredura de duplicados.</summary>
public class MesclagemTests(ApiFixture api) : TesteApi(api)
{
    // ---- apoio ----

    private Task<long> NovoClienteAsync(string nome, Action<Cliente>? ajuste = null)
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var c = new Cliente { EmpresaId = C.EmpresaA, Nome = nome };
            ajuste?.Invoke(c);
            db.Clientes.Add(c);
            await db.SaveChangesAsync();
            return c.Id;
        });

    private Task<long> NovoContatoAsync(long clienteId, string nome, string? email = null)
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var p = new PessoaContato { EmpresaId = C.EmpresaA, Nome = nome, ClienteId = clienteId, Email = email };
            db.PessoasContato.Add(p);
            await db.SaveChangesAsync();
            return p.Id;
        });

    private Task<long> NovoCampoAsync(EntidadeAlvo alvo, string nome)
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var campo = new Campo { EmpresaId = C.EmpresaA, Nome = nome, Tipo = TipoCampo.Texto, EntidadeAlvo = alvo, Visivel = true };
            campo.GerarChaveLegivel(db.Campos.IgnoreQueryFilters().Select(c => c.Chave).ToHashSet());
            db.Campos.Add(campo);
            await db.SaveChangesAsync();
            return campo.Id;
        });

    private Task DefinirValorAsync(EntidadeAlvo alvo, long registro, long campoId, string valor)
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var campo = await db.Campos.AsNoTracking().SingleAsync(c => c.Id == campoId);
            db.ValoresCampo.Add(new ValorCampo
            {
                EmpresaId = C.EmpresaA, CampoId = campoId, CampoChave = campo.Chave, RegistroId = registro, EntidadeAlvo = alvo, ValorTexto = valor,
            });
            await db.SaveChangesAsync();
        });

    private Task EtiquetarAsync(EntidadeAlvo alvo, long registro, params long[] etiquetas)
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            foreach (var e in etiquetas) db.EtiquetasRegistro.Add(new EtiquetaRegistro { EmpresaId = C.EmpresaA, EtiquetaId = e, RegistroId = registro, EntidadeAlvo = alvo });
            await db.SaveChangesAsync();
        });

    private Task<long> NovaEtiquetaAsync(string nome)
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var e = new Etiqueta { EmpresaId = C.EmpresaA, Nome = nome };
            db.Etiquetas.Add(e);
            await db.SaveChangesAsync();
            return e.Id;
        });

    private static Task<HttpResponseMessage> MesclarAsync(HttpClient http, string recurso, long mantem, long remove, Dictionary<string, string>? escolhas = null)
        => http.PostAsJsonAsync($"/api/mesclagem/{recurso}", new { mantemId = mantem, removeId = remove, escolhas });

    private async Task<(long Funil, long Etapa)> NovoFunilAsync(bool? podeMesclar = null)
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var funil = IdDe(await CriarAsync(admin, "/odata/Funis", new { Nome = Unico("Funil mescla"), Ordem = 40 }));
        var etapa = IdDe(await CriarAsync(admin, $"/odata/Funis({funil})/Etapas", new { Nome = "Início", Ordem = 1 }));
        if (podeMesclar is { } v)
            await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({funil})", new { PodeMesclarNegocios = v }), HttpStatusCode.OK);
        return (funil, etapa);
    }

    private Task<long> NegocioNoFunilAsync(long responsavel, long funil, long etapa, Action<Negocio>? ajuste = null)
        => NovoNegocioAsync(responsavel, ajuste: n => { (n.FunilId, n.EtapaId) = (funil, etapa); ajuste?.Invoke(n); });

    /// <summary>Usuário novo num perfil copiado do Vendedor, com "Mesclar" e escopos de edição definidos para a entidade.</summary>
    private async Task<(HttpClient Http, long UsuarioId)> UsuarioComMesclarAsync(string entidade, bool mesclar, string escopoEditar = "Todos")
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var resp = await admin.PostAsJsonAsync("/api/permissoes/perfis", new { nome = Unico("Mescla"), copiarDeId = C.PerfilVendedor });
        await EsperarAsync(resp, HttpStatusCode.OK);
        var perfil = IdDe(await LerJsonAsync(resp));
        var email = $"{Guid.NewGuid():N}@teste.local";
        var usuario = IdDe(await CriarAsync(admin, "/odata/Usuarios", new { Nome = "Mescla", Email = email, Senha = ApiFixture.SenhaPadrao, PerfilAcessoId = perfil }));
        var linha = new
        {
            perfilId = perfil, entidade, podeVer = true, podeCriar = true, podeEditar = true, podeExcluir = false,
            escopo = "Todos", escopoEditar, escopoExcluir = escopoEditar, podeMesclar = mesclar,
        };
        await EsperarAsync(await admin.PutAsJsonAsync("/api/permissoes", new { permissoes = new[] { linha } }), HttpStatusCode.OK);
        return (await Api.ClienteAsync(email), usuario);
    }

    // ---- clientes ----

    [Fact]
    public async Task Mescla_clientes_move_vinculos_sem_duplicar_e_registra_historico()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var mantem = await NovoClienteAsync(Unico("Fica"), c => { c.ResponsavelId = C.Gil; });
        var remove = await NovoClienteAsync(Unico("Sai"), c => { c.ResponsavelId = C.Caio; c.Email = "sai@teste.local"; c.ChaveExterna = $"ERP-{Guid.NewGuid():N}"[..20]; });
        var chaveRemove = (await Api.NoBancoAsync(C.EmpresaA, db => db.Clientes.IgnoreQueryFilters().Where(c => c.Id == remove).Select(c => c.ChaveExterna).SingleAsync()))!;

        var contato1 = await NovoContatoAsync(remove, "Contato 1");
        var contato2 = await NovoContatoAsync(remove, "Contato 2");
        var negocio = await NovoNegocioAsync(C.Ana, ajuste: n => n.ClienteId = remove);
        var outraEtiqueta = await NovaEtiquetaAsync(Unico("Só no que sai"));
        await EtiquetarAsync(EntidadeAlvo.Cliente, mantem, C.EtiquetaVip);
        await EtiquetarAsync(EntidadeAlvo.Cliente, remove, C.EtiquetaVip, outraEtiqueta);

        var (atividade, proposta) = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var a = new Atividade { EmpresaId = C.EmpresaA, Titulo = "Ligar", ClienteId = remove, TipoAtividadeId = C.TipoTarefa };
            var p = new Proposta { EmpresaId = C.EmpresaA, Titulo = "Proposta do que sai", ClienteId = remove };
            db.Atividades.Add(a);
            db.Propostas.Add(p);
            db.ColaboradoresCliente.AddRange(
                new ColaboradorCliente { ClienteId = mantem, UsuarioId = C.Ana },
                new ColaboradorCliente { ClienteId = remove, UsuarioId = C.Ana },
                new ColaboradorCliente { ClienteId = remove, UsuarioId = C.Bruno });
            await db.SaveChangesAsync();
            return (a.Id, p.Id);
        });

        var campoFica = await NovoCampoAsync(EntidadeAlvo.Cliente, Unico("Campo A"));
        var campoSo = await NovoCampoAsync(EntidadeAlvo.Cliente, Unico("Campo B"));
        await DefinirValorAsync(EntidadeAlvo.Cliente, mantem, campoFica, "valor de quem fica");
        await DefinirValorAsync(EntidadeAlvo.Cliente, remove, campoFica, "valor de quem sai");
        await DefinirValorAsync(EntidadeAlvo.Cliente, remove, campoSo, "só no que sai");

        var corpo = await EsperarAsync(await MesclarAsync(admin, "clientes", mantem, remove,
            new() { ["Email"] = "remove", [$"campo:{campoFica}"] = "remove", [$"campo:{campoSo}"] = "remove" }), HttpStatusCode.OK);
        Assert.Contains("Contatos", corpo);

        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var fica = await db.Clientes.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == mantem);
            var saiu = await db.Clientes.IgnoreQueryFilters().AsNoTracking().SingleAsync(c => c.Id == remove);
            Assert.True(fica.Ativo);
            Assert.False(saiu.Ativo);
            Assert.Equal("sai@teste.local", fica.Email);

            Assert.Equal(2, await db.PessoasContato.CountAsync(p => p.ClienteId == mantem && (p.Id == contato1 || p.Id == contato2)));
            Assert.Equal(mantem, (await db.Negocios.IgnoreQueryFilters().SingleAsync(n => n.Id == negocio)).ClienteId);
            Assert.Equal(mantem, (await db.Atividades.IgnoreQueryFilters().SingleAsync(a => a.Id == atividade)).ClienteId);
            Assert.Equal(mantem, (await db.Propostas.IgnoreQueryFilters().SingleAsync(p => p.Id == proposta)).ClienteId);

            // Etiqueta que os dois tinham fica uma vez só; a outra vem junto.
            var etiquetas = await db.EtiquetasRegistro.IgnoreQueryFilters()
                .Where(e => e.EntidadeAlvo == EntidadeAlvo.Cliente && e.RegistroId == mantem && e.Ativo).Select(e => e.EtiquetaId).ToListAsync();
            Assert.Equal(2, etiquetas.Count);
            Assert.Contains(C.EtiquetaVip, etiquetas);
            Assert.Contains(outraEtiqueta, etiquetas);

            // Colaboradores sem repetir; o responsável do que saiu (Caio) não perde o acesso.
            var colaboradores = await db.ColaboradoresCliente.Where(c => c.ClienteId == mantem).Select(c => c.UsuarioId).ToListAsync();
            Assert.Equal(3, colaboradores.Count);
            Assert.Contains(C.Ana, colaboradores);
            Assert.Contains(C.Bruno, colaboradores);
            Assert.Contains(C.Caio, colaboradores);
            Assert.Empty(await db.ColaboradoresCliente.Where(c => c.ClienteId == remove).ToListAsync());

            // Valores personalizados: o escolhido (e o que só existia no que sai) ficam; os do que sai são inativados.
            var valores = await db.ValoresCampo.IgnoreQueryFilters().Where(v => v.EntidadeAlvo == EntidadeAlvo.Cliente && v.RegistroId == mantem && v.Ativo).ToListAsync();
            Assert.Equal("valor de quem sai", valores.Single(v => v.CampoId == campoFica).ValorTexto);
            Assert.Equal("só no que sai", valores.Single(v => v.CampoId == campoSo).ValorTexto);
            Assert.DoesNotContain(await db.ValoresCampo.IgnoreQueryFilters().Where(v => v.EntidadeAlvo == EntidadeAlvo.Cliente && v.RegistroId == remove).ToListAsync(), v => v.Ativo);

            // Chave externa: o que fica a herda (não tinha), o que sai a perde, e fica guardada para não recriar.
            Assert.Equal(chaveRemove, fica.ChaveExterna);
            Assert.Null(saiu.ChaveExterna);
            Assert.Equal(mantem, await ChavesExternasMescladas.ResolverAsync(db, EntidadeAlvo.Cliente, chaveRemove, C.EmpresaA, CancellationToken.None));

            // Histórico do que fica.
            var historico = await db.RegistrosAlteracao.AsNoTracking()
                .Where(r => r.EntidadeAlvo == EntidadeAlvo.Cliente && r.RegistroId == mantem && r.Acao == "Mesclagem").ToListAsync();
            Assert.Contains($"Mesclado com #{remove}", Assert.Single(historico).Titulo);
        });

        // O que saiu deixou de existir para a API (exclusão lógica).
        await EsperarAsync(await admin.GetAsync($"/odata/Clientes({remove})"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Chave_externa_do_que_sai_e_guardada_quando_o_que_fica_ja_tem_a_dele()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var chaveFica = $"F-{Guid.NewGuid():N}";
        var chaveSai = $"S-{Guid.NewGuid():N}";
        var mantem = await NovoClienteAsync(Unico("Com chave"), c => c.ChaveExterna = chaveFica);
        var remove = await NovoClienteAsync(Unico("Outra chave"), c => c.ChaveExterna = chaveSai);

        await EsperarAsync(await MesclarAsync(admin, "clientes", mantem, remove), HttpStatusCode.OK);

        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            Assert.Equal(chaveFica, (await db.Clientes.IgnoreQueryFilters().SingleAsync(c => c.Id == mantem)).ChaveExterna);
            Assert.Equal(mantem, await ChavesExternasMescladas.ResolverAsync(db, EntidadeAlvo.Cliente, chaveSai, C.EmpresaA, CancellationToken.None));
            Assert.Null(await ChavesExternasMescladas.ResolverAsync(db, EntidadeAlvo.Cliente, "chave-inexistente", C.EmpresaA, CancellationToken.None));
        });
    }

    [Fact]
    public async Task Escolha_campo_a_campo_e_comparacao_lado_a_lado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var nomeFica = Unico("Nome fica");
        var mantem = await NovoClienteAsync(nomeFica, c => { c.Telefone = "1111"; c.Cidade = "Recife"; });
        var remove = await NovoClienteAsync(Unico("Nome sai"), c => { c.Telefone = "2222"; c.Cidade = "Recife"; c.Email = "novo@teste.local"; });

        var comparacao = await LerJsonAsync(await admin.GetAsync($"/api/mesclagem/clientes/comparar?mantemId={mantem}&removeId={remove}"));
        var campos = Prop(comparacao, "campos").EnumerateArray().ToDictionary(c => Prop(c, "chave").GetString()!);
        Assert.True(Prop(campos["Telefone"], "diferente").GetBoolean());
        Assert.False(Prop(campos["Cidade"], "diferente").GetBoolean());
        // Vazio no que fica e preenchido no que sai: a tela sugere o valor do que sai.
        Assert.Equal("remove", Prop(campos["Email"], "padrao").GetString());
        Assert.Equal("mantem", Prop(campos["Telefone"], "padrao").GetString());

        await EsperarAsync(await MesclarAsync(admin, "clientes", mantem, remove, new() { ["Telefone"] = "remove", ["Email"] = "remove" }), HttpStatusCode.OK);

        var fica = await Api.NoBancoAsync(C.EmpresaA, db => db.Clientes.AsNoTracking().SingleAsync(c => c.Id == mantem));
        Assert.Equal(nomeFica, fica.Nome);
        Assert.Equal("2222", fica.Telefone);
        Assert.Equal("novo@teste.local", fica.Email);
        Assert.Equal("Recife", fica.Cidade);
    }

    [Fact]
    public async Task Escolha_invalida_ou_registros_iguais_sao_recusados()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var a = await NovoClienteAsync(Unico("A"));
        var b = await NovoClienteAsync(Unico("B"));

        await EsperarAsync(await MesclarAsync(admin, "clientes", a, a), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await MesclarAsync(admin, "clientes", a, b, new() { ["Nome"] = "talvez" }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await MesclarAsync(admin, "clientes", a, b, new() { ["CampoQueNaoExiste"] = "remove" }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await MesclarAsync(admin, "clientes", a, 999999999), HttpStatusCode.NotFound);
        await EsperarAsync(await MesclarAsync(admin, "produtos", a, b), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Cliente_de_outra_empresa_nao_e_encontrado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var a = await NovoClienteAsync(Unico("Da A"));
        await EsperarAsync(await MesclarAsync(admin, "clientes", a, C.ClienteB), HttpStatusCode.NotFound);
    }

    // ---- permissões ----

    [Fact]
    public async Task Perfil_sem_a_permissao_mesclar_e_recusado_e_o_gestor_pode()
    {
        var a = await NovoClienteAsync(Unico("P1"));
        var b = await NovoClienteAsync(Unico("P2"));
        using var ana = await ComoAsync(Cenario.EmailAna);
        using var gil = await ComoAsync(Cenario.EmailGil);

        var corpo = await EsperarAsync(await MesclarAsync(ana, "clientes", a, b), HttpStatusCode.Forbidden);
        Assert.Contains("mesclar", corpo);
        await EsperarAsync(await ana.GetAsync($"/api/mesclagem/clientes/comparar?mantemId={a}&removeId={b}"), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.GetAsync("/api/mesclagem/clientes/duplicados"), HttpStatusCode.Forbidden);

        Assert.Contains("\"podeMesclar\":false", await (await ana.GetAsync("/api/permissoes/minhas")).Content.ReadAsStringAsync());
        Assert.Contains("\"podeMesclar\":true", await (await gil.GetAsync("/api/permissoes/minhas")).Content.ReadAsStringAsync());

        // Nada mudou.
        Assert.True(await Api.NoBancoAsync(C.EmpresaA, db => db.Clientes.AnyAsync(c => c.Id == b)));
        await EsperarAsync(await MesclarAsync(gil, "clientes", a, b), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Mesclar_exige_poder_editar_os_dois_registros()
    {
        var (http, usuario) = await UsuarioComMesclarAsync("Negocio", mesclar: true, escopoEditar: "Proprios");
        using var _ = http;
        var meu = await NovoNegocioAsync(usuario, titulo: "Meu");
        var meuSegundo = await NovoNegocioAsync(usuario, titulo: "Meu segundo");
        var doCaio = await NovoNegocioAsync(C.Caio, titulo: "Do Caio");

        // Os dois são dele: pode.
        await EsperarAsync(await MesclarAsync(http, "negocios", meu, meuSegundo), HttpStatusCode.OK);

        // Um deles é de outro responsável: o escopo de edição do perfil recusa, e nada é gravado.
        var outroMeu = await NovoNegocioAsync(usuario, titulo: "Outro meu");
        await EsperarAsync(await MesclarAsync(http, "negocios", outroMeu, doCaio), HttpStatusCode.Forbidden);
        await EsperarAsync(await MesclarAsync(http, "negocios", doCaio, outroMeu), HttpStatusCode.Forbidden);
        Assert.True((await LerNegocioAsync(doCaio)).Ativo);
        Assert.True((await LerNegocioAsync(outroMeu)).Ativo);
    }

    [Fact]
    public async Task Permissao_de_mesclar_e_por_entidade()
    {
        var (http, _) = await UsuarioComMesclarAsync("Cliente", mesclar: true);
        using var __ = http;
        var a = await NovoClienteAsync(Unico("E1"));
        var b = await NovoClienteAsync(Unico("E2"));
        var n1 = await NovoNegocioAsync(C.AdminA);
        var n2 = await NovoNegocioAsync(C.AdminA);

        await EsperarAsync(await MesclarAsync(http, "negocios", n1, n2), HttpStatusCode.Forbidden);
        await EsperarAsync(await MesclarAsync(http, "clientes", a, b), HttpStatusCode.OK);
    }

    // ---- negócios e funil ----

    [Fact]
    public async Task Mescla_negocios_move_vinculos_e_aplica_o_valor_escolhido()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var mantem = await NovoNegocioAsync(C.Ana, 1000m, "Negócio que fica");
        var remove = await NovoNegocioAsync(C.Bruno, 2500m, "Negócio que sai");
        await EtiquetarAsync(EntidadeAlvo.Negocio, mantem, C.EtiquetaVip);
        await EtiquetarAsync(EntidadeAlvo.Negocio, remove, C.EtiquetaVip);

        var (atividade, proposta) = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var a = new Atividade { EmpresaId = C.EmpresaA, Titulo = "Reunião", NegocioId = remove, TipoAtividadeId = C.TipoTarefa };
            var p = new Proposta { EmpresaId = C.EmpresaA, Titulo = "Proposta", NegocioId = remove };
            db.Atividades.Add(a);
            db.Propostas.Add(p);
            db.ItensNegocio.Add(new ItemNegocio { EmpresaId = C.EmpresaA, NegocioId = mantem, Descricao = "Item que fica", Ordem = 1, Total = 1 });
            db.ItensNegocio.Add(new ItemNegocio { EmpresaId = C.EmpresaA, NegocioId = remove, Descricao = "Item que sai", Ordem = 1, Total = 1 });
            db.ColaboradoresNegocio.Add(new ColaboradorNegocio { NegocioId = remove, UsuarioId = C.Dora });
            await db.SaveChangesAsync();
            return (a.Id, p.Id);
        });

        await EsperarAsync(await MesclarAsync(admin, "negocios", mantem, remove, new() { ["Valor"] = "remove" }), HttpStatusCode.OK);

        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var fica = await db.Negocios.IgnoreQueryFilters().AsNoTracking().SingleAsync(n => n.Id == mantem);
            Assert.Equal(2500m, fica.Valor);
            Assert.Equal("Negócio que fica", fica.Titulo);
            Assert.False((await db.Negocios.IgnoreQueryFilters().AsNoTracking().SingleAsync(n => n.Id == remove)).Ativo);
            Assert.Equal(mantem, (await db.Atividades.IgnoreQueryFilters().SingleAsync(a => a.Id == atividade)).NegocioId);
            Assert.Equal(mantem, (await db.Propostas.IgnoreQueryFilters().SingleAsync(p => p.Id == proposta)).NegocioId);
            var itens = await db.ItensNegocio.IgnoreQueryFilters().Where(i => i.NegocioId == mantem).OrderBy(i => i.Ordem).Select(i => i.Descricao).ToListAsync();
            Assert.Equal(["Item que fica", "Item que sai"], itens);
            Assert.Equal(1, await db.EtiquetasRegistro.CountAsync(e => e.EntidadeAlvo == EntidadeAlvo.Negocio && e.RegistroId == mantem));
            // Colaborador do que saiu e o responsável dele (Bruno) passam a colaborar; Ana segue como responsável.
            var colaboradores = await db.ColaboradoresNegocio.Where(c => c.NegocioId == mantem).Select(c => c.UsuarioId).ToListAsync();
            Assert.Contains(C.Dora, colaboradores);
            Assert.Contains(C.Bruno, colaboradores);
            Assert.DoesNotContain(C.Ana, colaboradores);
        });
    }

    [Fact]
    public async Task Funil_que_nao_permite_mesclar_recusa_e_liberar_vale_na_hora()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (funil, etapa) = await NovoFunilAsync(podeMesclar: false);
        var a = await NegocioNoFunilAsync(C.Ana, funil, etapa);
        var b = await NegocioNoFunilAsync(C.Ana, funil, etapa);

        var corpo = await EsperarAsync(await MesclarAsync(admin, "negocios", a, b), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("não permite mesclar", corpo);
        Assert.True((await LerNegocioAsync(b)).Ativo);

        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({funil})", new { PodeMesclarNegocios = true }), HttpStatusCode.OK);
        await EsperarAsync(await MesclarAsync(admin, "negocios", a, b), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Funil_novo_permite_mesclar_por_padrao()
    {
        var (funil, _) = await NovoFunilAsync();
        var f = await Api.NoBancoAsync(C.EmpresaA, db => db.Funis.AsNoTracking().SingleAsync(x => x.Id == funil));
        Assert.True(f.PodeMesclarNegocios);
    }

    [Fact]
    public async Task Negocios_de_funis_diferentes_nao_se_mesclam()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var (outroFunil, outraEtapa) = await NovoFunilAsync();
        var a = await NovoNegocioAsync(C.Ana);
        var b = await NegocioNoFunilAsync(C.Ana, outroFunil, outraEtapa);

        var corpo = await EsperarAsync(await MesclarAsync(admin, "negocios", a, b), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("funis diferentes", corpo);
        Assert.True((await LerNegocioAsync(b)).Ativo);
    }

    // ---- contatos ----

    [Fact]
    public async Task Mescla_contatos_do_mesmo_cliente_e_recusa_de_clientes_diferentes()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var cliente = await NovoClienteAsync(Unico("Cliente dos contatos"));
        var outroCliente = await NovoClienteAsync(Unico("Outro cliente"));
        var mantem = await NovoContatoAsync(cliente, "Maria Souza");
        var remove = await NovoContatoAsync(cliente, "Maria S.", "maria@teste.local");
        var deOutro = await NovoContatoAsync(outroCliente, "Maria Souza");
        var negocio = await NovoNegocioAsync(C.Ana, ajuste: n => { n.ClienteId = cliente; n.PessoaContatoId = remove; });
        var atividade = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var a = new Atividade { EmpresaId = C.EmpresaA, Titulo = "Ligar para Maria", PessoaContatoId = remove, TipoAtividadeId = C.TipoTarefa };
            db.Atividades.Add(a);
            await db.SaveChangesAsync();
            return a.Id;
        });

        var recusa = await EsperarAsync(await MesclarAsync(admin, "contatos", mantem, deOutro), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("mesmo cliente", recusa);

        await EsperarAsync(await MesclarAsync(admin, "contatos", mantem, remove, new() { ["Email"] = "remove" }), HttpStatusCode.OK);

        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            Assert.Equal("maria@teste.local", (await db.PessoasContato.AsNoTracking().SingleAsync(p => p.Id == mantem)).Email);
            Assert.False((await db.PessoasContato.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Id == remove)).Ativo);
            Assert.Equal(mantem, (await db.Negocios.IgnoreQueryFilters().SingleAsync(n => n.Id == negocio)).PessoaContatoId);
            Assert.Equal(mantem, (await db.Atividades.IgnoreQueryFilters().SingleAsync(a => a.Id == atividade)).PessoaContatoId);
        });
    }

    // ---- varredura ----

    private static async Task<JsonElement?> AcharGrupoAsync(HttpClient http, string recurso, string criterio, params long[] ids)
    {
        for (var pagina = 1; pagina <= 20; pagina++)
        {
            var resp = await http.GetAsync($"/api/mesclagem/{recurso}/duplicados?criterio={criterio}&pagina={pagina}&tamanho=50");
            await EsperarAsync(resp, HttpStatusCode.OK);
            var json = await LerJsonAsync(resp);
            foreach (var g in Prop(json, "grupos").EnumerateArray())
            {
                var membros = Prop(g, "registros").EnumerateArray().Select(r => Prop(r, "id").GetInt64()).ToHashSet();
                if (ids.All(membros.Contains)) return g;
            }
            if (pagina * 50 >= Prop(json, "total").GetInt32()) break;
        }
        return null;
    }

    [Fact]
    public async Task Varredura_encontra_clientes_com_mesmo_documento_nome_email_e_telefone()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var digitos = string.Concat(Enumerable.Range(0, 14).Select(_ => Random.Shared.Next(10)));
        var formatado = $"{digitos[..2]}.{digitos[2..5]}.{digitos[5..8]}/{digitos[8..12]}-{digitos[12..]}";
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var email = $"dup-{sufixo}@teste.local";
        var fone = $"9{Random.Shared.NextInt64(10_000_000_000, 99_999_999_999)}";

        var d1 = await NovoClienteAsync(Unico("Doc 1"), c => c.Documento = digitos);
        var d2 = await NovoClienteAsync(Unico("Doc 2"), c => c.Documento = formatado);
        var n1 = await NovoClienteAsync($"Padaria São João {sufixo}");
        var n2 = await NovoClienteAsync($"  padaria sao joao {sufixo.ToUpperInvariant()} ".ToLowerInvariant());
        var e1 = await NovoClienteAsync(Unico("Mail 1"), c => c.Email = email);
        var e2 = await NovoClienteAsync(Unico("Mail 2"), c => c.Email = email.ToUpperInvariant());
        var t1 = await NovoClienteAsync(Unico("Fone 1"), c => c.Telefone = fone);
        var t2 = await NovoClienteAsync(Unico("Fone 2"), c => c.Telefone = $"({fone[..2]}) {fone[2..7]}-{fone[7..]}");
        var unico = await NovoClienteAsync(Unico("Sem repetição"), c => { c.Documento = "99999999999999"; c.Email = $"solo-{sufixo}@teste.local"; });

        Assert.NotNull(await AcharGrupoAsync(admin, "clientes", "documento", d1, d2));
        Assert.NotNull(await AcharGrupoAsync(admin, "clientes", "nome", n1, n2));
        Assert.NotNull(await AcharGrupoAsync(admin, "clientes", "email", e1, e2));
        Assert.NotNull(await AcharGrupoAsync(admin, "clientes", "telefone", t1, t2));
        Assert.Null(await AcharGrupoAsync(admin, "clientes", "email", unico, e1));

        // Paginação: uma página de 1 grupo, com o total de grupos no banco.
        var pagina = await LerJsonAsync(await admin.GetAsync("/api/mesclagem/clientes/duplicados?criterio=documento&pagina=1&tamanho=1"));
        Assert.Single(Prop(pagina, "grupos").EnumerateArray());
        Assert.True(Prop(pagina, "total").GetInt32() >= 1);
        await EsperarAsync(await admin.GetAsync("/api/mesclagem/clientes/duplicados?criterio=outro"), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await admin.GetAsync("/api/mesclagem/negocios/duplicados"), HttpStatusCode.UnprocessableEntity);

        // Depois de mesclar, o par deixa de aparecer.
        await EsperarAsync(await MesclarAsync(admin, "clientes", d1, d2), HttpStatusCode.OK);
        Assert.Null(await AcharGrupoAsync(admin, "clientes", "documento", d1, d2));
    }

    [Fact]
    public async Task Varredura_encontra_contatos_com_mesmo_email_ou_nome_no_mesmo_cliente()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var sufixo = Guid.NewGuid().ToString("N")[..8];
        var cliente = await NovoClienteAsync(Unico("Cliente da varredura"));
        var outro = await NovoClienteAsync(Unico("Outro da varredura"));
        var email = $"contato-{sufixo}@teste.local";

        var e1 = await NovoContatoAsync(cliente, "João da Silva", email);
        var e2 = await NovoContatoAsync(cliente, "J. Silva", email.ToUpperInvariant());
        var eOutroCliente = await NovoContatoAsync(outro, "João da Silva", email);
        var n1 = await NovoContatoAsync(cliente, $"Ana Conceição {sufixo}");
        var n2 = await NovoContatoAsync(cliente, $"ana conceicao {sufixo}");
        var nOutroCliente = await NovoContatoAsync(outro, $"Ana Conceição {sufixo}");

        Assert.NotNull(await AcharGrupoAsync(admin, "contatos", "email", e1, e2));
        Assert.NotNull(await AcharGrupoAsync(admin, "contatos", "nome", n1, n2));
        // Contatos de clientes diferentes não entram no mesmo grupo (só se mesclam dentro do cliente).
        Assert.Null(await AcharGrupoAsync(admin, "contatos", "email", e1, eOutroCliente));
        Assert.Null(await AcharGrupoAsync(admin, "contatos", "nome", n1, nOutroCliente));
    }
}
