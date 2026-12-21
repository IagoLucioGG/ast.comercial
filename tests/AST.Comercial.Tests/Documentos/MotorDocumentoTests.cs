using AST.Comercial.Application.Documentos;

namespace AST.Comercial.Tests.Documentos;

/// <summary>Motor de documento: campos nas três formas, formatos, repetições, condições e limpeza.</summary>
public class MotorDocumentoTests
{
    private static DadosDocumento Dados()
    {
        var d = new DadosDocumento { Hoje = new DateTime(2027, 3, 10, 15, 0, 0, DateTimeKind.Utc) };
        d.Raizes["proposta"] = new RegistroDocumento()
            .Definir("Titulo", "Implantação <ERP>", TipoValor.Texto)
            .Definir("Codigo", "PRO-12-1", TipoValor.Texto)
            .Definir("Valor", 1234.5m, TipoValor.Moeda, "valortotal")
            .Definir("Desconto", 0m, TipoValor.Moeda)
            .Definir("DataExpiracao", new DateTime(2027, 4, 1, 3, 0, 0, DateTimeKind.Utc), TipoValor.Data, "datadevalidade", "validade")
            .Definir("Observacoes", "Linha 1\nLinha 2", TipoValor.Texto)
            .Definir("Consultar Contratos", "Sim, ver anexo", TipoValor.Texto);
        d.Raizes["cliente"] = new RegistroDocumento().Definir("Nome", "Acme & Filhos", TipoValor.Texto).Definir("Documento", "12.345.678/0001-90", TipoValor.Texto, "cnpj");
        d.Raizes["empresa"] = new RegistroDocumento().Definir("Nome", "AST", TipoValor.Texto);
        RegistroDocumento Item(string nome, decimal qtd, decimal preco, string grupo) => new RegistroDocumento()
            .Definir("ProdutoNome", nome, TipoValor.Texto, "nome")
            .Definir("Quantidade", (double)qtd, TipoValor.Decimal)
            .Definir("PrecoUnitario", preco, TipoValor.Moeda)
            .Definir("Total", qtd * preco, TipoValor.Moeda)
            .Definir("Produto", new RegistroDocumento().Definir("Nome", nome, TipoValor.Texto).Definir("Grupo", grupo, TipoValor.Texto), TipoValor.Objeto);
        var a = Item("Licença", 2, 500m, "Software");
        var b = Item("Treinamento", 1, 234.5m, "Serviço");
        d.Itens.AddRange([a, b]);
        d.Blocos.Add(new BlocoDocumento(new RegistroDocumento().Definir("Nome", "Software", TipoValor.Texto).Definir("Subtotal", 1000m, TipoValor.Moeda), [a]));
        d.Blocos.Add(new BlocoDocumento(new RegistroDocumento().Definir("Nome", "Serviços", TipoValor.Texto).Definir("Subtotal", 234.5m, TipoValor.Moeda), [b]));
        d.Parcelas.Add(new RegistroDocumento().Definir("Numero", 1, TipoValor.Numero).Definir("Valor", 1234.5m, TipoValor.Moeda));
        return d;
    }

    private static MotorDocumento.Resultado R(string html) => MotorDocumento.Renderizar(html, Dados());

    [Fact]
    public void Campo_do_editor_com_formato_e_valor_escapado()
    {
        var r = R("<p><field path=\"$proposta.Titulo\">x</field> - <field path=\"$proposta.Valor\" format=\"extenso\">v</field></p>");
        Assert.Equal("<p>Implantação &lt;ERP&gt; - mil duzentos e trinta e quatro reais e cinquenta centavos</p>", r.Html);
        Assert.Empty(r.Avisos);
    }

    [Fact]
    public void Campo_no_formato_da_ploomes_mantem_o_estilo()
    {
        var r = R("<p><field format=\"d\" key=\"quote_date\">[Proposta.Data de validade]</field> <field key=\"contact_name\" style=\"color: red;\">[Cliente.Nome]</field></p>");
        Assert.Equal("<p>01/04/2027 <span style=\"color: red;\">Acme &amp; Filhos</span></p>", r.Html);
    }

    [Fact]
    public void Texto_com_cifrao_acha_o_maior_nome_de_campo_e_aceita_formato()
    {
        var r = R("<p>Total: $proposta.Valor|extenso. Contratos: $proposta.Consultar Contratos. Cliente $cliente.CNPJ, válida até $proposta.Data de validade. Hoje: $hoje</p>");
        Assert.Equal("<p>Total: mil duzentos e trinta e quatro reais e cinquenta centavos. Contratos: Sim, ver anexo. Cliente 12.345.678/0001-90, válida até 01/04/2027. Hoje: 10/03/2027</p>", r.Html);
        Assert.Empty(r.Avisos);
    }

    [Fact]
    public void Moeda_data_e_quebra_de_linha_por_padrao()
    {
        var r = R("<p><field path=\"$proposta.Valor\"></field>|<field path=\"$proposta.DataExpiracao\"></field>|<field path=\"$proposta.Observacoes\"></field></p>");
        Assert.Equal("<p>R$ 1.234,50|01/04/2027|Linha 1<br>Linha 2</p>", r.Html);
    }

    [Fact]
    public void Repete_linhas_da_tabela_por_item_e_por_bloco_com_filtro()
    {
        var r = R("<table><tbody><tr data-each=\"itens\"><td>$indice</td><td>$item.ProdutoNome</td><td>$item.Quantidade</td><td><field path=\"$item.Total\"></field></td></tr></tbody></table>"
            .Replace("$indice", "<span data-if=\"$indice > 0\">#</span>"));
        Assert.Equal("<table><tbody><tr><td><span>#</span></td><td>Licença</td><td>2</td><td>R$ 1.000,00</td></tr><tr><td><span>#</span></td><td>Treinamento</td><td>1</td><td>R$ 234,50</td></tr></tbody></table>", r.Html);

        var blocos = R("<div data-each=\"blocos\"><h3>$bloco.Nome ($bloco.Subtotal)</h3><p data-each=\"itens\">$item.Produto.Nome</p></div>");
        Assert.Equal("<div><h3>Software (R$ 1.000,00)</h3><p>Licença</p></div><div><h3>Serviços (R$ 234,50)</h3><p>Treinamento</p></div>", blocos.Html);

        var filtrado = R("<ul><li data-each=\"$proposta.Itens\" data-filter=\"$item.Produto.Grupo == 'Serviço'\">$produto.Nome</li></ul>");
        Assert.Equal("<ul><li>Treinamento</li></ul>", filtrado.Html);
    }

    [Fact]
    public void Condicao_esconde_elemento_e_erro_vira_aviso()
    {
        var r = R("<p data-if=\"$proposta.Desconto > 0\">Com desconto</p><p data-if=\"$proposta.Valor > 1000\">Grande</p><p data-if=\"$proposta.Valor >\">x</p>");
        Assert.Equal("<p>Grande</p>", r.Html);
        Assert.Contains(r.Avisos, a => a.StartsWith("Condição com erro"));
    }

    [Fact]
    public void Campo_desconhecido_some_e_gera_aviso()
    {
        var r = R("<p>A<field path=\"$proposta.NaoExiste\"></field>B $cliente.Inexistente C $item.Nome</p>");
        Assert.Equal("<p>AB  C </p>", r.Html);
        Assert.Contains("Campo não encontrado: $proposta.NaoExiste.", r.Avisos);
        Assert.Contains(r.Avisos, a => a.Contains("$cliente.Inexistente"));
        Assert.Contains(r.Avisos, a => a.Contains("fora de uma repetição"));
    }

    [Fact]
    public void Tira_script_eventos_e_links_javascript_mas_mantem_estilo()
    {
        var r = R("<style>h1{color:red}</style><h1 onclick=\"x()\">T</h1><script>alert(1)</script><a href=\"javascript:alert(1)\">a</a><img src=\"data:image/png;base64,AAA\"><iframe src=\"https://x\"></iframe>");
        Assert.Equal("<style>h1{color:red}</style><h1>T</h1><a>a</a><img src=\"data:image/png;base64,AAA\">", r.Html);
    }

    [Fact]
    public void Texto_com_cifrao_que_nao_e_campo_fica_como_esta()
    {
        Assert.Equal("<p>Custa $5 ou US$ 10, $algo.qualquer</p>", R("<p>Custa $5 ou US$ 10, $algo.qualquer</p>").Html);
    }

    [Theory]
    [InlineData(0.5, "cinquenta centavos")]
    [InlineData(1, "um real")]
    [InlineData(21.01, "vinte e um reais e um centavo")]
    [InlineData(100, "cem reais")]
    [InlineData(1500, "mil e quinhentos reais")]
    [InlineData(2_000_000, "dois milhões de reais")]
    [InlineData(1_200_345.67, "um milhão, duzentos mil trezentos e quarenta e cinco reais e sessenta e sete centavos")]
    public void Valor_por_extenso(double valor, string esperado) => Assert.Equal(esperado, Extenso.Reais((decimal)valor));

    [Fact]
    public void Html_real_exportado_da_ploomes_e_preenchido_sem_sobrar_marcador()
    {
        var pasta = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "HTML ploomes");
        if (!Directory.Exists(pasta)) return; // a pasta só existe no repositório
        foreach (var arquivo in Directory.GetFiles(pasta, "*.html"))
        {
            var relogio = System.Diagnostics.Stopwatch.StartNew();
            var r = MotorDocumento.Renderizar(File.ReadAllText(arquivo), Dados());
            Assert.True(relogio.ElapsedMilliseconds < 3000, $"{Path.GetFileName(arquivo)} demorou {relogio.ElapsedMilliseconds} ms");
            Assert.DoesNotContain("<field", r.Html);
            Assert.DoesNotContain("[Proposta.", r.Html);
            Assert.DoesNotContain("[Cliente.", r.Html);
            Assert.DoesNotContain("<script", r.Html);
        }
    }

    [Fact]
    public void Pagina_tem_margens_e_quebra_entre_secoes()
    {
        var html = ComposicaoDocumento.Montar("<b>Topo</b>", ComposicaoDocumento.Secao("Capa", "c") + ComposicaoDocumento.Secao("Itens", "i"), "Rodapé",
            new LayoutDocumento(20, 10, 12, true), "PRO-1-1");
        Assert.Contains("margin: 20mm 12mm 10mm 12mm", html);
        Assert.Contains("break-before: page", html);
        Assert.Contains("<header class=\"doc-cabecalho\"><b>Topo</b></header>", html);
        Assert.Contains("<footer class=\"doc-rodape\">Rodapé</footer>", html);
    }
}
