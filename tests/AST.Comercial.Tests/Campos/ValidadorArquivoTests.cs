using System.IO.Compression;
using System.Text;
using AST.Comercial.Application;
using AST.Comercial.Application.Campos;

namespace AST.Comercial.Tests.Campos;

public class ValidadorArquivoTests
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n...");
    private static readonly byte[] Zip = [0x50, 0x4B, 0x03, 0x04, 0, 0, 0, 0];

    private static ArquivoAprovado Validar(string nome, byte[] bytes, int? mb = null, params string[] permitidas)
        => ValidadorArquivo.Validar(nome, bytes, bytes.Length, new MemoryStream(bytes), mb, permitidas);

    [Fact]
    public void Aceita_formatos_conhecidos_com_o_tipo_detectado_pelo_servidor()
    {
        var aprovado = Validar("Proposta Final.PDF", Pdf);
        Assert.Equal("application/pdf", aprovado.TipoConteudo);
        Assert.Equal("Proposta Final.PDF", aprovado.NomeOriginal);
        Assert.Equal("application/vnd.openxmlformats-officedocument.wordprocessingml.document", Validar("a.docx", Zip).TipoConteudo);
        Assert.Equal("text/csv", Validar("dados.csv", Encoding.Latin1.GetBytes("nome;valor\nJoão;1\n")).TipoConteudo);
    }

    [Theory]
    [InlineData("a.exe")]
    [InlineData("a.dll")]
    [InlineData("a.bat")]
    [InlineData("a.ps1")]
    [InlineData("a.sh")]
    [InlineData("a.js")]
    [InlineData("a.html")]
    [InlineData("a.svg")]
    [InlineData("a.exe.pdf")]
    [InlineData("a.desconhecida")]
    [InlineData("semextensao")]
    public void Recusa_executaveis_scripts_e_extensoes_desconhecidas(string nome)
        => Assert.Throws<RegraNegocioException>(() => Validar(nome, Pdf));

    [Theory]
    [InlineData(new byte[] { (byte)'M', (byte)'Z', 0x90, 0 })]
    [InlineData(new byte[] { 0x7F, (byte)'E', (byte)'L', (byte)'F' })]
    [InlineData(new byte[] { (byte)'#', (byte)'!', (byte)'/', (byte)'b' })]
    [InlineData(new byte[] { 0xCA, 0xFE, 0xBA, 0xBE })]
    public void Recusa_executavel_mesmo_com_extensao_inofensiva(byte[] conteudo)
    {
        Assert.Throws<RegraNegocioException>(() => Validar("relatorio.pdf", conteudo));
        Assert.Throws<RegraNegocioException>(() => Validar("notas.txt", conteudo));
    }

    [Fact]
    public void Exige_que_o_conteudo_combine_com_a_extensao()
    {
        Assert.Throws<RegraNegocioException>(() => Validar("a.pdf", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]));
        Assert.Throws<RegraNegocioException>(() => Validar("a.png", Pdf));
        Assert.Throws<RegraNegocioException>(() => Validar("a.txt", [0x41, 0x00, 0x42]));
    }

    [Fact]
    public void Respeita_limite_de_tamanho_e_lista_de_extensoes_do_campo()
    {
        var quase2Mb = new byte[(2 * 1024 * 1024) + 1];
        Array.Copy(Pdf, quase2Mb, Pdf.Length);
        Assert.Throws<RegraNegocioException>(() => Validar("a.pdf", quase2Mb, 2));
        Validar("a.pdf", quase2Mb, 3);
        Assert.Throws<RegraNegocioException>(() => Validar("a.pdf", Pdf, null, "png", "jpg"));
        Assert.Throws<RegraNegocioException>(() => Validar("a.pdf", []));
        // Sem limite informado vale 10 MB.
        Assert.Throws<RegraNegocioException>(() => Validar("a.pdf", new byte[(10 * 1024 * 1024) + 1].Select((_, i) => i < Pdf.Length ? Pdf[i] : (byte)0x20).ToArray()));
    }

    [Fact]
    public void Zip_com_executavel_dentro_e_recusado()
    {
        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
            zip.CreateEntry("pasta/instalar.exe");
        var bytes = memoria.ToArray();
        Assert.Throws<RegraNegocioException>(() => Validar("pacote.zip", bytes));

        using var limpo = new MemoryStream();
        using (var zip = new ZipArchive(limpo, ZipArchiveMode.Create, leaveOpen: true))
            zip.CreateEntry("leia-me.txt");
        Validar("pacote.zip", limpo.ToArray());
    }

    [Fact]
    public void Limpa_o_nome_sem_perder_acentos_nem_extensao()
    {
        Assert.Equal("contrato ação.pdf", ValidadorArquivo.LimparNome("C:\\pasta\\..\\contrato ação.pdf"));
        Assert.Equal("arquivo", ValidadorArquivo.LimparNome("   "));
        var longo = ValidadorArquivo.LimparNome(new string('a', 400) + ".pdf");
        Assert.Equal(200, longo.Length);
        Assert.EndsWith(".pdf", longo);
    }

    [Fact]
    public void Normaliza_a_lista_de_extensoes_do_campo()
    {
        Assert.Equal(["pdf", "png"], ValidadorArquivo.NormalizarExtensoes([".PDF", "png", "pdf", " "]));
        Assert.Throws<RegraNegocioException>(() => ValidadorArquivo.NormalizarExtensoes(["exe"]));
        Assert.Throws<RegraNegocioException>(() => ValidadorArquivo.NormalizarExtensoes(["xyz"]));
    }
}
