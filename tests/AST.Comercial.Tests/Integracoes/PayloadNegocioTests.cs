using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Integracoes;

namespace AST.Comercial.Tests.Integracoes;

/// <summary>Contrato dos dados enviados ao ERP quando um negócio é ganho.</summary>
public class PayloadNegocioTests
{
    private static readonly IReadOnlyDictionary<string, object?> SemCampos = new Dictionary<string, object?>();

    private static EntradaPayloadNegocio Entrada(PessoaContato? contato = null, IReadOnlyList<ItemNegocio>? itens = null,
        IReadOnlyDictionary<string, object?>? camposCliente = null) => new(
        Negocio: new Negocio
        {
            Id = 10, Titulo = "Contrato anual", Valor = 48500.5m, ClienteId = 7, FunilId = 1, EtapaId = 3, StatusId = 2,
            FechadoEm = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc), MoedaId = 1, ResponsavelId = 4
        },
        Cliente: new Cliente
        {
            Id = 7, Nome = "Metalúrgica Alfa", RazaoSocial = "Metalúrgica Alfa Ltda", Documento = "11.222.333/0001-81",
            InscricaoEstadual = "123.456.789.110", CodigoCnae = "2512-8/00", Endereco = "Rua A, 100", Bairro = "Centro",
            Cidade = "São Paulo", Estado = "SP", Cep = "01001-000", Pais = "Brasil"
        },
        Contato: contato,
        Responsavel: new Usuario { Id = 4, Nome = "Maria", Email = "maria@empresa.com" },
        Moeda: new Moeda { Id = 1, Codigo = "BRL", Simbolo = "R$", Nome = "Real" },
        Funil: "Funil Padrão", Etapa: "Proposta", Status: "Ganho",
        Itens: itens ?? [],
        CamposNegocio: SemCampos, CamposCliente: camposCliente ?? SemCampos, CamposContato: SemCampos);

    [Fact]
    public void Mantem_os_campos_planos_que_os_mapeamentos_antigos_usam()
    {
        var (dados, _) = PayloadNegocio.Montar(Entrada());

        Assert.Equal(10L, dados["Id"]);
        Assert.Equal("Contrato anual", dados["Titulo"]);
        Assert.Equal(48500.5m, dados["Valor"]);
        Assert.Equal(7L, dados["ClienteId"]);
        Assert.Equal(3L, dados["EtapaId"]);
        Assert.NotNull(dados["FechadoEm"]);
    }

    [Fact]
    public void Inclui_o_cliente_completo_com_dados_fiscais_e_endereco()
    {
        var (dados, _) = PayloadNegocio.Montar(Entrada());
        var cliente = Assert.IsType<Dictionary<string, object?>>(dados["Cliente"]);

        Assert.Equal("11.222.333/0001-81", cliente["Documento"]);
        Assert.Equal("11222333000181", cliente["DocumentoNumeros"]);
        Assert.Equal("123.456.789.110", cliente["InscricaoEstadual"]);
        Assert.Equal("2512-8/00", cliente["CodigoCnae"]);
        Assert.Equal("Centro", cliente["Bairro"]);
        Assert.Equal("SP", cliente["Estado"]);
        Assert.Equal("Brasil", cliente["Pais"]);
    }

    [Fact]
    public void Inclui_responsavel_moeda_funil_etapa_e_status_por_nome()
    {
        var (dados, _) = PayloadNegocio.Montar(Entrada());

        Assert.Equal("Maria", ((Dictionary<string, object?>)dados["Responsavel"]!)["Nome"]);
        Assert.Equal("BRL", ((Dictionary<string, object?>)dados["Moeda"]!)["Codigo"]);
        Assert.Equal("Proposta", ((Dictionary<string, object?>)dados["Etapa"]!)["Nome"]);
        Assert.Equal("Funil Padrão", ((Dictionary<string, object?>)dados["Funil"]!)["Nome"]);
        Assert.Equal("Ganho", ((Dictionary<string, object?>)dados["Status"]!)["Nome"]);
    }

    [Fact]
    public void Sem_contato_a_chave_fica_nula_em_vez_de_quebrar()
    {
        var (dados, _) = PayloadNegocio.Montar(Entrada(contato: null));
        Assert.Null(dados["Contato"]);
    }

    [Fact]
    public void Contato_traz_cargo_documento_e_decisor()
    {
        var contato = new PessoaContato { Id = 5, Nome = "Carlos", Cargo = "Compras", Documento = "123.456.789-09", Decisor = true };
        var (dados, _) = PayloadNegocio.Montar(Entrada(contato));
        var c = Assert.IsType<Dictionary<string, object?>>(dados["Contato"]);

        Assert.Equal("Carlos", c["Nome"]);
        Assert.Equal("12345678909", c["DocumentoNumeros"]);
        Assert.Equal(true, c["Decisor"]);
    }

    [Fact]
    public void Itens_saem_ordenados_com_codigo_do_produto()
    {
        var itens = new[]
        {
            new ItemNegocio { Id = 2, Ordem = 2, Descricao = "Serviço B", Quantidade = 1, PrecoUnitario = 50, Total = 50 },
            new ItemNegocio { Id = 1, Ordem = 1, Descricao = "Peça A", Quantidade = 2, PrecoUnitario = 100, Desconto = 10, Total = 180,
                              ProdutoId = 9, Produto = new Produto { Id = 9, Nome = "Peça A (catálogo)", Codigo = "PA-01" } },
        };
        var (_, lista) = PayloadNegocio.Montar(Entrada(itens: itens));

        Assert.Equal(2, lista.Count);
        Assert.Equal("PA-01", lista[0]["ProdutoCodigo"]);
        Assert.Equal("Peça A (catálogo)", lista[0]["ProdutoNome"]);
        Assert.Equal(180m, lista[0]["Total"]);
        Assert.Equal("Serviço B", lista[1]["ProdutoNome"]); // sem produto: usa a descrição
    }

    [Fact]
    public void Campos_personalizados_do_cliente_ficam_dentro_de_Cliente_Campos()
    {
        var campos = new Dictionary<string, object?> { ["Cliente_abc123"] = "ERP-000123" };
        var (dados, _) = PayloadNegocio.Montar(Entrada(camposCliente: campos));
        var cliente = (Dictionary<string, object?>)dados["Cliente"]!;

        Assert.Equal("ERP-000123", ((Dictionary<string, object?>)cliente["Campos"]!)["Cliente_abc123"]);
    }

    [Fact]
    public void Mapeamento_resolve_caminhos_aninhados_e_gera_o_array_de_itens()
    {
        var itens = new[]
        {
            new ItemNegocio { Id = 1, Ordem = 1, Descricao = "Peça A", Quantidade = 2, PrecoUnitario = 100, Total = 200,
                              Produto = new Produto { Codigo = "PA-01", Nome = "Peça A" } },
        };
        var (dados, lista) = PayloadNegocio.Montar(Entrada(itens: itens));

        var mapas = new[]
        {
            Mapa("Cliente.DocumentoNumeros", "cliente.cnpj", 1),
            Mapa("Cliente.InscricaoEstadual", "cliente.ie", 2),
            Mapa("Valor", "venda.total", 3),
            Mapa("FechadoEm", "venda.data", 4),
            Mapa("Moeda.Codigo", "venda.moeda", 5),
            Mapa("ProdutoCodigo", "venda.itens[*].codigo", 6),
            Mapa("Quantidade", "venda.itens[*].quantidade", 7),
        };
        var corpo = JsonDocument.Parse(ProcessadorMapeamento.MontarBodySaida(dados, lista, mapas).ToJsonString()).RootElement;

        Assert.Equal("11222333000181", corpo.GetProperty("cliente").GetProperty("cnpj").GetString());
        Assert.Equal("123.456.789.110", corpo.GetProperty("cliente").GetProperty("ie").GetString());
        Assert.Equal(48500.5m, corpo.GetProperty("venda").GetProperty("total").GetDecimal());
        Assert.Equal("BRL", corpo.GetProperty("venda").GetProperty("moeda").GetString());
        var item = corpo.GetProperty("venda").GetProperty("itens")[0];
        Assert.Equal("PA-01", item.GetProperty("codigo").GetString());
        Assert.Equal(2m, item.GetProperty("quantidade").GetDecimal());
    }

    [Fact]
    public void Template_resolve_caminho_aninhado_com_cultura_invariante()
    {
        var (dados, _) = PayloadNegocio.Montar(Entrada());
        var texto = ExecutorFluxoSaida.Substituir(
            "{\"cnpj\":\"{{Cliente.DocumentoNumeros}}\",\"valor\":{{Valor}},\"em\":\"{{FechadoEm}}\",\"cidade\":\"{{Cliente.Cidade}}\"}",
            dados, new Dictionary<string, JsonElement>());

        var json = JsonDocument.Parse(texto).RootElement;
        Assert.Equal("11222333000181", json.GetProperty("cnpj").GetString());
        Assert.Equal(48500.5m, json.GetProperty("valor").GetDecimal()); // ponto decimal, mesmo com servidor em pt-BR
        Assert.StartsWith("2026-11-29T12:00:00", json.GetProperty("em").GetString());
        Assert.Equal("São Paulo", json.GetProperty("cidade").GetString());
    }

    private static MapeamentoCampoIntegracao Mapa(string interno, string externo, int ordem)
        => new() { CampoInterno = interno, CampoExterno = externo, Ordem = ordem };
}
