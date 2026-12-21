using System.Text.RegularExpressions;
using AST.Comercial.Application.Campos;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Documentos;

public sealed record CampoCatalogoDto(string Caminho, string Rotulo, string Tipo);

/// <summary>Grupo de campos do editor. <c>Repeticao</c>: lista do data-each em que o grupo vale (itens, blocos, parcelas).</summary>
public sealed record GrupoCatalogoDto(string Raiz, string Rotulo, string? Repeticao, List<CampoCatalogoDto> Campos);

/// <summary>
/// Campos que os modelos podem usar, com os mesmos nomes do <see cref="CarregadorDadosDocumento"/>
/// (para o editor nunca oferecer um campo que o documento não preenche).
/// </summary>
public static partial class CatalogoCamposDocumento
{
    private static readonly HashSet<string> Ocultas =
        ["Id", "Ativo", "EmpresaId", "ChaveExterna", "AtualizadoEm", "OutrasPropriedades", "SenhaHash", "TokenIntegracao", "SenhaAlteradaEm", "MfaSegredoCifrado", "MfaUltimoPasso", "MfaTentativasFalhas", "MfaBloqueadoAte"];

    public static async Task<List<GrupoCatalogoDto>> ListarAsync(AppDbContext db, CancellationToken ct)
    {
        var personalizados = await db.Campos.AsNoTracking().Where(c => !c.Nativo
                && (c.EntidadeAlvo == EntidadeAlvo.Proposta || c.EntidadeAlvo == EntidadeAlvo.Cliente || c.EntidadeAlvo == EntidadeAlvo.PessoaContato
                    || c.EntidadeAlvo == EntidadeAlvo.Negocio || c.EntidadeAlvo == EntidadeAlvo.ItemProposta || c.EntidadeAlvo == EntidadeAlvo.Produto
                    || c.EntidadeAlvo == EntidadeAlvo.Usuario))
            .OrderBy(c => c.Ordem).ThenBy(c => c.Nome).ToListAsync(ct);
        // Título do campo no idioma da conta (pt-BR é a reserva quando não há tradução).
        var idioma = await IdiomaConta.ObterAsync(db, db.EmpresaIdAtual, ct);
        List<CampoCatalogoDto> Extras(EntidadeAlvo alvo, string prefixo) => personalizados.Where(c => c.EntidadeAlvo == alvo)
            .SelectMany(c => CamposDoCatalogo(c, prefixo, idioma)).ToList();

        var proposta = Fixos("$proposta",
            ("Titulo", "Título", "Texto"), ("Codigo", "Código (PRO-252-1)", "Texto"), ("Numero", "Número", "Numero"), ("Revisao", "Revisão", "Numero"),
            ("Tipo", "Tipo", "Texto"), ("Data", "Data", "Data"), ("DataExpiracao", "Validade", "Data"), ("Valor", "Valor total", "Moeda"),
            ("Subtotal", "Subtotal dos itens", "Moeda"), ("Desconto", "Desconto geral", "Moeda"), ("CustoFrete", "Frete", "Moeda"),
            ("ModalFrete", "Modalidade do frete", "Texto"), ("FormaPagamento", "Forma de pagamento", "Texto"), ("NumeroParcelas", "Nº de parcelas", "Numero"),
            ("PrazoEntrega", "Prazo de entrega", "Texto"), ("Observacoes", "Observações", "Texto"), ("Descricao", "Descrição", "Texto"),
            ("QuantidadeItens", "Quantidade de itens", "Numero"), ("Moeda", "Moeda", "Texto"), ("Responsavel", "Responsável", "Texto"),
            ("Destinatario", "Destinatário (contato)", "Texto"), ("Cliente", "Nome do cliente", "Texto"), ("StatusAprovacao", "Situação da aprovação", "Texto"),
            ("StatusResposta", "Resposta do cliente", "Texto"), ("RespondidaPorNome", "Aceita por", "Texto"), ("RespondidaEm", "Respondida em", "DataHora"));
        proposta.AddRange(Extras(EntidadeAlvo.Proposta, "$proposta"));

        var cliente = Refletidos(typeof(Cliente), "$cliente");
        cliente.AddRange(Extras(EntidadeAlvo.Cliente, "$cliente"));
        var contato = Refletidos(typeof(PessoaContato), "$contato");
        contato.AddRange(Extras(EntidadeAlvo.PessoaContato, "$contato"));
        var negocio = Refletidos(typeof(Negocio), "$negocio");
        negocio.AddRange(Fixos("$negocio", ("Etapa", "Etapa", "Texto"), ("Funil", "Funil", "Texto")));
        negocio.AddRange(Extras(EntidadeAlvo.Negocio, "$negocio"));

        var item = Fixos("$item",
            ("ProdutoNome", "Produto / descrição", "Texto"), ("Partes", "Partes do kit", "Texto"), ("ProdutoCodigo", "Código do produto", "Texto"), ("Quantidade", "Quantidade", "Decimal"),
            ("Unidade", "Unidade", "Texto"), ("PrecoUnitario", "Preço unitário", "Moeda"), ("Desconto", "Desconto (%)", "Percentual"), ("Total", "Total do item", "Moeda"));
        item.AddRange(Extras(EntidadeAlvo.ItemProposta, "$item"));
        item.AddRange(Refletidos(typeof(Produto), "$item.Produto").Select(c => c with { Rotulo = $"Produto: {c.Rotulo}" }));
        item.AddRange(Extras(EntidadeAlvo.Produto, "$item.Produto").Select(c => c with { Rotulo = $"Produto: {c.Rotulo}" }));

        return
        [
            new("proposta", "Proposta", null, proposta),
            new("cliente", "Cliente", null, cliente),
            new("contato", "Contato (destinatário)", null, contato),
            new("negocio", "Negócio", null, negocio),
            new("usuario", "Responsável", null, [.. Fixos("$usuario", ("Nome", "Nome", "Texto"), ("Email", "E-mail", "Texto"), ("Cargo", "Cargo", "Texto"),
                ("Departamento", "Departamento", "Texto"), ("FotoUrl", "Foto (endereço)", "Texto")), .. Extras(EntidadeAlvo.Usuario, "$usuario")]),
            new("empresa", "Sua empresa", null, Fixos("$empresa", ("Nome", "Nome", "Texto"), ("RazaoSocial", "Razão social", "Texto"), ("Cnpj", "CNPJ", "Texto"),
                ("Telefone", "Telefone", "Texto"), ("Email", "E-mail", "Texto"), ("Endereco", "Endereço", "Texto"), ("Cidade", "Cidade", "Texto"),
                ("Estado", "Estado", "Texto"), ("Cep", "CEP", "Texto"), ("LogoUrl", "Logo (endereço)", "Texto"))),
            new("item", "Item (na repetição de itens)", "itens", item),
            new("bloco", "Bloco (na repetição de blocos)", "blocos", Fixos("$bloco", ("Nome", "Nome do bloco", "Texto"), ("Subtotal", "Subtotal do bloco", "Moeda"),
                ("QuantidadeItens", "Quantidade de itens", "Numero"))),
            new("parcela", "Parcela (na repetição de parcelas)", "parcelas", Fixos("$parcela", ("Numero", "Número", "Numero"),
                ("DataVencimento", "Vencimento", "Data"), ("Valor", "Valor", "Moeda"), ("Percentual", "Percentual", "Percentual"), ("Descricao", "Descrição", "Texto"))),
            new("hoje", "Data", null, [new("$hoje", "Data de hoje", "Data")]),
        ];
    }

    /// <summary>
    /// Variáveis que valem nas mensagens (e-mail da automação, aviso da regra de aprovação) do cadastro informado:
    /// os mesmos nomes do <see cref="CarregadorDadosDocumento.CarregarRegistroAsync"/>.
    /// </summary>
    public static async Task<List<GrupoCatalogoDto>> ListarParaMensagemAsync(AppDbContext db, EntidadeAlvo alvo, CancellationToken ct)
    {
        string[] raizes = alvo switch
        {
            EntidadeAlvo.Cliente => ["cliente", "usuario", "empresa", "hoje"],
            EntidadeAlvo.PessoaContato => ["contato", "cliente", "usuario", "empresa", "hoje"],
            EntidadeAlvo.Negocio => ["negocio", "cliente", "contato", "usuario", "empresa", "hoje"],
            EntidadeAlvo.Atividade => ["atividade", "negocio", "cliente", "contato", "usuario", "empresa", "hoje"],
            EntidadeAlvo.Proposta => ["proposta", "negocio", "cliente", "contato", "usuario", "empresa", "hoje"],
            _ => ["empresa", "hoje"],
        };
        var todos = await ListarAsync(db, ct);
        var grupos = raizes.Where(r => r != "atividade").Select(r => todos.First(g => g.Raiz == r)).ToList();
        if (raizes.Contains("atividade"))
        {
            var campos = Refletidos(typeof(Atividade), "$atividade");
            var personalizados = await db.Campos.AsNoTracking().Where(c => !c.Nativo && c.EntidadeAlvo == EntidadeAlvo.Atividade)
                .OrderBy(c => c.Ordem).ThenBy(c => c.Nome).ToListAsync(ct);
            var idioma = await IdiomaConta.ObterAsync(db, db.EmpresaIdAtual, ct);
            campos.AddRange(personalizados.SelectMany(c => CamposDoCatalogo(c, "$atividade", idioma)));
            grupos.Insert(0, new GrupoCatalogoDto("atividade", "Atividade", null, campos));
        }
        return grupos;
    }

    /// <summary>O campo e, nos tipos que guardam mais que um valor (consentimento, assinatura), "quando" e "quem".</summary>
    private static IEnumerable<CampoCatalogoDto> CamposDoCatalogo(Campo c, string prefixo, string idioma)
    {
        var rotulo = IdiomaConta.Rotulo(c, idioma);
        yield return new CampoCatalogoDto($"{prefixo}.{c.ObterApelido()}", rotulo, Tipo(c.Tipo));
        if (c.Tipo == TipoCampo.Consentimento) yield return new CampoCatalogoDto($"{prefixo}.{c.ObterApelido()}Em", $"{rotulo} (em)", "DataHora");
        if (c.Tipo is TipoCampo.Consentimento or TipoCampo.Assinatura) yield return new CampoCatalogoDto($"{prefixo}.{c.ObterApelido()}Por", $"{rotulo} (por)", "Texto");
    }

    private static List<CampoCatalogoDto> Fixos(string prefixo, params (string Nome, string Rotulo, string Tipo)[] campos)
        => campos.Select(c => new CampoCatalogoDto($"{prefixo}.{c.Nome}", c.Rotulo, c.Tipo)).ToList();

    private static List<CampoCatalogoDto> Refletidos(Type tipo, string prefixo)
        => ContextoFormula.PropriedadesSimples(tipo).Where(p => !Ocultas.Contains(p.Name))
            .Select(p =>
            {
                var t = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
                var tipoTexto = t == typeof(decimal) ? "Moeda" : t == typeof(double) || t == typeof(float) ? "Decimal"
                    : t == typeof(int) || t == typeof(long) ? "Numero" : t == typeof(DateTime) ? "Data" : t == typeof(bool) ? "Booleano" : "Texto";
                return new CampoCatalogoDto($"{prefixo}.{p.Name}", RegexMaiuscula().Replace(p.Name, " "), tipoTexto);
            }).ToList();

    [GeneratedRegex("(?<=[a-zà-ú])(?=[A-Z])")]
    private static partial Regex RegexMaiuscula();

    private static string Tipo(TipoCampo t) => t switch
    {
        TipoCampo.Moeda => "Moeda", TipoCampo.Decimal => "Decimal", TipoCampo.Percentagem => "Percentual", TipoCampo.Numero => "Numero",
        TipoCampo.Data or TipoCampo.DataRelativa => "Data", TipoCampo.DataHora or TipoCampo.Assinatura => "DataHora",
        TipoCampo.Booleano or TipoCampo.Consentimento => "Booleano", TipoCampo.Html => "Html", _ => "Texto",
    };
}
