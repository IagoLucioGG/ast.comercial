using System.Text.Json;
using System.Text.Json.Nodes;
using AST.Comercial.Application;
using AST.Comercial.Application.Campos;
using AST.Comercial.Application.Servicos;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Formulas;

namespace AST.Comercial.Tests.Campos;

/// <summary>Duração, cor, data relativa, auditoria mascarada e idioma: regras puras, sem banco.</summary>
public class CamposRarosTests
{
    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();
    private static Campo Campo(TipoCampo tipo) => new() { Nome = "Campo", Tipo = tipo };

    // ---- duração
    [Theory]
    [InlineData("90", 90)]
    [InlineData("1:30", 90)]
    [InlineData("1h30", 90)]
    [InlineData("1h 30min", 90)]
    [InlineData("2h", 120)]
    [InlineData("45min", 45)]
    [InlineData("0", 0)]
    public void Duracao_le_os_formatos_aceitos(string texto, int minutos) => Assert.Equal(minutos, DuracaoCampo.Ler(texto));

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1h75")]
    [InlineData("-5")]
    [InlineData("1,5")]
    public void Duracao_recusa_o_que_nao_e_duracao(string texto) => Assert.Null(DuracaoCampo.Ler(texto));

    [Fact]
    public void Duracao_formata_e_respeita_o_teto()
    {
        Assert.Equal("1h30", DuracaoCampo.Formatar(90));
        Assert.Equal("2h05", DuracaoCampo.Formatar(125));
        Assert.Equal("45min", DuracaoCampo.Formatar(45));
        Assert.Null(DuracaoCampo.Ler((DuracaoCampo.MaximoMinutos + 1).ToString()));
    }

    [Fact]
    public void Duracao_vai_para_ValorInteiro_em_minutos_e_confere_minimo_e_maximo()
    {
        var campo = new Campo { Nome = "Tempo", Tipo = TipoCampo.Duracao, ValorMinimo = 30, ValorMaximo = 600 };
        var vc = new ValorCampo();
        ConversorValorCampo.Aplicar(vc, campo, Json("\"1h30\""), []);
        Assert.Equal(90, vc.ValorInteiro);
        ConversorValorCampo.Aplicar(vc, campo, Json("120"), []);
        Assert.Equal(120, vc.ValorInteiro);
        Assert.Equal(120, ConversorValorCampo.Ler(vc, campo));
        Assert.Contains("menor que 30min", Assert.Throws<RegraNegocioException>(() => ConversorValorCampo.Aplicar(vc, campo, Json("10"), [])).Message);
        Assert.Contains("maior que 10h", Assert.Throws<RegraNegocioException>(() => ConversorValorCampo.Aplicar(vc, campo, Json("\"11h\""), [])).Message);
        Assert.Throws<RegraNegocioException>(() => ConversorValorCampo.Aplicar(vc, campo, Json("\"abc\""), []));
        Assert.Throws<RegraNegocioException>(() => ConversorValorCampo.Aplicar(vc, campo, Json("-3"), []));
        Assert.Throws<RegraNegocioException>(() => ConversorValorCampo.Aplicar(vc, campo, Json("1.5"), []));
    }

    [Fact]
    public void Duracao_soma_em_metas_e_relatorios_como_os_numeros()
    {
        Assert.True(RelatorioMotor.TipoNumericoPersonalizado(TipoCampo.Duracao));
        Assert.Equal("numero", RelatorioMotor.TipoFiltroPersonalizado(TipoCampo.Duracao));
        Assert.Equal("texto", RelatorioMotor.TipoFiltroPersonalizado(TipoCampo.Cor));
        Assert.Equal("data", RelatorioMotor.TipoFiltroPersonalizado(TipoCampo.DataRelativa));
        Assert.Equal("bool", RelatorioMotor.TipoFiltroPersonalizado(TipoCampo.Consentimento));
        Assert.False(RelatorioMotor.TipoNumericoPersonalizado(TipoCampo.Cor));
    }

    // ---- cor
    [Theory]
    [InlineData("#ff0000", "#FF0000")]
    [InlineData("#abc", "#AABBCC")]
    [InlineData(" #1a2B3c ", "#1A2B3C")]
    public void Cor_normaliza_para_RRGGBB(string entrada, string esperado) => Assert.Equal(esperado, CorCampo.Normalizar(entrada));

    [Theory]
    [InlineData("ff0000")]
    [InlineData("#ff00")]
    [InlineData("#gg0000")]
    [InlineData("red")]
    [InlineData("")]
    public void Cor_recusa_formatos_invalidos(string entrada)
    {
        Assert.Null(CorCampo.Normalizar(entrada));
        var campo = Campo(TipoCampo.Cor);
        Assert.Contains("#RRGGBB", Assert.Throws<RegraNegocioException>(() => ConversorValorCampo.Aplicar(new ValorCampo(), campo, Json(JsonSerializer.Serialize(entrada)), [])).Message);
    }

    [Fact]
    public void Cor_e_guardada_em_maiusculas_no_texto()
    {
        var vc = new ValorCampo();
        ConversorValorCampo.Aplicar(vc, Campo(TipoCampo.Cor), Json("\"#0b3d91\""), []);
        Assert.Equal("#0B3D91", vc.ValorTexto);
    }

    // ---- data relativa: a configuração vira fórmula e as funções novas calculam certo
    private static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("America/Sao_Paulo");

    private static DateTime? Calcular(string baseData, bool baseEhData, int quantidade, string unidade, object? valorBase, TipoCampo saida = TipoCampo.DataRelativa)
    {
        var formula = DataRelativaCampo.GerarFormula(baseData, baseEhData, quantidade, unidade);
        var variaveis = new Dictionary<string, object?>
        {
            ["$registro"] = new Dictionary<string, object?> { ["CriadoEm"] = valorBase },
            ["$campos"] = new Dictionary<string, object?> { ["Inicio"] = valorBase },
        };
        var r = AvaliadorFormula.Avaliar(formula, variaveis, Fuso);
        Assert.True(r.Sucesso, r.Erro);
        return RecalculadorFormulas.Converter(new Campo { Tipo = saida }, r.Valor, Fuso) as DateTime?;
    }

    [Fact]
    public void Data_relativa_a_partir_da_criacao_soma_dias_no_fuso_da_conta()
    {
        // 15/01/2026 01:00 UTC = 14/01 22:00 em São Paulo: +30 dias = 13/02.
        var r = Calcular(DataRelativaCampo.BaseCriacao, false, 30, "dias", new DateTime(2026, 1, 15, 1, 0, 0, DateTimeKind.Utc));
        Assert.Equal(new DateTime(2026, 2, 13, 0, 0, 0, DateTimeKind.Utc), r);
    }

    [Fact]
    public void Data_relativa_de_outro_campo_de_data_nao_perde_um_dia()
    {
        // Campo Data guarda meia-noite UTC do dia: 31/01 + 1 mês = 28/02 (mês curto), sem escorregar para 27/02.
        var r = Calcular("Inicio", true, 1, "meses", new DateTime(2026, 1, 31, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(new DateTime(2026, 2, 28, 0, 0, 0, DateTimeKind.Utc), r);
        Assert.Equal(new DateTime(2026, 2, 14, 0, 0, 0, DateTimeKind.Utc), Calcular("Inicio", true, 2, "semanas", new DateTime(2026, 1, 31, 0, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(new DateTime(2025, 12, 31, 0, 0, 0, DateTimeKind.Utc), Calcular("Inicio", true, -31, "dias", new DateTime(2026, 1, 31, 0, 0, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public void Data_relativa_sem_data_de_partida_fica_vazia()
        => Assert.Null(Calcular("Inicio", true, 5, "dias", null));

    [Theory]
    [InlineData("abc def", false)]
    [InlineData("Data_Inicio2", true)]
    [InlineData("", false)]
    [InlineData("$campos.X", false)]
    public void Data_relativa_so_aceita_apelido_simples_como_base(string apelido, bool valido)
        => Assert.Equal(valido, DataRelativaCampo.ApelidoValido(apelido));

    [Fact]
    public void Data_relativa_nao_aceita_valor_digitado()
    {
        var erro = Assert.Throws<RegraNegocioException>(() => ConversorValorCampo.Aplicar(new ValorCampo(), Campo(TipoCampo.DataRelativa), Json("\"2026-01-01\""), []));
        Assert.Contains("calculado", erro.Message);
    }

    [Fact]
    public void Consentimento_e_assinatura_nao_aceitam_formula_nem_valor_pela_gravacao_comum()
    {
        Assert.False(RecalculadorFormulas.TipoAceitaFormula(TipoCampo.Consentimento));
        Assert.False(RecalculadorFormulas.TipoAceitaFormula(TipoCampo.Assinatura));
        Assert.True(RecalculadorFormulas.TipoAceitaFormula(TipoCampo.DataRelativa));
        Assert.True(RecalculadorFormulas.TipoAceitaFormula(TipoCampo.Duracao));
        Assert.Throws<RegraNegocioException>(() => ConversorValorCampo.Aplicar(new ValorCampo(), Campo(TipoCampo.Consentimento), Json("true"), []));
        Assert.Throws<RegraNegocioException>(() => ConversorValorCampo.Aplicar(new ValorCampo(), Campo(TipoCampo.Assinatura), Json("\"x\""), []));
    }

    [Fact]
    public void Valores_expostos_as_formulas_por_tipo()
    {
        var quando = new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal(90, MontadorContextoFormula.ValorParaFormula(Campo(TipoCampo.Duracao), new ValorCampo { Ativo = true, ValorInteiro = 90 }));
        Assert.Equal("#FF0000", MontadorContextoFormula.ValorParaFormula(Campo(TipoCampo.Cor), new ValorCampo { Ativo = true, ValorTexto = "#FF0000" }));
        Assert.Equal(quando, MontadorContextoFormula.ValorParaFormula(Campo(TipoCampo.DataRelativa), new ValorCampo { Ativo = true, ValorDataHora = quando }));
        Assert.Equal(true, MontadorContextoFormula.ValorParaFormula(Campo(TipoCampo.Consentimento), new ValorCampo { Ativo = true, ValorBooleano = true }));
        Assert.Equal(quando, MontadorContextoFormula.ValorParaFormula(Campo(TipoCampo.Assinatura), new ValorCampo { Ativo = true, ValorDataHora = quando }));
        Assert.Null(MontadorContextoFormula.ValorParaFormula(Campo(TipoCampo.Assinatura), new ValorCampo { Ativo = false, ValorDataHora = quando }));
    }

    // ---- assinatura: só PNG de verdade
    private static readonly byte[] PngDeUmPixel = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==");

    [Fact]
    public void Assinatura_aceita_png_e_recusa_outros_conteudos()
    {
        AssinaturaCampoServico.ValidarPng(PngDeUmPixel);
        Assert.Throws<RegraNegocioException>(() => AssinaturaCampoServico.ValidarPng([]));
        Assert.Throws<RegraNegocioException>(() => AssinaturaCampoServico.ValidarPng("<svg onload=alert(1)></svg>"u8.ToArray()));
        Assert.Throws<RegraNegocioException>(() => AssinaturaCampoServico.ValidarPng(new byte[AssinaturaCampoServico.TamanhoMaximoBytes + 1]));
        // PNG com largura absurda no IHDR.
        var enorme = (byte[])PngDeUmPixel.Clone();
        enorme[16] = 0x7F;
        Assert.Throws<RegraNegocioException>(() => AssinaturaCampoServico.ValidarPng(enorme));
    }

    // ---- título em outros idiomas
    [Theory]
    [InlineData("en", "en-US")]
    [InlineData("en-US", "en-US")]
    [InlineData("EN_us", "en-US")]
    [InlineData("es-MX", "es")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData(null, "pt-BR")]
    [InlineData("fr", "pt-BR")]
    public void Idioma_da_conta_e_normalizado(string? bruto, string esperado) => Assert.Equal(esperado, IdiomaConta.Normalizar(bruto));

    [Fact]
    public void Titulo_traduzido_com_o_portugues_como_reserva()
    {
        var c = new Campo { Nome = "Telefone", RotuloEnUs = "Phone", RotuloEs = "  " };
        Assert.Equal("Phone", IdiomaConta.Rotulo(c, "en-US"));
        Assert.Equal("Telefone", IdiomaConta.Rotulo(c, "es"));      // espanhol em branco: reserva
        Assert.Equal("Telefone", IdiomaConta.Rotulo(c, "pt-BR"));
        Assert.Equal("Telefone", IdiomaConta.Rotulo(new Campo { Nome = "Telefone" }, "en-US"));
    }

    // ---- auditoria: valores de campos marcados saem do histórico
    [Fact]
    public void Auditoria_troca_os_valores_marcados_nos_tres_formatos()
    {
        var props = new HashSet<string> { "Email" };
        var chaves = new HashSet<string> { "Cliente_Apelido" };

        var simples = JsonNode.Parse(MascaraAuditoria.Anonimizar("""{"Email":"a@b.com","Telefone":"1199"}""", props, chaves)!)!;
        Assert.Equal(MascaraAuditoria.Marcador, simples["Email"]!.GetValue<string>());
        Assert.Equal("1199", simples["Telefone"]!.GetValue<string>());

        const string comRelacionados = """
            {"Entidade":{"Email":"a@b.com","Nome":"Ana"},"Relacionados":[
              {"CampoChave":"Cliente_Apelido","ValorTexto":"Aninha","ValorInteiro":null,"OpcoesValorIds":[3]},
              {"CampoChave":"Cliente_Outro","ValorTexto":"fica"}]}
            """;
        var rel = JsonNode.Parse(MascaraAuditoria.Anonimizar(comRelacionados, props, chaves)!)!;
        Assert.Equal(MascaraAuditoria.Marcador, rel["Entidade"]!["Email"]!.GetValue<string>());
        Assert.Equal("Ana", rel["Entidade"]!["Nome"]!.GetValue<string>());
        Assert.Equal(MascaraAuditoria.Marcador, rel["Relacionados"]![0]!["ValorTexto"]!.GetValue<string>());
        Assert.Empty(rel["Relacionados"]![0]!["OpcoesValorIds"]!.AsArray());
        Assert.Equal("fica", rel["Relacionados"]![1]!["ValorTexto"]!.GetValue<string>());

        var lista = JsonNode.Parse(MascaraAuditoria.Anonimizar("""[{"CampoChave":"Cliente_Apelido","ValorTexto":"Aninha"}]""", props, chaves)!)!;
        Assert.Equal(MascaraAuditoria.Marcador, lista[0]!["ValorTexto"]!.GetValue<string>());

        Assert.Null(MascaraAuditoria.Anonimizar(null, props, chaves));
        Assert.Equal("não é json", MascaraAuditoria.Anonimizar("não é json", props, chaves));
    }

    // ---- exportação em CSV: ; do Excel pt-BR e sem injeção de fórmula
    [Fact]
    public void Exportacao_csv_escapa_e_protege_contra_formula()
    {
        var export = new ExportacaoLgpd(DateTime.UtcNow, "Admin", "Cliente", 7,
            [new CampoExportado("Nome", "Cliente_Nome", "sistema", "Texto", "=HYPERLINK(\"x\")"), new CampoExportado("Obs", "Cliente_Obs", "sistema", "Texto", "a;b")],
            [new ConsentimentoExportado("Aceite", "Aceite", new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), 2, "termo", "Tela", "Ana", null)],
            [new AlteracaoExportada(new DateTime(2026, 1, 2, 0, 0, 0, DateTimeKind.Utc), "Ana", "Alteracao", "Nome", "Ana", "Ana Maria")]);
        var csv = LgpdServico.ParaCsv(export);
        Assert.StartsWith("Seção;Campo;Valor;Data e hora;Detalhe", csv);
        Assert.Contains("'=HYPERLINK", csv);
        Assert.Contains("\"a;b\"", csv);
        Assert.Contains("Consentimento;Aceite;Aceite;", csv);
        Assert.Contains("Histórico;Nome;Ana Maria;", csv);
    }
}
