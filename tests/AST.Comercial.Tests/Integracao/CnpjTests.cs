using System.Net;
using AST.Comercial.Application.Clientes;

namespace AST.Comercial.Tests.Integracao;

/// <summary>Consulta de CNPJ: validação, leitura da resposta da BrasilAPI (sem rede) e regras do endpoint que não chegam ao serviço externo.</summary>
public class CnpjTests(ApiFixture api) : TesteApi(api)
{
    private const string BrasilApiExemplo = """
    {
      "cnpj": "11222333000181",
      "razao_social": "EMPRESA EXEMPLO LTDA",
      "nome_fantasia": "Exemplo Tech",
      "email": "CONTATO@EXEMPLO.COM.BR",
      "ddd_telefone_1": "1133334444",
      "cep": "01310100",
      "logradouro": "AVENIDA PAULISTA",
      "numero": "1000",
      "complemento": "SALA 12",
      "bairro": "BELA VISTA",
      "municipio": "SAO PAULO",
      "uf": "SP",
      "descricao_situacao_cadastral": "ATIVA"
    }
    """;

    [Theory]
    [InlineData("11.222.333/0001-81", true)]
    [InlineData("11222333000181", true)]
    [InlineData("11222333000182", false)]   // dígito verificador errado
    [InlineData("11111111111111", false)]   // todos iguais
    [InlineData("1122233300018", false)]    // 13 dígitos
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Valida_cnpj_com_digitos_verificadores(string? texto, bool esperado)
        => Assert.Equal(esperado, CnpjUtil.EhValido(texto));

    [Theory]
    [InlineData("1133334444", "(11) 3333-4444")]
    [InlineData("11999998888", "(11) 99999-8888")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Formata_telefone_do_ddd_telefone_1(string? bruto, string? esperado)
        => Assert.Equal(esperado, CnpjUtil.FormatarTelefone(bruto));

    [Fact]
    public void Mapeia_o_json_da_brasilapi_para_o_dto()
    {
        var d = CnpjUtil.MapearBrasilApi(BrasilApiExemplo);

        Assert.Equal("EMPRESA EXEMPLO LTDA", d.RazaoSocial);
        Assert.Equal("Exemplo Tech", d.NomeFantasia);
        Assert.Equal("contato@exemplo.com.br", d.Email);
        Assert.Equal("(11) 3333-4444", d.Telefone);
        Assert.Equal("01310-100", d.Cep);
        Assert.Equal("AVENIDA PAULISTA, 1000 - SALA 12 - BELA VISTA", d.Endereco);
        Assert.Equal("SAO PAULO", d.Cidade);
        Assert.Equal("SP", d.Estado);
        Assert.Equal("ATIVA", d.Situacao);
    }

    [Fact]
    public void Mapeia_campos_ausentes_ou_vazios_como_nulos()
    {
        var d = CnpjUtil.MapearBrasilApi("""{ "razao_social": "X LTDA", "nome_fantasia": "", "email": null, "numero": "S/N" }""");

        Assert.Equal("X LTDA", d.RazaoSocial);
        Assert.Null(d.NomeFantasia);
        Assert.Null(d.Email);
        Assert.Null(d.Telefone);
        Assert.Null(d.Cep);
        Assert.Equal("S/N", d.Endereco);
    }

    [Fact]
    public async Task Cnpj_invalido_devolve_400_sem_consultar_o_servico_externo()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        var erro = await EsperarAsync(await admin.GetAsync("/api/cnpj/11222333000182"), HttpStatusCode.BadRequest);
        Assert.Contains("CNPJ", erro);
        await EsperarAsync(await admin.GetAsync("/api/cnpj/abc"), HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Consulta_devolve_os_dados_404_quando_nao_existe_e_502_quando_o_servico_cai()
    {
        using var admin = await ComoAsync(Cenario.EmailAdminA);

        var ok = await admin.GetAsync($"/api/cnpj/{CnpjFalso.Existe}");
        await EsperarAsync(ok, HttpStatusCode.OK);
        var d = await LerJsonAsync(ok);
        Assert.Equal("EMPRESA EXEMPLO LTDA", Prop(d, "RazaoSocial").GetString());
        Assert.Equal("SP", Prop(d, "Estado").GetString());

        await EsperarAsync(await admin.GetAsync($"/api/cnpj/{CnpjFalso.NaoExiste}"), HttpStatusCode.NotFound);
        var fora = await admin.GetAsync($"/api/cnpj/{CnpjFalso.ForaDoAr}");
        Assert.Equal(HttpStatusCode.BadGateway, fora.StatusCode);
        Assert.Contains("manualmente", await fora.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Consulta_exige_usuario_autenticado()
    {
        using var anonimo = Api.ClienteAnonimo();

        var resp = await anonimo.GetAsync("/api/cnpj/11222333000181");

        Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
    }
}
