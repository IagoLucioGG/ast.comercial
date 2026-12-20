using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Application.FormulariosExternos;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Formulários externos: cadastro no admin, página pública e envio (cria cliente, contato e negócio).
/// Cada teste cria a própria empresa: campos obrigatórios e automações de outros testes não interferem.
/// </summary>
public class FormulariosExternosTests(ApiFixture api) : TesteApi(api)
{
    private const string CnpjValido = "11.222.333/0001-81";

    private sealed record Ambiente(long EmpresaId, HttpClient Admin, long AdminId, long OutroUsuarioId, long Funil, long Etapa, long Etiqueta);

    private async Task<Ambiente> NovoAmbienteAsync()
    {
        var email = $"admin-{Guid.NewGuid():N}@formularios.teste";
        long adminId = 0, outroId = 0, funil = 0, etapa = 0, etiqueta = 0;
        var empresaId = await Api.NoBancoAsync(0, async db =>
        {
            var empresa = new Empresa { Nome = Unico("Empresa formulários"), Ativo = true, LogoUrl = "https://exemplo.com/logo.png" };
            db.Empresas.Add(empresa);
            await db.SaveChangesAsync();
            db.EmpresaIdAtual = empresa.Id;
            Usuario Novo(string nome, string e, PerfilUsuario perfil) => new()
            {
                EmpresaId = empresa.Id, Nome = nome, Email = e, SenhaHash = BCrypt.Net.BCrypt.HashPassword(ApiFixture.SenhaPadrao),
                Tipo = TipoUsuario.Normal, Perfil = perfil, EmailConfirmado = true, Ativo = true,
            };
            var admin = Novo("Admin formulários", email, PerfilUsuario.Administrador);
            var outro = Novo("Outro usuário", $"outro-{Guid.NewGuid():N}@formularios.teste", PerfilUsuario.Vendedor);
            db.Usuarios.AddRange(admin, outro);
            await db.SaveChangesAsync();
            (adminId, outroId) = (admin.Id, outro.Id);
            await SeedDados.CriarDadosPadraoEmpresaAsync(db, empresa.Id);
            await SeedPermissoes.SeedAsync(db, empresa.Id);
            var f = await db.Funis.OrderBy(x => x.Id).FirstAsync();
            funil = f.Id;
            etapa = (await db.EtapasFunil.Where(x => x.FunilId == f.Id).OrderBy(x => x.Id).FirstAsync()).Id;
            var etq = new Etiqueta { EmpresaId = empresa.Id, Nome = "Site", Cor = "#22c55e" };
            db.Etiquetas.Add(etq);
            await db.SaveChangesAsync();
            etiqueta = etq.Id;
            return empresa.Id;
        });
        return new Ambiente(empresaId, await Api.ClienteAsync(email), adminId, outroId, funil, etapa, etiqueta);
    }

    private Task<long> NovoCampoAsync(Ambiente a, EntidadeAlvo entidade, TipoCampo tipo, string nome,
        Action<Campo>? ajuste = null, params string[] opcoes)
        => Api.NoBancoAsync(a.EmpresaId, async db =>
        {
            var c = new Campo { EmpresaId = a.EmpresaId, Nome = nome, Tipo = tipo, EntidadeAlvo = entidade, Visivel = true, Ativo = true };
            c.GerarChave();
            ajuste?.Invoke(c);
            db.Campos.Add(c);
            await db.SaveChangesAsync();
            var ordem = 0;
            foreach (var o in opcoes)
                db.OpcoesCampo.Add(new OpcaoCampo { EmpresaId = a.EmpresaId, CampoId = c.Id, Valor = o, Rotulo = o, Ordem = ordem++ });
            await db.SaveChangesAsync();
            return c.Id;
        });

    private static object[] Campos(params string[] chaves) => chaves.Select(c => (object)new { chave = c, obrigatorio = false }).ToArray();

    private static object Entrada(Ambiente a, string nome, object[] campos, object? extra = null)
    {
        var baseDados = new Dictionary<string, object?>
        {
            ["nome"] = nome, ["titulo"] = $"Fale conosco {nome}", ["introducao"] = "Conte o que você precisa.",
            ["mensagemAgradecimento"] = "Obrigado! Entraremos em contato.",
            ["funilId"] = a.Funil, ["etapaId"] = a.Etapa, ["responsavelId"] = a.AdminId, ["etiquetaId"] = a.Etiqueta,
            ["duplicados"] = "UsarExistente", ["campos"] = campos,
        };
        if (extra is not null)
            foreach (var p in JsonSerializer.SerializeToElement(extra).EnumerateObject())
                baseDados[p.Name] = p.Value;
        return baseDados;
    }

    private async Task<(long Id, string Token)> CriarFormularioAsync(Ambiente a, string nome, object[] campos, object? extra = null)
    {
        var json = await CriarAsync(a.Admin, "/api/formularios-externos", Entrada(a, nome, campos, extra));
        return (IdDe(json), Prop(json, "token").GetString()!);
    }

    private static Task<HttpResponseMessage> EnviarAsync(HttpClient anonimo, string token, Dictionary<string, object?> valores, string? website = null)
        => anonimo.PostAsJsonAsync($"/api/publico/formularios/{token}/enviar", new { valores, website });

    private Task<List<T>> NoBancoAsync<T>(Ambiente a, Func<AppDbContext, IQueryable<T>> consulta)
        => Api.NoBancoAsync(a.EmpresaId, db => consulta(db).ToListAsync());

    // ------------------------------------------------------------------ cadastro

    [Fact]
    public async Task Cadastro_gera_token_aleatorio_e_lista_campos_disponiveis()
    {
        var a = await NovoAmbienteAsync();
        await NovoCampoAsync(a, EntidadeAlvo.Cliente, TipoCampo.Texto, "Segmento");
        await NovoCampoAsync(a, EntidadeAlvo.Cliente, TipoCampo.Imagem, "Foto");
        await NovoCampoAsync(a, EntidadeAlvo.Cliente, TipoCampo.Texto, "Calculado", c => c.Formula = "1+1");
        var (id1, token1) = await CriarFormularioAsync(a, "Um", Campos("Cliente.Nome"));
        var (_, token2) = await CriarFormularioAsync(a, "Dois", Campos("Cliente.Nome"));
        Assert.NotEqual(token1, token2);
        Assert.True(token1.Length >= 40);

        var disponiveis = await ListaAsync(a.Admin, "/api/formularios-externos/campos-disponiveis");
        var nomes = disponiveis.Select(d => Prop(d, "nome").GetString()).ToList();
        Assert.Contains("Segmento", nomes);
        Assert.DoesNotContain("Foto", nomes);
        Assert.DoesNotContain("Calculado", nomes);
        Assert.Contains(disponiveis, d => Prop(d, "chave").GetString() == "Cliente.Documento");
    }

    [Fact]
    public async Task Cadastro_valida_campos_funil_e_responsavel()
    {
        var a = await NovoAmbienteAsync();
        // sem o nome do cliente
        await EsperarAsync(await a.Admin.PostAsync("/api/formularios-externos", Json(Entrada(a, "X", Campos("Cliente.Email")))), HttpStatusCode.UnprocessableEntity);
        // contato sem nome
        await EsperarAsync(await a.Admin.PostAsync("/api/formularios-externos", Json(Entrada(a, "X", Campos("Cliente.Nome", "PessoaContato.Email")))), HttpStatusCode.UnprocessableEntity);
        // campo que não existe
        await EsperarAsync(await a.Admin.PostAsync("/api/formularios-externos", Json(Entrada(a, "X", Campos("Cliente.Nome", "Campo.999999")))), HttpStatusCode.UnprocessableEntity);
        // etapa de outro funil
        await EsperarAsync(await a.Admin.PostAsync("/api/formularios-externos", Json(Entrada(a, "X", Campos("Cliente.Nome"), new { etapaId = 999999 }))), HttpStatusCode.UnprocessableEntity);
        // sem responsável nem rodízio
        await EsperarAsync(await a.Admin.PostAsync("/api/formularios-externos", Json(Entrada(a, "X", Campos("Cliente.Nome"), new { responsavelId = (long?)null }))), HttpStatusCode.UnprocessableEntity);
        // campo obrigatório no cadastro precisa estar no formulário
        var obrigatorio = await NovoCampoAsync(a, EntidadeAlvo.Negocio, TipoCampo.Texto, "Pedido", c => c.Obrigatorio = true);
        var msg = await EsperarAsync(await a.Admin.PostAsync("/api/formularios-externos", Json(Entrada(a, "X", Campos("Cliente.Nome")))), HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Pedido", msg);
        var (_, token) = await CriarFormularioAsync(a, "Y", Campos("Cliente.Nome", $"Campo.{obrigatorio}"));
        Assert.NotEmpty(token);
    }

    [Fact]
    public async Task Admin_edita_ativa_desativa_e_exclui()
    {
        var a = await NovoAmbienteAsync();
        var (id, token) = await CriarFormularioAsync(a, "Original", Campos("Cliente.Nome"));
        using var anonimo = Api.ClienteAnonimo();

        var edit = await a.Admin.PutAsync($"/api/formularios-externos/{id}", Json(Entrada(a, "Editado", Campos("Cliente.Nome", "Cliente.Email"))));
        var json = await LerJsonAsync(edit);
        await EsperarAsync(edit, HttpStatusCode.OK);
        Assert.Equal("Editado", Prop(json, "nome").GetString());
        Assert.Equal(token, Prop(json, "token").GetString());
        Assert.Equal(2, Prop(json, "campos").GetArrayLength());

        await EsperarAsync(await a.Admin.PostAsync($"/api/formularios-externos/{id}/desativar", null), HttpStatusCode.OK);
        await EsperarAsync(await anonimo.GetAsync($"/api/publico/formularios/{token}"), HttpStatusCode.NotFound);
        await EsperarAsync(await EnviarAsync(anonimo, token, new() { ["Cliente.Nome"] = "Inativo" }), HttpStatusCode.NotFound);
        Assert.Empty(await NoBancoAsync(a, db => db.Clientes.Where(c => c.Nome == "Inativo")));

        await EsperarAsync(await a.Admin.PostAsync($"/api/formularios-externos/{id}/ativar", null), HttpStatusCode.OK);
        await EsperarAsync(await anonimo.GetAsync($"/api/publico/formularios/{token}"), HttpStatusCode.OK);

        await EsperarAsync(await a.Admin.DeleteAsync($"/api/formularios-externos/{id}"), HttpStatusCode.NoContent);
        await EsperarAsync(await anonimo.GetAsync($"/api/publico/formularios/{token}"), HttpStatusCode.NotFound);
        await EsperarAsync(await a.Admin.GetAsync($"/api/formularios-externos/{id}"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Usuario_sem_permissao_e_anonimo_nao_administram_formularios()
    {
        var a = await NovoAmbienteAsync();
        var (id, _) = await CriarFormularioAsync(a, "Protegido", Campos("Cliente.Nome"));
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.GetAsync("/api/formularios-externos"), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.PostAsync("/api/formularios-externos", Json(Entrada(a, "Ana", Campos("Cliente.Nome")))), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.DeleteAsync($"/api/formularios-externos/{id}"), HttpStatusCode.Forbidden);
        using var anonimo = Api.ClienteAnonimo();
        await EsperarAsync(await anonimo.GetAsync("/api/formularios-externos"), HttpStatusCode.Unauthorized);
        // a empresa B não enxerga o formulário da empresa A
        using var adminB = await ComoAsync(Cenario.EmailAdminB);
        await EsperarAsync(await adminB.GetAsync($"/api/formularios-externos/{id}"), HttpStatusCode.NotFound);
    }

    // ------------------------------------------------------------------ página pública

    [Fact]
    public async Task Pagina_publica_traz_campos_logo_e_nao_expoe_ids_internos()
    {
        var a = await NovoAmbienteAsync();
        var lista = await NovoCampoAsync(a, EntidadeAlvo.Negocio, TipoCampo.Lista, "Interesse", null, "Site", "Loja");
        var (_, token) = await CriarFormularioAsync(a, "Pública", [
            new { chave = "Cliente.Nome", rotulo = "Seu nome", obrigatorio = true }, new { chave = "Cliente.Cep", obrigatorio = false },
            new { chave = $"Campo.{lista}", obrigatorio = true }]);
        using var anonimo = Api.ClienteAnonimo();
        var resp = await anonimo.GetAsync($"/api/publico/formularios/{token}");
        var json = await LerJsonAsync(resp);
        await EsperarAsync(resp, HttpStatusCode.OK);
        Assert.Equal("https://exemplo.com/logo.png", Prop(json, "empresaLogoUrl").GetString());
        Assert.Equal("no-store", resp.Headers.CacheControl?.ToString());
        var campos = Prop(json, "campos").EnumerateArray().ToList();
        Assert.Equal("Seu nome", Prop(campos[0], "rotulo").GetString());
        Assert.Equal("99999-999", Prop(campos[1], "mascara").GetString());
        Assert.Equal(2, Prop(campos[2], "opcoes").GetArrayLength());
        Assert.Equal("Lista", Prop(campos[2], "tipo").GetString());
        Assert.DoesNotContain("funilId", json.ToString(), StringComparison.OrdinalIgnoreCase);
        await EsperarAsync(await anonimo.GetAsync("/api/publico/formularios/token-que-nao-existe-de-jeito-nenhum"), HttpStatusCode.NotFound);
        await EsperarAsync(await anonimo.GetAsync("/api/publico/formularios/1"), HttpStatusCode.NotFound);
    }

    // ------------------------------------------------------------------ envio

    [Fact]
    public async Task Envio_cria_cliente_contato_negocio_com_valores_etiqueta_e_nota()
    {
        var a = await NovoAmbienteAsync();
        var segmento = await NovoCampoAsync(a, EntidadeAlvo.Cliente, TipoCampo.Texto, "Segmento");
        var interesse = await NovoCampoAsync(a, EntidadeAlvo.Negocio, TipoCampo.Lista, "Interesse", null, "Site", "Loja");
        var quantidade = await NovoCampoAsync(a, EntidadeAlvo.Negocio, TipoCampo.Numero, "Quantidade");
        var cargoCampo = await NovoCampoAsync(a, EntidadeAlvo.PessoaContato, TipoCampo.Booleano, "Decisor?");
        var (formId, token) = await CriarFormularioAsync(a, "Contato do site", [
            new { chave = "Cliente.Nome", obrigatorio = true }, new { chave = "Cliente.Documento", obrigatorio = false },
            new { chave = "Cliente.Cep", obrigatorio = false }, new { chave = "Cliente.Estado", obrigatorio = false },
            new { chave = "PessoaContato.Nome", obrigatorio = true }, new { chave = "PessoaContato.Email", obrigatorio = true },
            new { chave = "Negocio.Valor", obrigatorio = false }, new { chave = "Negocio.PrevisaoFechamento", obrigatorio = false },
            new { chave = $"Campo.{segmento}", obrigatorio = false }, new { chave = $"Campo.{interesse}", obrigatorio = true },
            new { chave = $"Campo.{quantidade}", obrigatorio = false }, new { chave = $"Campo.{cargoCampo}", obrigatorio = false }]);
        var opcaoLoja = await Api.NoBancoAsync(a.EmpresaId, db => db.OpcoesCampo.Where(o => o.CampoId == interesse && o.Rotulo == "Loja").Select(o => o.Id).SingleAsync());

        using var anonimo = Api.ClienteAnonimo();
        var nome = Unico("Padaria");
        var resp = await EnviarAsync(anonimo, token, new()
        {
            ["Cliente.Nome"] = nome, ["Cliente.Documento"] = CnpjValido, ["Cliente.Cep"] = "01310100", ["Cliente.Estado"] = "sp",
            ["PessoaContato.Nome"] = "Maria", ["PessoaContato.Email"] = "maria@padaria.teste",
            ["Negocio.Valor"] = "1.500,50", ["Negocio.PrevisaoFechamento"] = "2030-05-20",
            [$"Campo.{segmento}"] = "Alimentos", [$"Campo.{interesse}"] = opcaoLoja, [$"Campo.{quantidade}"] = 3, [$"Campo.{cargoCampo}"] = true,
        });
        var corpo = await LerJsonAsync(resp);
        await EsperarAsync(resp, HttpStatusCode.OK);
        Assert.Equal("Obrigado! Entraremos em contato.", Prop(corpo, "mensagem").GetString());

        var cliente = Assert.Single(await NoBancoAsync(a, db => db.Clientes.AsNoTracking().Where(c => c.Nome == nome)));
        Assert.Equal("11.222.333/0001-81", cliente.Documento);
        Assert.Equal("01310-100", cliente.Cep);
        Assert.Equal("SP", cliente.Estado);
        Assert.Equal(a.AdminId, cliente.ResponsavelId);
        var origem = await Api.NoBancoAsync(a.EmpresaId, db => db.OrigensContato.AsNoTracking().SingleAsync(o => o.Id == cliente.OrigemId));
        Assert.Equal("Formulário externo: Contato do site", origem.Nome);

        var contato = Assert.Single(await NoBancoAsync(a, db => db.PessoasContato.AsNoTracking().Where(p => p.ClienteId == cliente.Id)));
        Assert.Equal("Maria", contato.Nome);
        Assert.Equal("maria@padaria.teste", contato.Email);

        var negocio = Assert.Single(await NoBancoAsync(a, db => db.Negocios.AsNoTracking().Where(n => n.ClienteId == cliente.Id)));
        Assert.Equal(nome, negocio.Titulo);
        Assert.Equal(1500.50m, negocio.Valor);
        Assert.Equal(new DateTime(2030, 5, 20), negocio.PrevisaoFechamento!.Value.Date);
        Assert.Equal((a.Funil, a.Etapa, a.AdminId, contato.Id), (negocio.FunilId, negocio.EtapaId, negocio.ResponsavelId, negocio.PessoaContatoId));
        Assert.NotNull(negocio.StatusId);

        Assert.True(await Api.NoBancoAsync(a.EmpresaId, db => db.EtiquetasRegistro.AnyAsync(e => e.RegistroId == negocio.Id && e.EtiquetaId == a.Etiqueta && e.EntidadeAlvo == EntidadeAlvo.Negocio)));

        var valores = await NoBancoAsync(a, db => db.ValoresCampo.AsNoTracking().Where(v => v.Ativo
            && ((v.EntidadeAlvo == EntidadeAlvo.Cliente && v.RegistroId == cliente.Id) || (v.EntidadeAlvo == EntidadeAlvo.Negocio && v.RegistroId == negocio.Id)
                || (v.EntidadeAlvo == EntidadeAlvo.PessoaContato && v.RegistroId == contato.Id))));
        Assert.Equal(4, valores.Count);
        Assert.Equal("Alimentos", valores.Single(v => v.CampoId == segmento).ValorTexto);
        Assert.Equal(opcaoLoja, valores.Single(v => v.CampoId == interesse).OpcaoValorId);
        Assert.Equal(3, valores.Single(v => v.CampoId == quantidade).ValorInteiro);
        Assert.True(valores.Single(v => v.CampoId == cargoCampo).ValorBooleano);

        var nota = Assert.Single(await NoBancoAsync(a, db => db.Atividades.AsNoTracking().Where(x => x.NegocioId == negocio.Id)));
        Assert.Equal("Formulário externo: Contato do site", nota.Titulo);
        Assert.Contains("Origem: Formulário externo: Contato do site", nota.Descricao);
        Assert.Contains("Nome do cliente: " + nome, nota.Descricao);
        Assert.Contains("Interesse: Loja", nota.Descricao);
        Assert.Equal((cliente.Id, contato.Id, a.AdminId), (nota.ClienteId, nota.PessoaContatoId, nota.ResponsavelId));

        // lista de envios no admin
        var envios = await ListaAsync(a.Admin, $"/api/formularios-externos/{formId}/envios");
        var envio = Assert.Single(envios);
        Assert.Equal(negocio.Id, Prop(envio, "negocioId").GetInt64());
        Assert.Equal(cliente.Id, Prop(envio, "clienteId").GetInt64());
        Assert.True(Prop(envio, "clienteNovo").GetBoolean());
        var detalhe = await LerJsonAsync(await a.Admin.GetAsync($"/api/formularios-externos/{formId}"));
        Assert.Equal(1, Prop(detalhe, "totalEnvios").GetInt32());
    }

    [Fact]
    public async Task Duplicado_reaproveita_cliente_e_contato_ou_cria_novo_conforme_a_configuracao()
    {
        var a = await NovoAmbienteAsync();
        var campos = Campos("Cliente.Nome", "Cliente.Documento", "PessoaContato.Nome", "PessoaContato.Email");
        var (_, reusa) = await CriarFormularioAsync(a, "Reusa", campos);
        var (_, novo) = await CriarFormularioAsync(a, "Novo", campos, new { duplicados = "CriarNovo" });
        using var anonimo = Api.ClienteAnonimo();
        var doc = "45.723.174/0001-10";
        var email = $"{Guid.NewGuid():N}@dup.teste";
        Dictionary<string, object?> Dados(string nome) => new()
        {
            ["Cliente.Nome"] = nome, ["Cliente.Documento"] = doc, ["PessoaContato.Nome"] = "Joana", ["PessoaContato.Email"] = email,
        };

        await EsperarAsync(await EnviarAsync(anonimo, reusa, Dados("Primeiro")), HttpStatusCode.OK);
        await EsperarAsync(await EnviarAsync(anonimo, reusa, Dados("Segundo nome")), HttpStatusCode.OK);
        var clientes = await NoBancoAsync(a, db => db.Clientes.AsNoTracking().Where(c => c.Documento == doc));
        var cliente = Assert.Single(clientes);
        Assert.Equal("Primeiro", cliente.Nome);
        Assert.Single(await NoBancoAsync(a, db => db.PessoasContato.AsNoTracking().Where(p => p.Email == email)));
        var negocios = await NoBancoAsync(a, db => db.Negocios.AsNoTracking().Where(n => n.ClienteId == cliente.Id));
        Assert.Equal(2, negocios.Count);
        Assert.Equal(1, await Api.NoBancoAsync(a.EmpresaId, db => db.OrigensContato.CountAsync(o => o.Nome == "Formulário externo: Reusa")));

        await EsperarAsync(await EnviarAsync(anonimo, novo, Dados("Terceiro")), HttpStatusCode.OK);
        Assert.Equal(2, (await NoBancoAsync(a, db => db.Clientes.AsNoTracking().Where(c => c.Documento == doc))).Count);
        Assert.Equal(2, (await NoBancoAsync(a, db => db.PessoasContato.AsNoTracking().Where(p => p.Email == email))).Count);
    }

    [Fact]
    public async Task Servidor_valida_obrigatorio_e_tipos_e_nao_grava_nada()
    {
        var a = await NovoAmbienteAsync();
        var numero = await NovoCampoAsync(a, EntidadeAlvo.Negocio, TipoCampo.Numero, "Quantidade", c => c.ValorMaximo = 10);
        var lista = await NovoCampoAsync(a, EntidadeAlvo.Negocio, TipoCampo.Lista, "Interesse", null, "A", "B");
        var texto = await NovoCampoAsync(a, EntidadeAlvo.Cliente, TipoCampo.Texto, "Código", c => { c.Mascara = "AAA-9999"; c.TamanhoMaximo = 8; });
        object[] campos = [
            new { chave = "Cliente.Nome", obrigatorio = true }, new { chave = "Cliente.Email", obrigatorio = false },
            new { chave = "Cliente.Documento", obrigatorio = false }, new { chave = "Cliente.Telefone", obrigatorio = false },
            new { chave = "Cliente.Observacoes", obrigatorio = false },
            new { chave = "Negocio.Valor", obrigatorio = false }, new { chave = "Negocio.PrevisaoFechamento", obrigatorio = false },
            new { chave = $"Campo.{numero}", obrigatorio = true }, new { chave = $"Campo.{lista}", obrigatorio = false },
            new { chave = $"Campo.{texto}", obrigatorio = false }];
        var (_, token) = await CriarFormularioAsync(a, "Validação", campos);
        // O limite de envios por IP conta toda tentativa: troca de formulário a cada poucas tentativas.
        var tentativas = 0;
        async Task<string> TokenAtualAsync()
        {
            if (++tentativas > 8) { token = (await CriarFormularioAsync(a, "Validação " + tentativas, campos)).Token; tentativas = 1; }
            return token;
        }
        using var anonimo = Api.ClienteAnonimo();
        var nome = Unico("Invalido");
        Dictionary<string, object?> Valido() => new() { ["Cliente.Nome"] = nome, [$"Campo.{numero}"] = 5 };

        async Task Rejeita(string chave, object? valor, string trecho)
        {
            var v = Valido();
            if (valor is null) v.Remove(chave); else v[chave] = valor;
            var msg = await EsperarAsync(await EnviarAsync(anonimo, await TokenAtualAsync(), v), HttpStatusCode.UnprocessableEntity);
            Assert.Contains(trecho, msg);
        }

        await Rejeita("Cliente.Nome", null, "Nome do cliente");
        await Rejeita("Cliente.Nome", "   ", "Nome do cliente");
        await Rejeita($"Campo.{numero}", null, "Quantidade");
        await Rejeita($"Campo.{numero}", "abc", "Quantidade");
        await Rejeita($"Campo.{numero}", 11, "Quantidade");
        await Rejeita("Cliente.Email", "isso-nao-e-email", "e-mail");
        await Rejeita("Cliente.Documento", "11.222.333/0001-80", "CNPJ");
        await Rejeita("Cliente.Telefone", "abc", "telefone");
        await Rejeita("Cliente.Nome", new string('x', 201), "200");
        await Rejeita("Cliente.Observacoes", "oi <script>alert(1)</script>", "HTML");
        await Rejeita("Cliente.Observacoes", "<b>negrito</b>", "HTML");
        await Rejeita("Negocio.Valor", "-5", "valor");
        await Rejeita("Negocio.Valor", "muito", "valor");
        await Rejeita("Negocio.PrevisaoFechamento", "31/02/2030", "data");
        await Rejeita($"Campo.{lista}", 999999, "Interesse");
        await Rejeita($"Campo.{texto}", "AB1-1234", "Código");
        await Rejeita($"Campo.{texto}", "ABC-12345", "Código");
        await EsperarAsync(await anonimo.PostAsync($"/api/publico/formularios/{await TokenAtualAsync()}/enviar", Json(new { valores = new { } })), HttpStatusCode.UnprocessableEntity);

        Assert.Empty(await NoBancoAsync(a, db => db.Clientes.Where(c => c.Nome == nome)));
        Assert.Empty(await NoBancoAsync(a, db => db.Negocios.Where(n => n.Titulo == nome)));

        // e com tudo certo passa (máscara, opção e número válidos)
        var v = Valido();
        v[$"Campo.{texto}"] = "ABC-1234";
        await EsperarAsync(await EnviarAsync(anonimo, await TokenAtualAsync(), v), HttpStatusCode.OK);
        Assert.Single(await NoBancoAsync(a, db => db.Clientes.Where(c => c.Nome == nome)));
    }

    [Fact]
    public async Task Falha_na_gravacao_desfaz_tudo_na_transacao()
    {
        var a = await NovoAmbienteAsync();
        // Campo único do negócio: o segundo envio com o mesmo valor falha depois de criar cliente e contato.
        var unico = await NovoCampoAsync(a, EntidadeAlvo.Negocio, TipoCampo.Texto, "Protocolo", c => c.ValorUnico = true);
        var (_, token) = await CriarFormularioAsync(a, "Transação", Campos("Cliente.Nome", "PessoaContato.Nome", $"Campo.{unico}"));
        using var anonimo = Api.ClienteAnonimo();
        var protocolo = Guid.NewGuid().ToString("N")[..8];
        var primeiro = Unico("Primeiro");
        var segundo = Unico("Segundo");
        await EsperarAsync(await EnviarAsync(anonimo, token, new() { ["Cliente.Nome"] = primeiro, ["PessoaContato.Nome"] = "A", [$"Campo.{unico}"] = protocolo }), HttpStatusCode.OK);
        await EsperarAsync(await EnviarAsync(anonimo, token, new() { ["Cliente.Nome"] = segundo, ["PessoaContato.Nome"] = "B", [$"Campo.{unico}"] = protocolo }), HttpStatusCode.UnprocessableEntity);
        Assert.Empty(await NoBancoAsync(a, db => db.Clientes.Where(c => c.Nome == segundo)));
        Assert.Empty(await NoBancoAsync(a, db => db.PessoasContato.Where(p => p.Nome == "B")));
        Assert.Empty(await NoBancoAsync(a, db => db.Negocios.Where(n => n.Titulo == segundo)));
        Assert.Single(await NoBancoAsync(a, db => db.Negocios.Where(n => n.Titulo == primeiro)));
        Assert.Equal(1, await Api.NoBancoAsync(a.EmpresaId, db => db.EnviosFormularioExterno.CountAsync()));
    }

    [Fact]
    public async Task Honeypot_preenchido_responde_sucesso_sem_gravar()
    {
        var a = await NovoAmbienteAsync();
        var (id, token) = await CriarFormularioAsync(a, "Armadilha", Campos("Cliente.Nome"));
        using var anonimo = Api.ClienteAnonimo();
        var nome = Unico("Robô");
        await EsperarAsync(await EnviarAsync(anonimo, token, new() { ["Cliente.Nome"] = nome }, website: "http://spam.exemplo"), HttpStatusCode.OK);
        Assert.Empty(await NoBancoAsync(a, db => db.Clientes.Where(c => c.Nome == nome)));
        Assert.Empty(await ListaAsync(a.Admin, $"/api/formularios-externos/{id}/envios"));
    }

    [Fact]
    public async Task Limite_de_envios_por_ip_e_formulario()
    {
        var a = await NovoAmbienteAsync();
        var (_, token) = await CriarFormularioAsync(a, "Limite", Campos("Cliente.Nome"));
        var (_, outro) = await CriarFormularioAsync(a, "Outro limite", Campos("Cliente.Nome"));
        using var anonimo = Api.ClienteAnonimo();
        for (var i = 0; i < LimitadorEnvioFormularioExterno.LimiteIpPorJanela; i++)
            await EsperarAsync(await EnviarAsync(anonimo, token, new()), HttpStatusCode.UnprocessableEntity); // conta mesmo inválido
        var resp = await EnviarAsync(anonimo, token, new() { ["Cliente.Nome"] = Unico("Excedente") });
        await EsperarAsync(resp, HttpStatusCode.TooManyRequests);
        Assert.True(resp.Headers.Contains("Retry-After"));
        // outro formulário não é afetado
        await EsperarAsync(await EnviarAsync(anonimo, outro, new() { ["Cliente.Nome"] = Unico("Livre") }), HttpStatusCode.OK);
    }

    [Fact]
    public async Task Rodizio_alterna_os_responsaveis()
    {
        var a = await NovoAmbienteAsync();
        var (_, token) = await CriarFormularioAsync(a, "Rodízio", Campos("Cliente.Nome"),
            new { responsavelId = (long?)null, usuariosRodizio = new[] { a.AdminId, a.OutroUsuarioId } });
        using var anonimo = Api.ClienteAnonimo();
        var nomes = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            nomes.Add(Unico("Rodizio"));
            await EsperarAsync(await EnviarAsync(anonimo, token, new() { ["Cliente.Nome"] = nomes[i] }), HttpStatusCode.OK);
        }
        var donos = new List<long?>();
        foreach (var n in nomes)
            donos.Add((await NoBancoAsync(a, db => db.Negocios.AsNoTracking().Where(x => x.Titulo == n))).Single().ResponsavelId);
        Assert.Equal(new long?[] { a.AdminId, a.OutroUsuarioId, a.AdminId }, donos);
    }

    [Fact]
    public async Task Envio_dispara_automacoes_de_criado_de_cliente_e_negocio()
    {
        var a = await NovoAmbienteAsync();
        var marca = Guid.NewGuid().ToString("N")[..10];
        object Automacao(string entidade, string campo, object[] acoes) => new
        {
            nome = $"Automação {entidade} {marca}", entidadeAlvo = entidade, gatilho = "Criado", ativo = true,
            filtros = new object[] { new { grupo = 0, campoReferencia = campo, operador = "Contem", valor = marca } }, acoes,
        };
        await EsperarAsync(await a.Admin.PostAsJsonAsync("/api/automacoes", Automacao("Negocio", "Titulo",
            [new { tipo = "CriarTarefa", configuracao = new { titulo = $"Ligar {marca}", prazo = 1 } }])), HttpStatusCode.Created);
        await EsperarAsync(await a.Admin.PostAsJsonAsync("/api/automacoes", Automacao("Cliente", "Nome",
            [new { tipo = "AdicionarEtiqueta", configuracao = new { etiquetaId = a.Etiqueta } }])), HttpStatusCode.Created);

        var (_, token) = await CriarFormularioAsync(a, "Automação", Campos("Cliente.Nome", "PessoaContato.Nome"));
        using var anonimo = Api.ClienteAnonimo();
        var nome = $"Cliente {marca}";
        await EsperarAsync(await EnviarAsync(anonimo, token, new() { ["Cliente.Nome"] = nome, ["PessoaContato.Nome"] = "Contato" }), HttpStatusCode.OK);

        var cliente = (await NoBancoAsync(a, db => db.Clientes.AsNoTracking().Where(c => c.Nome == nome))).Single();
        var negocio = (await NoBancoAsync(a, db => db.Negocios.AsNoTracking().Where(n => n.ClienteId == cliente.Id))).Single();
        var fila = await Api.NoBancoAsync(a.EmpresaId, db => db.FilaAutomacao.AsNoTracking()
            .Where(f => (f.EntidadeAlvo == EntidadeAlvo.Cliente && f.RegistroId == cliente.Id) || (f.EntidadeAlvo == EntidadeAlvo.Negocio && f.RegistroId == negocio.Id))
            .ToListAsync());
        Assert.Equal(2, fila.Count);
        Assert.All(fila, f => Assert.Equal(TipoGatilho.Criado, f.Gatilho));
        Assert.All(fila, f => Assert.StartsWith("Formulário externo:", f.DisparadoPor));

        await Api.ProcessarFilaAsync(negocio.Id);
        await Api.ProcessarFilaAsync(cliente.Id);
        var tarefas = await NoBancoAsync(a, db => db.Atividades.AsNoTracking().Where(t => t.Titulo == $"Ligar {marca}"));
        Assert.Equal(negocio.Id, Assert.Single(tarefas).NegocioId);
        Assert.True(await Api.NoBancoAsync(a.EmpresaId, db => db.EtiquetasRegistro.AnyAsync(e => e.RegistroId == cliente.Id && e.EntidadeAlvo == EntidadeAlvo.Cliente && e.EtiquetaId == a.Etiqueta)));
    }
}
