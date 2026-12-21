using System.Net;
using System.Net.Http.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Funil e kanban (paridade 1.16, 1.18, 1.24, 10.3): negócios com atualização não lida, usuário de automação,
/// abrir janela do produto / propostas em tela cheia e campos do card.
/// </summary>
public class FunilNaoLidosTests(ApiFixture api) : TesteApi(api)
{
    private Task<(long Funil, long Etapa1, long Etapa2)> FunilAsync(Action<Funil>? ajuste = null)
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var funil = new Funil { EmpresaId = C.EmpresaA, Nome = Unico("Funil novidades"), Ordem = 90 };
            ajuste?.Invoke(funil);
            db.Funis.Add(funil);
            await db.SaveChangesAsync();
            var e1 = new EtapaFunil { EmpresaId = C.EmpresaA, FunilId = funil.Id, Nome = "Entrada", Ordem = 1 };
            var e2 = new EtapaFunil { EmpresaId = C.EmpresaA, FunilId = funil.Id, Nome = "Saída", Ordem = 2 };
            db.EtapasFunil.AddRange(e1, e2);
            await db.SaveChangesAsync();
            return (funil.Id, e1.Id, e2.Id);
        });

    private Task<long> NegocioAsync(long responsavel, long funil, long etapa)
        => NovoNegocioAsync(responsavel, funilId: funil, ajuste: n => n.EtapaId = etapa);

    private static async Task<List<long>> NaoLidosAsync(HttpClient http, long? funil = null)
        => (await http.GetFromJsonAsync<List<long>>("/api/negocios/nao-lidos" + (funil is null ? "" : $"?funilId={funil}")))!;

    private static Task<HttpResponseMessage> AbrirAsync(HttpClient http, long negocio) => http.PostAsync($"/api/negocios/{negocio}/lido", null);

    private static async Task AlterarAsync(HttpClient http, long negocio, string titulo)
        => await EsperarAsync(await PatchAsync(http, $"/odata/Negocios({negocio})", new { Titulo = titulo }), HttpStatusCode.OK);

    // ------------------------------------------------------------------ 1.16 não lido

    [Fact]
    public async Task Fica_nao_lido_para_o_responsavel_quando_outro_altera_some_ao_abrir_e_nao_marca_quem_alterou()
    {
        var (funil, e1, _) = await FunilAsync(f => f.DestacarNaoLidos = true);
        var negocio = await NegocioAsync(C.Ana, funil, e1);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);

        await EsperarAsync(await AbrirAsync(ana, negocio), HttpStatusCode.NoContent);
        Assert.DoesNotContain(negocio, await NaoLidosAsync(ana, funil));

        await AlterarAsync(admin, negocio, Unico("Alterado pelo admin"));
        Assert.Contains(negocio, await NaoLidosAsync(ana, funil));
        // O filtro "Com novidades" usa estes ids no OData.
        var filtrados = await IdsVisiveisAsync(ana, negocio);
        Assert.Contains(negocio, filtrados);
        var lista = await ListaAsync(ana, $"/odata/Negocios?$select=Id&$filter=Id in ({negocio})");
        Assert.Equal(negocio, IdDe(Assert.Single(lista)));
        // Quem alterou não é avisado (nem o administrador, que não é responsável nem colaborador).
        Assert.DoesNotContain(negocio, await NaoLidosAsync(admin, funil));

        await AbrirAsync(ana, negocio);
        Assert.DoesNotContain(negocio, await NaoLidosAsync(ana, funil));

        // O que a própria pessoa altera não a avisa.
        await AlterarAsync(ana, negocio, Unico("Alterado pela Ana"));
        Assert.DoesNotContain(negocio, await NaoLidosAsync(ana, funil));

        // Atividade e interação de outra pessoa também contam.
        await EsperarAsync(await admin.PostAsJsonAsync("/odata/Atividades", new { Titulo = Unico("Ligar"), NegocioId = negocio, ClienteId = C.ClienteA, ResponsavelId = C.Ana }), HttpStatusCode.Created);
        Assert.Contains(negocio, await NaoLidosAsync(ana, funil));
        await AbrirAsync(ana, negocio);
        await EsperarAsync(await admin.PostAsJsonAsync($"/api/negocios/{negocio}/interacoes", new { texto = "Falei com o cliente." }), HttpStatusCode.Created);
        Assert.Contains(negocio, await NaoLidosAsync(ana, funil));
        await AbrirAsync(ana, negocio);
        Assert.DoesNotContain(negocio, await NaoLidosAsync(ana, funil));
    }

    [Fact]
    public async Task Colaborador_tambem_recebe_o_nao_lido_e_o_funil_sem_a_opcao_nunca_marca()
    {
        var (comOpcao, e1, _) = await FunilAsync(f => f.DestacarNaoLidos = true);
        var (semOpcao, s1, _) = await FunilAsync();
        var doColab = await NegocioAsync(C.Caio, comOpcao, e1);
        var semMarca = await NegocioAsync(C.Ana, semOpcao, s1);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await admin.PutAsJsonAsync($"/api/negocios/{doColab}/colaboradores", new { usuarioIds = new[] { C.Ana } }), HttpStatusCode.OK);
        await AbrirAsync(ana, doColab);
        await AbrirAsync(ana, semMarca);
        Assert.DoesNotContain(doColab, await NaoLidosAsync(ana));

        await AlterarAsync(admin, doColab, Unico("Mudou"));
        await AlterarAsync(admin, semMarca, Unico("Mudou"));
        var lista = await NaoLidosAsync(ana);
        Assert.Contains(doColab, lista);
        Assert.DoesNotContain(semMarca, lista);
        // Quem não é responsável nem colaborador não vê o ponto.
        using var bruno = await ComoAsync(Cenario.EmailBruno);
        Assert.DoesNotContain(doColab, await NaoLidosAsync(bruno));
    }

    [Fact]
    public async Task Abrir_um_negocio_que_o_usuario_nao_ve_e_recusado()
    {
        var (funil, e1, _) = await FunilAsync(f => f.DestacarNaoLidos = true);
        var doCaio = await NegocioAsync(C.Caio, funil, e1);
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await AbrirAsync(ana, doCaio), HttpStatusCode.NotFound);
    }

    // ------------------------------------------------------------------ 1.18 usuário de automação

    private async Task<long> AutomacaoMoverAsync(HttpClient admin, string marca, long etapaDestino)
    {
        var resp = await admin.PostAsJsonAsync("/api/automacoes", new
        {
            nome = $"Mover {marca}", entidadeAlvo = "Negocio", gatilho = "Criado", ativo = true,
            filtros = new[] { new { grupo = 0, campoReferencia = "Titulo", operador = "Contem", valor = marca } },
            acoes = new object[] { new { tipo = "MoverEtapa", configuracao = new { etapaId = etapaDestino } } },
        });
        await EsperarAsync(resp, HttpStatusCode.Created);
        return IdDe(await LerJsonAsync(resp));
    }

    private Task<RegistroAlteracao> UltimaAlteracaoAsync(long negocio)
        => Api.NoBancoAsync(C.EmpresaA, db => db.RegistrosAlteracao.AsNoTracking()
            .Where(r => r.EntidadeAlvo == EntidadeAlvo.Negocio && r.RegistroId == negocio && r.Acao == "Alteracao")
            .OrderByDescending(r => r.Id).FirstAsync());

    [Fact]
    public async Task Automacao_assina_como_usuario_de_automacao_so_quando_o_funil_pede()
    {
        var marca = Guid.NewGuid().ToString("N")[..10];
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var (ligado, l1, l2) = await FunilAsync(f => { f.AutomacoesComUsuarioAutomacao = true; f.DestacarNaoLidos = true; });
        var (desligado, d1, d2) = await FunilAsync();
        await AutomacaoMoverAsync(admin, marca + "L", l2);
        await AutomacaoMoverAsync(admin, marca + "D", d2);

        async Task<long> CriarAsync2(string sufixo, long f, long e) => IdDe(await CriarAsync(admin, "/odata/Negocios", new
        {
            Titulo = $"Auto {marca}{sufixo}", ClienteId = C.ClienteA, FunilId = f, EtapaId = e, Valor = 10m, ResponsavelId = C.Ana,
        }));
        var comUsuario = await CriarAsync2("L", ligado, l1);
        var semUsuario = await CriarAsync2("D", desligado, d1);
        await AbrirAsync(ana, comUsuario);
        await Api.ProcessarFilaAsync(comUsuario);
        await Api.ProcessarFilaAsync(semUsuario);
        Assert.Equal(l2, (await LerNegocioAsync(comUsuario)).EtapaId);
        Assert.Equal(d2, (await LerNegocioAsync(semUsuario)).EtapaId);

        var automacoes = await Api.NoBancoAsync(C.EmpresaA, db => db.Usuarios.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.EmpresaId == C.EmpresaA && u.UsuarioAutomacao).ToListAsync());
        var tecnico = Assert.Single(automacoes);
        Assert.Equal(TipoUsuario.Integracao, tecnico.Tipo);
        Assert.Null(tecnico.SenhaHash);
        Assert.Null(tecnico.TokenIntegracao);

        var ligadoReg = await UltimaAlteracaoAsync(comUsuario);
        Assert.Equal(tecnico.Id, ligadoReg.UsuarioId);
        Assert.Equal("Usuário de automação", ligadoReg.Usuario);
        Assert.Equal("Usuário de automação", ligadoReg.UsuarioNome);
        var desligadoReg = await UltimaAlteracaoAsync(semUsuario);
        Assert.Null(desligadoReg.UsuarioId);
        Assert.StartsWith("Automação", desligadoReg.Usuario);
        Assert.NotEqual("Usuário de automação", desligadoReg.Usuario);

        // A alteração da automação conta como "de outra pessoa" para o responsável.
        Assert.Contains(comUsuario, await NaoLidosAsync(ana, ligado));

        // Fora das listas de usuários e sem entrada.
        var emails = (await ListaAsync(admin, "/odata/Usuarios?$select=Email")).Select(u => Prop(u, "Email").GetString()).ToList();
        Assert.DoesNotContain(tecnico.Email, emails);
        using var anonimo = Api.ClienteAnonimo();
        await EsperarAsync(await anonimo.PostAsJsonAsync("/api/autenticacao/login", new { email = tecnico.Email, senha = ApiFixture.SenhaPadrao }), HttpStatusCode.Unauthorized);
    }

    // ------------------------------------------------------------------ 1.24 janela do produto e tela cheia

    [Fact]
    public async Task Opcoes_do_funil_nascem_desligadas_e_sao_gravadas()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = IdDe(await CriarAsync(admin, "/odata/Funis", new { Nome = Unico("Opções novas"), Ordem = 91 }));
        var f = await Api.NoBancoAsync(C.EmpresaA, db => db.Funis.AsNoTracking().SingleAsync(x => x.Id == id));
        Assert.False(f.DestacarNaoLidos);
        Assert.False(f.AutomacoesComUsuarioAutomacao);
        Assert.False(f.AbrirJanelaProdutoAoAdicionar);
        Assert.False(f.AbrirPropostasEmTelaCheia);
        Assert.Empty(f.CamposCard);

        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({id})", new
        {
            DestacarNaoLidos = true, AutomacoesComUsuarioAutomacao = true, AbrirJanelaProdutoAoAdicionar = true, AbrirPropostasEmTelaCheia = true,
        }), HttpStatusCode.OK);
        var lido = (await ListaAsync(admin, $"/odata/Funis?$filter=Id eq {id}")).Single();
        foreach (var campo in new[] { "DestacarNaoLidos", "AutomacoesComUsuarioAutomacao", "AbrirJanelaProdutoAoAdicionar", "AbrirPropostasEmTelaCheia" })
            Assert.True(Prop(lido, campo).GetBoolean(), campo);

        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({id})", new { AbrirJanelaProdutoAoAdicionar = false }), HttpStatusCode.OK);
        var depois = await Api.NoBancoAsync(C.EmpresaA, db => db.Funis.AsNoTracking().SingleAsync(x => x.Id == id));
        Assert.False(depois.AbrirJanelaProdutoAoAdicionar);
        Assert.True(depois.AbrirPropostasEmTelaCheia);
    }

    // ------------------------------------------------------------------ 10.3 campos do card

    private Task<long> CampoNegocioAsync(string nome)
        => Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var campo = new Campo { EmpresaId = C.EmpresaA, Nome = nome, Tipo = TipoCampo.Texto, EntidadeAlvo = EntidadeAlvo.Negocio, Visivel = true, Ativo = true };
            campo.GerarChaveLegivel(new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            campo.Chave += Guid.NewGuid().ToString("N")[..6];
            db.Campos.Add(campo);
            await db.SaveChangesAsync();
            return campo.Id;
        });

    [Fact]
    public async Task Campos_do_card_sao_gravados_em_ordem_e_validados()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var id = IdDe(await CriarAsync(admin, "/odata/Funis", new { Nome = Unico("Card"), Ordem = 92 }));
        var campo = await CampoNegocioAsync(Unico("Origem"));

        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({id})", new { CamposCard = new[] { "valor", $"campo:{campo}", " cliente ", "valor", "" } }), HttpStatusCode.OK);
        var f = await Api.NoBancoAsync(C.EmpresaA, db => db.Funis.AsNoTracking().SingleAsync(x => x.Id == id));
        Assert.Equal(["valor", $"campo:{campo}", "cliente"], f.CamposCard);

        // Seis cabem; sete não.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({id})", new { CamposCard = new[] { "cliente", "responsavel", "saude", "valor", "diasEtapa", "etiquetas" } }), HttpStatusCode.OK);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({id})", new { CamposCard = new[] { "cliente", "responsavel", "saude", "valor", "diasEtapa", "etiquetas", "previsao" } }), HttpStatusCode.UnprocessableEntity);
        // Campo que não existe: do sistema, personalizado, de outra entidade ou nativo.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({id})", new { CamposCard = new[] { "inexistente" } }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({id})", new { CamposCard = new[] { "campo:999999999" } }), HttpStatusCode.UnprocessableEntity);
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({id})", new { CamposCard = new[] { "campo:abc" } }), HttpStatusCode.UnprocessableEntity);
        var nativo = await Api.NoBancoAsync(C.EmpresaA, db => db.Campos.AsNoTracking().Where(c => c.Nativo && c.EntidadeAlvo == EntidadeAlvo.Negocio).Select(c => c.Id).FirstAsync());
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({id})", new { CamposCard = new[] { $"campo:{nativo}" } }), HttpStatusCode.UnprocessableEntity);
        var cliente = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var c = new Campo { EmpresaId = C.EmpresaA, Nome = Unico("Do cliente"), Tipo = TipoCampo.Texto, EntidadeAlvo = EntidadeAlvo.Cliente, Visivel = true, Ativo = true };
            c.GerarChaveLegivel(new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            c.Chave += Guid.NewGuid().ToString("N")[..6];
            db.Campos.Add(c);
            await db.SaveChangesAsync();
            return c.Id;
        });
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({id})", new { CamposCard = new[] { $"campo:{cliente}" } }), HttpStatusCode.UnprocessableEntity);
        // A recusa não altera o que estava gravado.
        var depois = await Api.NoBancoAsync(C.EmpresaA, db => db.Funis.AsNoTracking().SingleAsync(x => x.Id == id));
        Assert.Equal(6, depois.CamposCard.Count);

        // Lista vazia volta ao card padrão.
        await EsperarAsync(await PatchAsync(admin, $"/odata/Funis({id})", new { CamposCard = Array.Empty<string>() }), HttpStatusCode.OK);
        Assert.Empty((await Api.NoBancoAsync(C.EmpresaA, db => db.Funis.AsNoTracking().SingleAsync(x => x.Id == id))).CamposCard);
    }

    [Fact]
    public async Task Valores_dos_campos_do_card_vem_numa_consulta_so_e_respeitam_o_escopo()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        using var ana = await ComoAsync(Cenario.EmailAna);
        var campo = await CampoNegocioAsync(Unico("Origem"));
        var restrito = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var c = new Campo { EmpresaId = C.EmpresaA, Nome = Unico("Restrito"), Tipo = TipoCampo.Texto, EntidadeAlvo = EntidadeAlvo.Negocio, Visivel = true, Ativo = true, VisivelParaUsuarios = [C.Bruno] };
            c.GerarChaveLegivel(new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            c.Chave += Guid.NewGuid().ToString("N")[..6];
            db.Campos.Add(c);
            await db.SaveChangesAsync();
            return (c.Id, c.Chave);
        });
        var daAna = await NovoNegocioAsync(C.Ana);
        var doCaio = await NovoNegocioAsync(C.Caio);
        await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            foreach (var n in new[] { daAna, doCaio })
            {
                db.ValoresCampo.Add(new ValorCampo { EmpresaId = C.EmpresaA, CampoId = campo, CampoChave = "origem", RegistroId = n, EntidadeAlvo = EntidadeAlvo.Negocio, ValorTexto = "Indicação" });
                db.ValoresCampo.Add(new ValorCampo { EmpresaId = C.EmpresaA, CampoId = restrito.Id, CampoChave = restrito.Chave, RegistroId = n, EntidadeAlvo = EntidadeAlvo.Negocio, ValorTexto = "Segredo" });
            }
            await db.SaveChangesAsync();
        });

        var comoAdmin = await LerJsonAsync(await admin.GetAsync($"/api/negocios/campos-card?ids={daAna},{doCaio}&campos={campo},{restrito.Id}"));
        Assert.Equal("Indicação", comoAdmin.GetProperty(daAna.ToString()).GetProperty(campo.ToString()).GetString());
        Assert.Equal("Segredo", comoAdmin.GetProperty(daAna.ToString()).GetProperty(restrito.Id.ToString()).GetString());

        var comoAna = await LerJsonAsync(await ana.GetAsync($"/api/negocios/campos-card?ids={daAna},{doCaio}&campos={campo},{restrito.Id}"));
        Assert.Equal("Indicação", comoAna.GetProperty(daAna.ToString()).GetProperty(campo.ToString()).GetString());
        Assert.False(comoAna.GetProperty(daAna.ToString()).TryGetProperty(restrito.Id.ToString(), out _)); // campo restrito
        Assert.False(comoAna.TryGetProperty(doCaio.ToString(), out _));                                    // negócio fora do escopo

        await EsperarAsync(await admin.GetAsync($"/api/negocios/campos-card?ids={daAna}&campos=1,2,3,4,5,6,7"), HttpStatusCode.UnprocessableEntity);
    }
}
