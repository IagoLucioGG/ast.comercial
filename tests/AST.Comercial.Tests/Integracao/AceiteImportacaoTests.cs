using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Roteiro de aceite da importação de dados por planilha (docs/aceite/04-automacoes-integracoes.md, cenários AUT-3x):
/// modelo, análise, validação, execução em segundo plano, duplicidade, relatório de erros e recusas do arquivo.
/// </summary>
public class AceiteImportacaoTests(ApiFixture api) : TesteApi(api)
{
    private static MultipartFormDataContent Form(string entidade, string csv, string? mapeamento = null, string? duplicidade = null, string? chave = null,
        string nomeArquivo = "planilha.csv", byte[]? bytes = null, Encoding? codificacao = null)
    {
        var form = new MultipartFormDataContent { { new StringContent(entidade), "entidade" } };
        var conteudo = new ByteArrayContent(bytes ?? (codificacao ?? new UTF8Encoding(false)).GetBytes(csv));
        conteudo.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(conteudo, "arquivo", nomeArquivo);
        if (mapeamento is not null) form.Add(new StringContent(mapeamento), "mapeamento");
        if (duplicidade is not null) form.Add(new StringContent(duplicidade), "duplicidade");
        if (chave is not null) form.Add(new StringContent(chave), "chave");
        return form;
    }

    private static string Mapa(params (int Coluna, string Campo)[] colunas)
        => JsonSerializer.Serialize(colunas.ToDictionary(c => c.Coluna.ToString(), c => c.Campo));

    /// <summary>Inicia a importação e espera o segundo plano terminar.</summary>
    private async Task<JsonElement> ImportarAsync(HttpClient http, MultipartFormDataContent form)
    {
        var resp = await http.PostAsync("/api/importacoes/executar", form);
        await EsperarAsync(resp, HttpStatusCode.Accepted);
        var id = Prop(await LerJsonAsync(resp), "id").GetInt64();
        for (var i = 0; i < 150; i++)
        {
            var atual = await LerJsonAsync(await http.GetAsync($"/api/importacoes/{id}"));
            if (Prop(atual, "status").GetString() is not ("Processando" or "Pendente")) return atual;
            await Task.Delay(200);
        }
        throw new TimeoutException($"A importação {id} não terminou a tempo.");
    }

    private Task<List<Cliente>> ClientesPorEmailAsync(string email)
        => Api.NoBancoAsync(C.EmpresaA, db => db.Clientes.IgnoreQueryFilters().AsNoTracking().Where(c => c.Email == email && c.Ativo).ToListAsync());

    // ---------------------------------------------------------------- modelo e análise

    [Fact]
    public async Task Modelo_de_planilha_traz_o_cabecalho_de_cada_entidade_e_recusa_outras()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        foreach (var (rota, esperado) in new[] { ("clientes", "CNPJ/CPF"), ("contatos", "Cliente (nome)"), ("produtos", "Preço"), ("negocios", "Título") })
        {
            var resp = await admin.GetAsync($"/api/importacoes/modelo/{rota}.csv");
            await EsperarAsync(resp, HttpStatusCode.OK);
            Assert.StartsWith("text/csv", resp.Content.Headers.ContentType!.MediaType);
            var texto = await resp.Content.ReadAsStringAsync();
            Assert.Contains(esperado, texto);
        }
        var recusa = await EsperarAsync(await admin.GetAsync("/api/importacoes/modelo/pedidos.csv"), HttpStatusCode.NotFound);
        Assert.Contains("Entidade não importável", recusa);
    }

    [Fact]
    public async Task Analise_sugere_o_mapeamento_pelo_cabecalho_e_oferece_as_chaves_de_duplicidade()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var analise = await LerJsonAsync(await admin.PostAsync("/api/importacoes/analisar",
            Form("clientes", "Nome;E-mail;Telefone;Coluna esquisita\nAna Aceite;ana@aceite.teste;11999990001;x\nBia Aceite;bia@aceite.teste;11999990002;y\n")));

        Assert.Equal(2, Prop(analise, "totalLinhas").GetInt32());
        Assert.Equal(4, Prop(analise, "cabecalhos").GetArrayLength());
        var sugestao = Prop(analise, "sugestao").EnumerateArray().ToDictionary(s => Prop(s, "coluna").GetInt32(), s => Prop(s, "campo").GetString());
        Assert.Equal("Nome", sugestao[0]);
        Assert.Equal("Email", sugestao[1]);
        Assert.Equal("Telefone", sugestao[2]);
        Assert.False(sugestao.ContainsKey(3));   // coluna que ninguém reconhece fica para o usuário decidir
        var chaves = Prop(analise, "chavesDuplicidade").EnumerateArray().Select(c => Prop(c, "chave").GetString()).ToList();
        Assert.Equal(["email", "documento", "nome"], chaves);
    }

    [Fact]
    public async Task Planilha_em_Windows_1252_com_acento_e_lida_certo()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var analise = await LerJsonAsync(await admin.PostAsync("/api/importacoes/analisar",
            Form("clientes", "Nome;Cidade\nAção Ltda;São Paulo\n", codificacao: Encoding.GetEncoding(1252))));

        var linha = Prop(analise, "amostra")[0];
        Assert.Equal("Ação Ltda", linha[0].GetString());
        Assert.Equal("São Paulo", linha[1].GetString());
        Assert.Contains("1252", Prop(analise, "codificacao").GetString());
    }

    // ---------------------------------------------------------------- validação e execução

    [Fact]
    public async Task Validacao_aponta_a_linha_o_campo_e_o_valor_de_cada_erro()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var csv = "Nome;E-mail;CNPJ\nBoa Ltda;boa@aceite.teste;11222333000181\n;sem-nome@aceite.teste;\nRuim Ltda;email-ruim;\nCurto Ltda;;123\n";
        var r = await LerJsonAsync(await admin.PostAsync("/api/importacoes/validar",
            Form("clientes", csv, Mapa((0, "Nome"), (1, "Email"), (2, "Documento")))));

        Assert.Equal(4, Prop(r, "totalLinhas").GetInt32());
        Assert.Equal(1, Prop(r, "validas").GetInt32());
        Assert.Equal(3, Prop(r, "invalidas").GetInt32());
        var erros = Prop(r, "erros").EnumerateArray().ToList();
        Assert.Contains(erros, e => Prop(e, "campo").GetString() == "Nome" && Prop(e, "mensagem").GetString()!.Contains("obrigatório"));
        Assert.Contains(erros, e => Prop(e, "campo").GetString() == "E-mail" && Prop(e, "valor").GetString() == "email-ruim");
        Assert.Contains(erros, e => Prop(e, "campo").GetString() == "CNPJ/CPF" && Prop(e, "mensagem").GetString()!.Contains("11 dígitos"));
        Assert.All(erros, e => Assert.True(Prop(e, "linha").GetInt32() >= 2));   // a linha 1 é o cabeçalho
    }

    [Fact]
    public async Task Importacao_grava_as_linhas_validas_registra_no_historico_e_gera_o_relatorio_de_erros()
    {
        var marca = Guid.NewGuid().ToString("N")[..8];
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var csv = $"Nome;E-mail;Telefone\nImporta {marca} 1;i1.{marca}@aceite.teste;11 99999-0001\nImporta {marca} 2;i2.{marca}@aceite.teste;11 99999-0002\n;sem.nome.{marca}@aceite.teste;11 99999-0003\nImporta {marca} 4;ruim-{marca};11 99999-0004\n";

        var imp = await ImportarAsync(admin, Form("clientes", csv, Mapa((0, "Nome"), (1, "Email"), (2, "Telefone"))));

        Assert.Equal("ConcluidaComErros", Prop(imp, "status").GetString());
        Assert.Equal(4, Prop(imp, "totalLinhas").GetInt32());
        Assert.Equal(2, Prop(imp, "criadas").GetInt32());
        Assert.Equal(2, Prop(imp, "falhas").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(Prop(imp, "usuarioNome").GetString()));   // quem importou aparece no histórico
        Assert.Single(await ClientesPorEmailAsync($"i1.{marca}@aceite.teste"));
        Assert.Single(await ClientesPorEmailAsync($"i2.{marca}@aceite.teste"));
        Assert.Empty(await ClientesPorEmailAsync($"sem.nome.{marca}@aceite.teste"));   // linha com erro não é gravada

        var id = Prop(imp, "id").GetInt64();
        var relatorio = await admin.GetAsync($"/api/importacoes/{id}/erros.csv");
        await EsperarAsync(relatorio, HttpStatusCode.OK);
        var texto = await relatorio.Content.ReadAsStringAsync();
        Assert.Contains("Linha;Campo;Erro;Valor informado", texto);
        Assert.Contains($"ruim-{marca}", texto);

        var historico = await LerJsonAsync(await admin.GetAsync("/api/importacoes?pagina=1&tamanho=5"));
        Assert.Contains(Prop(historico, "itens").EnumerateArray(), i => Prop(i, "id").GetInt64() == id && Prop(i, "entidadeRotulo").GetString() == "Clientes");
        await EsperarAsync(await admin.GetAsync("/api/importacoes/999999999"), HttpStatusCode.NotFound);
        await EsperarAsync(await admin.GetAsync("/api/importacoes/999999999/erros.csv"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Duplicidade_por_email_ignora_ou_atualiza_o_que_ja_existe()
    {
        var marca = Guid.NewGuid().ToString("N")[..8];
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        var mapa = Mapa((0, "Nome"), (1, "Email"));
        string Csv(string sufixo) => $"Nome;E-mail\nDup {marca} A{sufixo};da.{marca}@aceite.teste\nDup {marca} B{sufixo};db.{marca}@aceite.teste\n";

        var primeira = await ImportarAsync(admin, Form("clientes", Csv(""), mapa, "Permitir"));
        Assert.Equal(2, Prop(primeira, "criadas").GetInt32());

        // A validação conta quantas linhas já existem para a chave escolhida.
        var validacao = await LerJsonAsync(await admin.PostAsync("/api/importacoes/validar", Form("clientes", Csv(""), mapa, null, "email")));
        Assert.Equal(2, Prop(validacao, "duplicadas").GetInt32());

        var ignorada = await ImportarAsync(admin, Form("clientes", Csv(" novo"), mapa, "Ignorar", "email"));
        Assert.Equal("Concluida", Prop(ignorada, "status").GetString());
        Assert.Equal((0, 2), (Prop(ignorada, "criadas").GetInt32(), Prop(ignorada, "ignoradas").GetInt32()));
        var a = Assert.Single(await ClientesPorEmailAsync($"da.{marca}@aceite.teste"));
        Assert.Equal($"Dup {marca} A", a.Nome);   // nada mudou

        var atualizada = await ImportarAsync(admin, Form("clientes", Csv(" novo"), mapa, "Atualizar", "email"));
        Assert.Equal((0, 2), (Prop(atualizada, "criadas").GetInt32(), Prop(atualizada, "atualizadas").GetInt32()));
        a = Assert.Single(await ClientesPorEmailAsync($"da.{marca}@aceite.teste"));
        Assert.Equal($"Dup {marca} A novo", a.Nome);
        Assert.Single(await ClientesPorEmailAsync($"db.{marca}@aceite.teste"));   // sem criar repetido
    }

    [Fact]
    public async Task Importa_produtos_com_preco_em_formato_brasileiro_e_negocios_pelo_nome_do_cliente()
    {
        var marca = Guid.NewGuid().ToString("N")[..8];
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        var produto = await ImportarAsync(admin, Form("produtos", $"Nome;Código;Preço\nProduto {marca};COD-{marca};1.234,56\n", Mapa((0, "Nome"), (1, "Codigo"), (2, "Preco"))));
        Assert.Equal("Concluida", Prop(produto, "status").GetString());
        var gravado = await Api.NoBancoAsync(C.EmpresaA, db => db.Produtos.IgnoreQueryFilters().AsNoTracking().SingleAsync(p => p.Codigo == $"COD-{marca}"));
        Assert.Equal(1234.56m, gravado.Preco);

        var cliente = await Api.NoBancoAsync(C.EmpresaA, async db =>
        {
            var c = new Cliente { EmpresaId = C.EmpresaA, Nome = $"Cliente import {marca}" };
            db.Clientes.Add(c);
            await db.SaveChangesAsync();
            return c.Id;
        });
        var negocio = await ImportarAsync(admin, Form("negocios",
            $"Título;Cliente;Valor\nNegócio {marca};Cliente import {marca};2.500,00\nSem cliente {marca};Ninguém {marca};10\n",
            Mapa((0, "Titulo"), (1, "Cliente"), (2, "Valor"))));
        Assert.Equal("ConcluidaComErros", Prop(negocio, "status").GetString());
        Assert.Equal((1, 1), (Prop(negocio, "criadas").GetInt32(), Prop(negocio, "falhas").GetInt32()));
        var criado = await Api.NoBancoAsync(C.EmpresaA, db => db.Negocios.IgnoreQueryFilters().AsNoTracking().SingleAsync(n => n.Titulo == $"Negócio {marca}"));
        Assert.Equal(cliente, criado.ClienteId);
        Assert.Equal(2500m, criado.Valor);
        Assert.NotEqual(0, criado.EtapaId);   // sem funil na planilha, entra na primeira etapa do primeiro funil

        var relatorio = await (await admin.GetAsync($"/api/importacoes/{Prop(negocio, "id").GetInt64()}/erros.csv")).Content.ReadAsStringAsync();
        Assert.Contains("não encontrado", relatorio);
    }

    // ---------------------------------------------------------------- recusas

    [Fact]
    public async Task Arquivo_invalido_e_recusado_antes_de_ler_os_dados()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);
        async Task<string> Recusa(MultipartFormDataContent form, string rota = "analisar", HttpStatusCode status = HttpStatusCode.UnprocessableEntity)
            => await EsperarAsync(await admin.PostAsync($"/api/importacoes/{rota}", form), status);

        Assert.Contains("extensão .csv", await Recusa(Form("clientes", "Nome\nAna\n", nomeArquivo: "planilha.xlsx")));
        Assert.Contains("vazio", await Recusa(Form("clientes", "", nomeArquivo: "vazio.csv")));
        Assert.Contains("só o cabeçalho", await Recusa(Form("clientes", "Nome;E-mail\n")));
        Assert.Contains("Formato não aceito", await Recusa(Form("clientes", "", bytes: [0x7F, 0x45, 0x4C, 0x46, 0x02, 0x01, 0x01, 0x00, 0x41, 0x42])));
        Assert.Contains("Entidade inválida", await Recusa(Form("pedidos", "Nome\nAna\n")));
        Assert.Contains("Informe o mapeamento", await Recusa(Form("clientes", "Nome\nAna\n"), "validar"));
        Assert.Contains("Mapeie uma coluna para os campos obrigatórios", await Recusa(Form("clientes", "E-mail\na@b.teste\n", Mapa((0, "Email"))), "validar"));
        Assert.Contains("Informe a chave de duplicidade", await Recusa(Form("clientes", "Nome\nAna\n", Mapa((0, "Nome")), "Ignorar"), "executar"));
    }

    [Fact]
    public async Task Vendedor_padrao_nao_acessa_a_importacao()
    {
        using var ana = await ComoAsync(Cenario.EmailAna);
        // O perfil Vendedor padrão não tem a entidade Importação na matriz de permissões: nem importa, nem vê o histórico.
        var erro = await EsperarAsync(await ana.PostAsync("/api/importacoes/executar", Form("clientes", "Nome\nAna\n", Mapa((0, "Nome")))), HttpStatusCode.Forbidden);
        Assert.Contains("Sem permissão para criar Importações", erro);
        Assert.Contains("Sem permissão para ver Importações", await EsperarAsync(await ana.GetAsync("/api/importacoes"), HttpStatusCode.Forbidden));
        await EsperarAsync(await ana.GetAsync("/api/importacoes/modelo/clientes.csv"), HttpStatusCode.Forbidden);
    }
}
