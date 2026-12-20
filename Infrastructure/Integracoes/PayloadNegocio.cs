using AST.Comercial.Application.Campos;
using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Infrastructure.Integracoes;

/// <summary>Tudo o que a integração de saída precisa saber sobre um negócio (já carregado do banco).</summary>
public sealed record EntradaPayloadNegocio(
    Negocio Negocio,
    Cliente Cliente,
    PessoaContato? Contato,
    Usuario? Responsavel,
    Moeda? Moeda,
    string? Funil,
    string? Etapa,
    string? Status,
    IReadOnlyList<ItemNegocio> Itens,
    IReadOnlyDictionary<string, object?> CamposNegocio,
    IReadOnlyDictionary<string, object?> CamposCliente,
    IReadOnlyDictionary<string, object?> CamposContato);

/// <summary>
/// Monta os dados que o motor de integração de saída usa em mapeamentos e templates.
/// Função pura (sem banco). Os campos planos antigos continuam existindo; o resto vem em sub-objetos,
/// acessíveis por caminho, por exemplo <c>Cliente.Documento</c> ou <c>Cliente.Campos.Cliente_abc123</c>.
/// </summary>
public static class PayloadNegocio
{
    public static Dictionary<string, object?> NovoDicionario() => new(StringComparer.OrdinalIgnoreCase);

    public static (Dictionary<string, object?> Dados, List<Dictionary<string, object?>> Itens) Montar(EntradaPayloadNegocio e)
    {
        var n = e.Negocio;
        var dados = NovoDicionario();

        // Campos planos (já existiam; mapeamentos antigos continuam funcionando)
        dados["Id"] = n.Id;
        dados["Titulo"] = n.Titulo;
        dados["Valor"] = n.Valor;
        dados["ClienteId"] = n.ClienteId;
        dados["FunilId"] = n.FunilId;
        dados["EtapaId"] = n.EtapaId;
        dados["StatusId"] = n.StatusId;
        dados["FechadoEm"] = n.FechadoEm;
        dados["PrevisaoFechamento"] = n.PrevisaoFechamento;
        dados["ChaveExterna"] = n.ChaveExterna;
        dados["MoedaId"] = n.MoedaId;
        dados["PessoaContatoId"] = n.PessoaContatoId;
        dados["ResponsavelId"] = n.ResponsavelId;

        // Sub-objetos
        dados["Funil"] = Referencia(n.FunilId, e.Funil);
        dados["Etapa"] = Referencia(n.EtapaId, e.Etapa);
        dados["Status"] = n.StatusId is null ? null : Referencia(n.StatusId.Value, e.Status);
        dados["Moeda"] = e.Moeda is null ? null : Com(("Id", e.Moeda.Id), ("Codigo", e.Moeda.Codigo), ("Simbolo", e.Moeda.Simbolo), ("Nome", e.Moeda.Nome));
        dados["Responsavel"] = e.Responsavel is null ? null : Com(("Id", e.Responsavel.Id), ("Nome", e.Responsavel.Nome), ("Email", e.Responsavel.Email));
        dados["Cliente"] = DadosDoCliente(e.Cliente, e.CamposCliente);
        dados["Contato"] = e.Contato is null ? null : DadosDoContato(e.Contato, e.CamposContato);
        dados["Campos"] = Copiar(e.CamposNegocio);

        var itens = e.Itens.OrderBy(i => i.Ordem).Select(DadosDoItem).ToList();
        return (dados, itens);
    }

    public static Dictionary<string, object?> DadosDoCliente(Cliente c, IReadOnlyDictionary<string, object?>? campos = null) => Com(
        ("Id", c.Id), ("Nome", c.Nome), ("RazaoSocial", c.RazaoSocial),
        ("Documento", c.Documento), ("DocumentoNumeros", SomenteDigitos(c.Documento)),
        ("InscricaoEstadual", c.InscricaoEstadual), ("CodigoCnae", c.CodigoCnae),
        ("Email", c.Email), ("Telefone", c.Telefone), ("Site", c.Site),
        ("Endereco", c.Endereco), ("Bairro", c.Bairro), ("Complemento", c.Complemento),
        ("Cidade", c.Cidade), ("Estado", c.Estado), ("Cep", c.Cep), ("Pais", c.Pais),
        ("ChaveExterna", c.ChaveExterna), ("Campos", Copiar(campos)));

    public static Dictionary<string, object?> DadosDoContato(PessoaContato c, IReadOnlyDictionary<string, object?>? campos = null) => Com(
        ("Id", c.Id), ("Nome", c.Nome), ("Email", c.Email), ("Telefone", c.Telefone), ("Cargo", c.Cargo),
        ("Documento", c.Documento), ("DocumentoNumeros", SomenteDigitos(c.Documento)),
        ("Decisor", c.Decisor), ("ChaveExterna", c.ChaveExterna), ("Campos", Copiar(campos)));

    public static Dictionary<string, object?> DadosDoItem(ItemNegocio i) => Com(
        ("Id", i.Id), ("Ordem", i.Ordem), ("ProdutoId", i.ProdutoId),
        ("ProdutoCodigo", i.Produto?.Codigo), ("ProdutoNome", i.Produto?.Nome ?? i.Descricao),
        ("Descricao", i.Descricao), ("Quantidade", i.Quantidade), ("PrecoUnitario", i.PrecoUnitario),
        ("Desconto", i.Desconto), ("Total", i.Total));

    /// <summary>Valor de um campo personalizado como o ERP o enxerga: lista devolve o texto da opção.</summary>
    public static object? ValorDoCampo(ValorCampo v, TipoCampo tipo)
        => tipo switch
        {
            TipoCampo.Lista => v.OpcaoValorNome,
            TipoCampo.MultiLista or TipoCampo.Anexo => ConversorValorCampo.LerRotulos(v),
            _ => ConversorValorCampo.Ler(v, tipo),
        };

    /// <summary>Com o campo à mão: campos de vários valores saem como lista.</summary>
    public static object? ValorDoCampo(ValorCampo v, Campo campo)
        => campo.PermiteMultiplosValores && ConversorValorCampo.TipoAceitaMultiplos(campo.Tipo) && campo.Tipo != TipoCampo.Anexo
            ? ConversorValorCampo.Ler(v, campo)
            : ValorDoCampo(v, campo.Tipo);

    public static string? SomenteDigitos(string? texto)
        => string.IsNullOrWhiteSpace(texto) ? null : new string(texto.Where(char.IsDigit).ToArray());

    private static Dictionary<string, object?> Referencia(long id, string? nome) => Com(("Id", id), ("Nome", nome));

    private static Dictionary<string, object?> Com(params (string Chave, object? Valor)[] itens)
    {
        var d = NovoDicionario();
        foreach (var (chave, valor) in itens) d[chave] = valor;
        return d;
    }

    private static Dictionary<string, object?> Copiar(IReadOnlyDictionary<string, object?>? origem)
    {
        var d = NovoDicionario();
        if (origem is not null) foreach (var (k, v) in origem) d[k] = v;
        return d;
    }
}
