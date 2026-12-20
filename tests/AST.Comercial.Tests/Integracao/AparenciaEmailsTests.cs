using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Conta: aparência (white label), formato regional, cópia oculta e registro dos e-mails enviados.
/// Mexe nos dados da empresa A: cada teste devolve a empresa ao padrão no final.
/// </summary>
public class AparenciaEmailsTests(ApiFixture api) : TesteApi(api)
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8];
    private const string SvgSimples = "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 10 10\"><circle cx=\"5\" cy=\"5\" r=\"4\" fill=\"#1f4fd8\"/></svg>";

    private static MultipartFormDataContent Arquivo(byte[] bytes, string nome, string tipo)
    {
        var parte = new ByteArrayContent(bytes);
        parte.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(tipo);
        return new MultipartFormDataContent { { parte, "arquivo", nome } };
    }

    private static Task<HttpResponseMessage> EnviarAsync(HttpClient http, string rota, byte[] bytes, string nome, string tipo)
        => http.PostAsync($"/api/aparencia/{rota}", Arquivo(bytes, nome, tipo));

    private async Task RestaurarAsync(HttpClient admin)
    {
        await admin.DeleteAsync("/api/aparencia/logo");
        await admin.DeleteAsync("/api/aparencia/favicon");
        await admin.PutAsJsonAsync("/api/aparencia", new { nomeSistema = "", corPrincipal = "", corDestaque = "" });
        await admin.PutAsJsonAsync("/api/emails-enviados/configuracao", new { email = "" });
        await PatchAsync(admin, $"/odata/Empresas({C.EmpresaA})", new { Idioma = "pt-BR", PaisPadrao = "BR" });
    }

    // ---------------------------------------------------------------- 6.8 logo
    [Fact]
    public async Task Logo_valida_vira_endereco_publico_e_arquivo_perigoso_e_recusado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        try
        {
            var resp = await EnviarAsync(admin, "logo", Png, "logo.png", "image/png");
            await EsperarAsync(resp, HttpStatusCode.OK);
            var logoUrl = Prop(await LerJsonAsync(resp), "logoUrl").GetString()!;
            Assert.StartsWith("/api/publico/marca/", logoUrl);
            using var anonimo = Api.ClienteAnonimo();
            var baixada = await anonimo.GetAsync(logoUrl);
            await EsperarAsync(baixada, HttpStatusCode.OK);
            Assert.Equal("image/png", baixada.Content.Headers.ContentType!.MediaType);
            Assert.Equal(Png, await baixada.Content.ReadAsByteArrayAsync());

            // SVG com script, com evento e com referência externa: recusados, e a logo anterior continua.
            foreach (var ruim in new[]
            {
                "<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>",
                "<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"><rect/></svg>",
                "<svg xmlns=\"http://www.w3.org/2000/svg\"><image href=\"https://externo.com/x.png\"/></svg>",
            })
            {
                var msg = await EsperarAsync(await EnviarAsync(admin, "logo", Encoding.UTF8.GetBytes(ruim), "logo.svg", "image/svg+xml"), HttpStatusCode.UnprocessableEntity);
                Assert.Contains("SVG", msg);
            }
            Assert.Equal(Png, await (await anonimo.GetAsync(logoUrl)).Content.ReadAsByteArrayAsync());

            // Texto disfarçado de PNG (o tipo vem do conteúdo, não do nome) e arquivo grande demais.
            await EsperarAsync(await EnviarAsync(admin, "logo", Encoding.UTF8.GetBytes("não sou imagem"), "logo.png", "image/png"), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await EnviarAsync(admin, "logo", [.. Png, .. new byte[520 * 1024]], "grande.png", "image/png"), HttpStatusCode.UnprocessableEntity);

            // SVG simples vale e é servido isolado (sem script, sem recursos externos).
            var svg = await EnviarAsync(admin, "logo", Encoding.UTF8.GetBytes(SvgSimples), "logo.svg", "image/svg+xml");
            await EsperarAsync(svg, HttpStatusCode.OK);
            var servido = await anonimo.GetAsync(Prop(await LerJsonAsync(svg), "logoUrl").GetString()!);
            Assert.Equal("image/svg+xml", servido.Content.Headers.ContentType!.MediaType);
            Assert.Contains("sandbox", servido.Headers.GetValues("Content-Security-Policy").Single());
            Assert.Equal("nosniff", servido.Headers.GetValues("X-Content-Type-Options").Single());

            // Favicon aceita ICO; logo não.
            await EsperarAsync(await EnviarAsync(admin, "favicon", [0, 0, 1, 0, 1, 0, 16, 16], "favicon.ico", "image/x-icon"), HttpStatusCode.OK);
            await EsperarAsync(await EnviarAsync(admin, "logo", [0, 0, 1, 0, 1, 0, 16, 16], "logo.ico", "image/x-icon"), HttpStatusCode.UnprocessableEntity);

            // A logo antiga deixa de existir no endereço público depois de removida.
            await EsperarAsync(await admin.DeleteAsync("/api/aparencia/logo"), HttpStatusCode.OK);
            Assert.Equal(HttpStatusCode.NotFound, (await anonimo.GetAsync(logoUrl)).StatusCode);
        }
        finally { await RestaurarAsync(admin); }
    }

    [Fact]
    public async Task So_administrador_altera_a_aparencia_mas_todos_leem()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        await EsperarAsync(await ana.GetAsync("/api/aparencia"), HttpStatusCode.OK);
        await EsperarAsync(await EnviarAsync(ana, "logo", Png, "logo.png", "image/png"), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.PutAsJsonAsync("/api/aparencia", new { corPrincipal = "#000000" }), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.GetAsync("/api/emails-enviados"), HttpStatusCode.Forbidden);
        await EsperarAsync(await ana.GetAsync("/api/suporte/liberacoes"), HttpStatusCode.Forbidden);
    }

    // ---------------------------------------------------------------- 6.8 cores e nome
    [Fact]
    public async Task Cores_sao_validadas_normalizadas_e_cor_ilegivel_gera_aviso()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        try
        {
            await EsperarAsync(await admin.PutAsJsonAsync("/api/aparencia", new { corPrincipal = "vermelho" }), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await admin.PutAsJsonAsync("/api/aparencia", new { corDestaque = "#12345" }), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await admin.PutAsJsonAsync("/api/aparencia", new { nomeSistema = new string('x', 61) }), HttpStatusCode.UnprocessableEntity);

            var ok = await admin.PutAsJsonAsync("/api/aparencia", new { nomeSistema = "Minha Marca", corPrincipal = "#13214A", corDestaque = "#1F4FD8" });
            await EsperarAsync(ok, HttpStatusCode.OK);
            var json = await LerJsonAsync(ok);
            Assert.Equal(("Minha Marca", "#13214a", "#1f4fd8"), (Prop(json, "nomeSistema").GetString(), Prop(json, "corPrincipal").GetString(), Prop(json, "corDestaque").GetString()));
            Assert.Empty(Prop(json, "avisos").EnumerateArray());

            var claro = await LerJsonAsync(await admin.PutAsJsonAsync("/api/aparencia", new { corPrincipal = "#13214a", corDestaque = "#FFE066" }));
            Assert.Contains("contraste", Prop(claro, "avisos").EnumerateArray().Single().GetString());

            // Sem nome, vale o padrão; o PATCH da empresa não mexe na marca.
            await admin.PutAsJsonAsync("/api/aparencia", new { nomeSistema = "", corPrincipal = "#13214a", corDestaque = "#ffe066" });
            await EsperarAsync(await PatchAsync(admin, $"/odata/Empresas({C.EmpresaA})", new { CorPrincipal = "#000000", NomeSistema = "Invasor" }), HttpStatusCode.OK);
            await EsperarAsync(await PatchAsync(admin, $"/odata/Empresas({C.EmpresaA})", new { LogoChave = "x" }), HttpStatusCode.BadRequest); // a chave do arquivo nem existe no modelo
            var depois = await LerJsonAsync(await admin.GetAsync("/api/aparencia"));
            Assert.Equal("AST Comercial", Prop(depois, "nomeSistema").GetString());
            Assert.Equal("#13214a", Prop(depois, "corPrincipal").GetString());
        }
        finally { await RestaurarAsync(admin); }
    }

    // ---------------------------------------------------------------- 6.8 páginas públicas
    private async Task<(long Id, string Chave)> PropostaCompartilhadaAsync(HttpClient admin)
    {
        var negocio = await NovoNegocioAsync(C.AdminA);
        var id = IdDe(await CriarAsync(admin, "/odata/Propostas", new { Titulo = Unico("Proposta com marca"), NegocioId = negocio, ClienteId = C.ClienteA }));
        await CriarAsync(admin, "/odata/Propostas@Produtos", new { PropostaId = id, ProdutoNome = "Licença", Quantidade = 1, PrecoUnitario = 500m });
        var resp = await admin.PostAsync($"/odata/Propostas({id})/Compartilhar", null);
        await EsperarAsync(resp, HttpStatusCode.OK);
        return (id, Prop(await LerJsonAsync(resp), "Chave").GetString()!);
    }

    [Fact]
    public async Task Marca_publica_so_traz_o_necessario_e_so_por_token_de_pagina_publica()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var formulario = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        try
        {
            await EnviarAsync(admin, "logo", Png, "logo.png", "image/png");
            await admin.PutAsJsonAsync("/api/aparencia", new { nomeSistema = "Minha Marca", corPrincipal = "#13214a", corDestaque = "#1f4fd8" });
            var (_, chave) = await PropostaCompartilhadaAsync(admin);
            await Api.NoBancoAsync(C.EmpresaA, async db =>
            {
                db.FormulariosExternos.Add(new FormularioExterno { EmpresaId = C.EmpresaA, Nome = "Marca", Titulo = "Marca", Token = formulario, FunilId = C.FunilPadrao, EtapaId = C.EtapaPadrao });
                await db.SaveChangesAsync();
            });
            using var anonimo = Api.ClienteAnonimo();
            foreach (var url in new[] { $"/api/publico/marca/proposta/{chave}", $"/api/publico/marca/formulario/{formulario}" })
            {
                var resp = await anonimo.GetAsync(url);
                await EsperarAsync(resp, HttpStatusCode.OK);
                var json = await LerJsonAsync(resp);
                Assert.Equal(["corDestaque", "corPrincipal", "faviconUrl", "logoUrl", "nomeEmpresa", "nomeSistema"],
                    json.EnumerateObject().Select(p => p.Name).Order().ToArray());
                Assert.Equal(("Minha Marca", "#13214a", "#1f4fd8"), (Prop(json, "nomeSistema").GetString(), Prop(json, "corPrincipal").GetString(), Prop(json, "corDestaque").GetString()));
                Assert.NotNull(Prop(json, "logoUrl").GetString());
            }
            await EsperarAsync(await anonimo.GetAsync("/api/publico/marca/proposta/chave-que-nao-existe"), HttpStatusCode.NotFound);
            await EsperarAsync(await anonimo.GetAsync($"/api/publico/marca/formulario/{Guid.NewGuid():N}{Guid.NewGuid():N}"), HttpStatusCode.NotFound);
            // Formulário desligado: a marca também some.
            await Api.NoBancoAsync(C.EmpresaA, async db =>
            {
                (await db.FormulariosExternos.SingleAsync(f => f.Token == formulario)).Habilitado = false;
                await db.SaveChangesAsync();
            });
            await EsperarAsync(await anonimo.GetAsync($"/api/publico/marca/formulario/{formulario}"), HttpStatusCode.NotFound);
        }
        finally { await RestaurarAsync(admin); }
    }

    // ---------------------------------------------------------------- 6.8 e-mails
    private async Task<(long Id, string Destino)> EnviarPropostaAsync(HttpClient admin, string? destino = null)
    {
        var (id, _) = await PropostaCompartilhadaAsync(admin);
        destino ??= $"{Guid.NewGuid():N}@cliente.teste";
        var resp = await admin.PostAsJsonAsync($"/odata/Propostas({id})/EnviarEmail", new
        {
            para = new[] { destino }, assunto = Unico("Proposta com marca"), mensagem = "Segue.", anexarPdf = false, origem = "http://localhost:5173",
        });
        await EsperarAsync(resp, HttpStatusCode.OK);
        return (id, destino);
    }

    [Fact]
    public async Task Email_sai_com_cabecalho_da_marca_e_sem_marca_continua_igual()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        try
        {
            var (_, semMarca) = await EnviarPropostaAsync(admin);
            Assert.DoesNotContain("data-marca", Api.Emails.Para(semMarca)!.Html);

            await EnviarAsync(admin, "logo", Png, "logo.png", "image/png");
            await admin.PutAsJsonAsync("/api/aparencia", new { nomeSistema = "Minha <Marca>", corPrincipal = "#13214a", corDestaque = "#0f766e" });
            var (_, comMarca) = await EnviarPropostaAsync(admin);
            var html = Api.Emails.Para(comMarca)!.Html;
            Assert.Contains("data-marca=\"cabecalho\"", html);
            Assert.Contains("background:#13214a;color:#ffffff", html);
            Assert.Contains("Minha &lt;Marca&gt;", html); // nome escapado
            Assert.Contains("<img src=\"http://localhost:5173/api/publico/marca/", html);
            Assert.Contains("background:#0f766e;color:#ffffff", html); // botão na cor de destaque
            Assert.DoesNotContain("#1d4ed8", html);
        }
        finally { await RestaurarAsync(admin); }
    }

    // ---------------------------------------------------------------- 6.9 cópia oculta e registro
    [Fact]
    public async Task Copia_oculta_e_registro_dos_emails_enviados_sem_guardar_corpo_nem_anexo()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var copia = $"arquivo-{Guid.NewGuid():N}@empresa.teste";
        try
        {
            await EsperarAsync(await admin.PutAsJsonAsync("/api/emails-enviados/configuracao", new { email = "isto não é um e-mail" }), HttpStatusCode.UnprocessableEntity);
            var salvo = await admin.PutAsJsonAsync("/api/emails-enviados/configuracao", new { email = copia.ToUpperInvariant() });
            await EsperarAsync(salvo, HttpStatusCode.OK);
            Assert.Equal(copia, Prop(await LerJsonAsync(salvo), "emailCopiaOculta").GetString());

            var (_, destino) = await EnviarPropostaAsync(admin);
            var enviada = Api.Emails.Para(destino)!;
            Assert.Equal([copia], enviada.Cco);
            Assert.DoesNotContain(copia, enviada.Para.Concat(enviada.Copia));

            // Falha do servidor de e-mail: o envio falha como antes, o registro mostra a falha.
            var recusado = $"recusa@{Guid.NewGuid():N}.teste";
            var (idRecusada, _) = await PropostaCompartilhadaAsync(admin);
            await EsperarAsync(await admin.PostAsJsonAsync($"/odata/Propostas({idRecusada})/EnviarEmail", new
            {
                para = new[] { recusado }, assunto = Unico("Proposta com marca"), mensagem = "Segue.", anexarPdf = false, origem = "http://localhost:5173",
            }), HttpStatusCode.BadGateway);

            var lista = await ListaAsync(admin, $"/api/emails-enviados?busca={Uri.EscapeDataString(destino)}");
            var linha = Assert.Single(lista);
            Assert.Equal(("Proposta", "Enviado", destino, copia), (Prop(linha, "origem").GetString(), Prop(linha, "situacao").GetString(), Prop(linha, "para").GetString(), Prop(linha, "copiaOculta").GetString()));
            Assert.Contains("Proposta com marca", Prop(linha, "assunto").GetString());
            Assert.DoesNotContain(linha.EnumerateObject(), p => p.Name is "html" or "corpo" or "texto" or "anexos");
            var falha = Assert.Single(await ListaAsync(admin, $"/api/emails-enviados?busca={Uri.EscapeDataString(recusado)}&situacao=Falhou"));
            Assert.Contains("Caixa postal", Prop(falha, "erro").GetString());

            var registros = await Api.NoBancoAsync(C.EmpresaA, db => db.RegistrosEmail.AsNoTracking().Where(r => r.Para == destino).ToListAsync());
            Assert.Equal(0, registros.Single().QuantidadeAnexos);

            // Sem cópia configurada, o e-mail sai sem Cco.
            await admin.PutAsJsonAsync("/api/emails-enviados/configuracao", new { email = "" });
            var (_, depois) = await EnviarPropostaAsync(admin);
            Assert.Empty(Api.Emails.Para(depois)!.Cco ?? []);

            // O registro respeita o isolamento entre empresas.
            using var adminB = await Api.ClienteAsync(Cenario.EmailAdminB);
            Assert.Empty(await ListaAsync(adminB, $"/api/emails-enviados?busca={Uri.EscapeDataString(destino)}"));
        }
        finally { await RestaurarAsync(admin); }
    }

    // ---------------------------------------------------------------- 6.3 regional
    [Fact]
    public async Task Idioma_da_conta_formata_o_documento_e_idioma_ou_pais_invalido_e_recusado()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        try
        {
            await EsperarAsync(await PatchAsync(admin, $"/odata/Empresas({C.EmpresaA})", new { Idioma = "fr-FR" }), HttpStatusCode.UnprocessableEntity);
            await EsperarAsync(await PatchAsync(admin, $"/odata/Empresas({C.EmpresaA})", new { PaisPadrao = "ZZ" }), HttpStatusCode.UnprocessableEntity);

            var modelo = IdDe(await CriarAsync(admin, "/odata/ModelosDocumento", new { Nome = Unico("Modelo regional"), EntidadeAlvo = "Proposta" }));
            await CriarAsync(admin, "/odata/SecoesModelo", new { ModeloDocumentoId = modelo, Nome = "Corpo", Ordem = 1, ConteudoHtml = "<p>Total $proposta.Valor em <field path=\"$proposta.Valor\" format=\"decimal\"></field></p>" });
            var negocio = await NovoNegocioAsync(C.AdminA);
            var id = IdDe(await CriarAsync(admin, "/odata/Propostas", new { Titulo = Unico("Regional"), NegocioId = negocio, ClienteId = C.ClienteA }));
            await CriarAsync(admin, "/odata/Propostas@Produtos", new { PropostaId = id, ProdutoNome = "Licença", Quantidade = 2, PrecoUnitario = 600m });
            await EsperarAsync(await admin.PostAsync($"/odata/Propostas({id})/Recalcular", null), HttpStatusCode.OK);

            async Task<string> HtmlAsync()
            {
                var resp = await admin.PostAsJsonAsync($"/odata/Propostas({id})/RenderizarDocumento", new { modeloId = modelo });
                await EsperarAsync(resp, HttpStatusCode.OK);
                return Prop(await LerJsonAsync(resp), "Html").GetString()!;
            }
            Assert.Contains("Total R$ 1.200,00 em 1.200,00", await HtmlAsync());

            await EsperarAsync(await PatchAsync(admin, $"/odata/Empresas({C.EmpresaA})", new { Idioma = "en-US", PaisPadrao = "US" }), HttpStatusCode.OK);
            Assert.Contains("Total R$ 1,200.00 em 1,200.00", await HtmlAsync());
            var minhas = await LerJsonAsync(await admin.GetAsync("/api/permissoes/minhas"));
            Assert.Equal(("en-US", "US"), (Prop(minhas, "idioma").GetString(), Prop(minhas, "pais").GetString()));

            await PatchAsync(admin, $"/odata/Empresas({C.EmpresaA})", new { Idioma = "es", PaisPadrao = "ES" });
            Assert.Contains("Total R$ 1.200,00 em 1.200,00", await HtmlAsync());
        }
        finally { await RestaurarAsync(admin); }
    }

    [Fact]
    public async Task Whatsapp_usa_o_ddi_do_pais_da_conta()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        try
        {
            var (id, _) = await PropostaCompartilhadaAsync(admin);
            await PatchAsync(admin, $"/odata/Empresas({C.EmpresaA})", new { PaisPadrao = "PT" });
            var resp = await admin.PostAsJsonAsync($"/odata/Propostas({id})/RegistrarEnvio", new { canal = "WhatsApp", destinatario = "912 345 678", origem = "http://localhost:5173" });
            await EsperarAsync(resp, HttpStatusCode.OK);
            Assert.StartsWith("https://wa.me/351912345678?", Prop(await LerJsonAsync(resp), "Whatsapp").GetString());
        }
        finally { await RestaurarAsync(admin); }
    }
}
