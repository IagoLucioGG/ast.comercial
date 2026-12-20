using System.Text;
using AST.Comercial.Application;
using AST.Comercial.Application.Seguranca;

namespace AST.Comercial.Tests.Autorizacao;

/// <summary>TOTP (RFC 6238) e política de senha, sem banco.</summary>
public class TotpEPoliticaSenhaTests
{
    // Segredo "12345678901234567890" (vetores de teste do RFC 6238, SHA-1), em Base32.
    private static readonly string SegredoRfc = Totp.ParaBase32(Encoding.ASCII.GetBytes("12345678901234567890"));

    [Theory]
    [InlineData(59L, "287082")]          // RFC: 94287082
    [InlineData(1111111109L, "081804")]  // RFC: 07081804
    [InlineData(1111111111L, "050471")]  // RFC: 14050471
    [InlineData(1234567890L, "005924")]  // RFC: 89005924
    [InlineData(2000000000L, "279037")]  // RFC: 69279037
    public void Gera_os_codigos_dos_vetores_do_rfc_6238(long segundos, string esperado)
        => Assert.Equal(esperado, Totp.Codigo(SegredoRfc, segundos / 30));

    [Fact]
    public void Base32_ida_e_volta()
    {
        var bytes = new byte[] { 1, 2, 3, 250, 251, 252, 0, 99, 100, 7 };
        Assert.Equal(bytes, Totp.DeBase32(Totp.ParaBase32(bytes)));
        Assert.Matches("^[A-Z2-7]{32}$", Totp.GerarSegredo());
    }

    [Fact]
    public void Aceita_uma_janela_para_cada_lado_e_nao_mais()
    {
        var agora = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
        var passo = Totp.PassoDe(agora);
        foreach (var delta in new[] { -1, 0, 1 })
            Assert.True(Totp.Verificar(SegredoRfc, Totp.Codigo(SegredoRfc, passo + delta), agora, null, out var usado) && usado == passo + delta);
        Assert.False(Totp.Verificar(SegredoRfc, Totp.Codigo(SegredoRfc, passo + 2), agora, null, out _));
        Assert.False(Totp.Verificar(SegredoRfc, Totp.Codigo(SegredoRfc, passo - 2), agora, null, out _));
    }

    [Fact]
    public void Nao_aceita_o_mesmo_intervalo_nem_um_anterior_ao_ultimo_usado()
    {
        var agora = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
        var passo = Totp.PassoDe(agora);
        var codigo = Totp.Codigo(SegredoRfc, passo);
        Assert.True(Totp.Verificar(SegredoRfc, codigo, agora, null, out var usado));
        Assert.False(Totp.Verificar(SegredoRfc, codigo, agora, usado, out _));
        Assert.False(Totp.Verificar(SegredoRfc, Totp.Codigo(SegredoRfc, passo - 1), agora, usado, out _));
        Assert.True(Totp.Verificar(SegredoRfc, Totp.Codigo(SegredoRfc, passo + 1), agora, usado, out _));
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("abcdef")]
    [InlineData("")]
    [InlineData(null)]
    public void Formato_invalido_e_recusado(string? codigo)
        => Assert.False(Totp.Verificar(SegredoRfc, codigo, DateTimeOffset.UtcNow, null, out _));

    [Fact]
    public void Aceita_o_codigo_digitado_com_espaco()
    {
        var agora = DateTimeOffset.FromUnixTimeSeconds(1_700_000_000);
        var c = Totp.Codigo(SegredoRfc, Totp.PassoDe(agora));
        Assert.True(Totp.Verificar(SegredoRfc, $"{c[..3]} {c[3..]}", agora, null, out _));
    }

    [Fact]
    public void Uri_otpauth_traz_emissor_conta_e_segredo()
    {
        var uri = Totp.UriOtpAuth("AST Comercial", "ana@teste.local", "ABCDEFGH");
        Assert.StartsWith("otpauth://totp/AST%20Comercial%3Aana%40teste.local?secret=ABCDEFGH", uri);
        Assert.Contains("issuer=AST%20Comercial", uri);
        Assert.Contains("digits=6", uri);
        Assert.Contains("period=30", uri);
    }

    [Fact]
    public void Politica_padrao_so_exige_o_tamanho_minimo()
    {
        var p = new PoliticaSenha();
        Assert.Empty(p.Faltas("abcdefgh"));
        Assert.Equal(["ao menos 8 caracteres"], p.Faltas("abc"));
        Assert.Null(p.VenceEm(null, DateTime.UtcNow.AddYears(-10)));
        Assert.False(p.Vencida(null, DateTime.UtcNow.AddYears(-10), DateTime.UtcNow));
    }

    [Fact]
    public void Mensagem_lista_exatamente_o_que_falta()
    {
        var p = new PoliticaSenha(TamanhoMinimo: 12, ExigeMaiuscula: true, ExigeMinuscula: true, ExigeNumero: true, ExigeSimbolo: true);
        var ex = Assert.Throws<RegraNegocioException>(() => p.Validar("abc"));
        Assert.Equal("A senha precisa ter ao menos 12 caracteres, uma letra maiúscula, um número e um símbolo (como ! @ # $).", ex.Message);
        p.Validar("Abcdefghij1!");
    }

    [Fact]
    public void Vencimento_e_aviso_contam_em_dias()
    {
        var p = new PoliticaSenha(ExpiracaoDias: 90, AvisoDias: 10);
        var agora = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
        Assert.False(p.Vencida(agora.AddDays(-89), agora.AddYears(-1), agora));
        Assert.True(p.Vencida(agora.AddDays(-90), agora.AddYears(-1), agora));
        Assert.Null(p.DiasParaAviso(agora.AddDays(-50), agora.AddYears(-1), agora));
        Assert.Equal(10, p.DiasParaAviso(agora.AddDays(-80), agora.AddYears(-1), agora));
        Assert.Null(p.DiasParaAviso(agora.AddDays(-91), agora.AddYears(-1), agora));
        // Sem data de troca, vale a de criação.
        Assert.True(p.Vencida(null, agora.AddDays(-100), agora));
    }
}
