using AST.Comercial.Application.Documentos;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Formulas;
using AST.Comercial.Infrastructure.Fusos;

namespace AST.Comercial.Tests.Documentos;

/// <summary>Fuso horário da conta: resolução do id, próxima execução do "Periodicamente", fórmulas e documentos. Sem banco.</summary>
public class FusoHorarioTests
{
    private static readonly DateTime Verao = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("America/Sao_Paulo", -3)]
    [InlineData("E. South America Standard Time", -3)]
    [InlineData("America/Manaus", -4)]
    [InlineData("America/Rio_Branco", -5)]
    public void Resolve_id_IANA_e_do_Windows(string id, int horas)
        => Assert.Equal(TimeSpan.FromHours(horas), FusoHorarioEmpresa.Resolver(id).GetUtcOffset(Verao));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Marte/Olimpo")]
    public void Id_vazio_ou_invalido_cai_em_Brasilia(string? id)
        => Assert.Equal(TimeSpan.FromHours(-3), FusoHorarioEmpresa.Resolver(id).GetUtcOffset(Verao));

    [Fact]
    public void Normalizar_aceita_id_valido_e_recusa_invalido()
    {
        Assert.Equal("America/Manaus", FusoHorarioEmpresa.Normalizar(" America/Manaus "));
        Assert.Equal("America/Sao_Paulo", FusoHorarioEmpresa.Normalizar("E. South America Standard Time"));
        Assert.Null(FusoHorarioEmpresa.Normalizar("Marte/Olimpo"));
    }

    [Fact]
    public void Lista_de_opcoes_tem_os_fusos_do_Brasil_e_a_hora_atual()
    {
        var opcoes = FusoHorarioEmpresa.ListarOpcoes(new DateTime(2026, 6, 1, 15, 30, 0, DateTimeKind.Utc));
        var sp = Assert.Single(opcoes, o => o.Id == "America/Sao_Paulo");
        Assert.Equal("12:30", sp.HoraAtual);
        Assert.Equal("UTC-03:00", sp.Deslocamento);
        Assert.Equal("11:30", Assert.Single(opcoes, o => o.Id == "America/Manaus").HoraAtual);
        Assert.Contains(opcoes, o => o.Grupo == "Mundo");
    }

    [Fact]
    public void Periodicamente_executa_no_relogio_da_conta()
    {
        var nove = new TimeOnly(9, 0);
        var saoPaulo = FusoHorarioEmpresa.Resolver("America/Sao_Paulo");
        var manaus = FusoHorarioEmpresa.Resolver("America/Manaus");

        // 07:00 em Brasília (10:00Z): 09:00 de hoje é 12:00Z.
        Assert.Equal(new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc),
            FusoHorarioEmpresa.ProximaOcorrencia(nove, saoPaulo, new DateTime(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc)));
        // 10:00 em Brasília (13:00Z): já passou, vai para amanhã.
        Assert.Equal(new DateTime(2026, 6, 2, 12, 0, 0, DateTimeKind.Utc),
            FusoHorarioEmpresa.ProximaOcorrencia(nove, saoPaulo, new DateTime(2026, 6, 1, 13, 0, 0, DateTimeKind.Utc)));
        // Manaus (UTC-4): 09:00 é 13:00Z.
        Assert.Equal(new DateTime(2026, 6, 1, 13, 0, 0, DateTimeKind.Utc),
            FusoHorarioEmpresa.ProximaOcorrencia(nove, manaus, new DateTime(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc)));
        // A mesma hora local em dia de virada de data UTC: 22:00 em Brasília é 01:00Z do dia seguinte.
        Assert.Equal(new DateTime(2026, 6, 2, 1, 0, 0, DateTimeKind.Utc),
            FusoHorarioEmpresa.ProximaOcorrencia(new TimeOnly(22, 0), saoPaulo, new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc)));
    }

    [Fact]
    public void Documento_mostra_data_e_hora_no_fuso_da_conta()
    {
        var gravado = new ValorTipado(new DateTime(2026, 1, 1, 2, 0, 0, DateTimeKind.Utc), TipoValor.DataHora);
        var saoPaulo = FusoHorarioEmpresa.Resolver("America/Sao_Paulo");
        var auckland = FusoHorarioEmpresa.Resolver("Pacific/Auckland");

        Assert.Equal("31/12/2025 23:00", FormatadorDocumento.Formatar(gravado, null, "R$", saoPaulo));
        Assert.Equal("01/01/2026 15:00", FormatadorDocumento.Formatar(gravado, null, "R$", auckland));
        // Sem fuso informado vale Brasília (como era antes).
        Assert.Equal("31/12/2025 23:00", FormatadorDocumento.Formatar(gravado, null, "R$"));
        Assert.Equal("31/12/2025", FormatadorDocumento.Formatar(new ValorTipado(gravado.Valor, TipoValor.Data), null, "R$", saoPaulo));
        Assert.Equal("01/01/2026", FormatadorDocumento.Formatar(new ValorTipado(gravado.Valor, TipoValor.Data), null, "R$", auckland));
    }

    [Fact]
    public void Motor_de_documento_usa_o_fuso_dos_dados()
    {
        var dados = new DadosDocumento { Fuso = FusoHorarioEmpresa.Resolver("Pacific/Auckland") };
        dados.Raizes["proposta"] = new RegistroDocumento()
            .Definir("Data", new DateTime(2026, 1, 1, 2, 0, 0, DateTimeKind.Utc), TipoValor.DataHora);
        var r = MotorDocumento.Renderizar("<p>Emitida em $proposta.Data</p>", dados);
        Assert.Contains("01/01/2026 15:00", r.Html);
    }

    [Fact]
    public void Formula_hoje_e_data_local_seguem_o_fuso()
    {
        var variaveis = new Dictionary<string, object?>();
        // Meia-noite local de 01/01/2026 em cada fuso, em UTC.
        var saoPaulo = AvaliadorFormula.Avaliar("new Date(2026, 0, 1, 0, 0, 0)", variaveis, FusoHorarioEmpresa.Resolver("America/Sao_Paulo"));
        var manaus = AvaliadorFormula.Avaliar("new Date(2026, 0, 1, 0, 0, 0)", variaveis, FusoHorarioEmpresa.Resolver("America/Manaus"));
        var padrao = AvaliadorFormula.Avaliar("new Date(2026, 0, 1, 0, 0, 0)", variaveis);

        Assert.Equal(new DateTime(2026, 1, 1, 3, 0, 0, DateTimeKind.Utc), saoPaulo.Valor);
        Assert.Equal(new DateTime(2026, 1, 1, 4, 0, 0, DateTimeKind.Utc), manaus.Valor);
        Assert.Equal(saoPaulo.Valor, padrao.Valor);

        // hoje() devolve a data local de agora: o dia muda conforme o fuso.
        var fuso = FusoHorarioEmpresa.Resolver("Pacific/Kiritimati"); // UTC+14
        var r = AvaliadorFormula.Avaliar("hoje().getDate()", variaveis, fuso);
        Assert.Equal((decimal)TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fuso).Day, r.Valor);
    }

    [Fact]
    public void Campo_do_tipo_Data_grava_o_dia_do_fuso_da_conta()
    {
        // 02:00Z de 01/01 ainda é 31/12 em Brasília e já é 01/01 em Auckland.
        var campo = new Campo { Tipo = TipoCampo.Data, Nome = "x" };
        var instante = new DateTime(2026, 1, 1, 2, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateTime(2025, 12, 31, 0, 0, 0, DateTimeKind.Utc), RecalculadorFormulas.Converter(campo, instante));
        Assert.Equal(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            RecalculadorFormulas.Converter(campo, instante, FusoHorarioEmpresa.Resolver("Pacific/Auckland")));
    }
}
