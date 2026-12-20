using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using AST.Comercial.Infrastructure.Formulas;

namespace AST.Comercial.Application.Documentos;

/// <summary>
/// Gera o HTML do documento a partir do modelo. Função pura (sem banco), testável.
///
/// Campos, em três formas (as duas últimas vêm da Ploomes):
/// <list type="bullet">
/// <item><c>&lt;field path="$proposta.Valor" format="extenso"&gt;…&lt;/field&gt;</c> (editor do AST);</item>
/// <item><c>&lt;field format="d"&gt;[Proposta.Data]&lt;/field&gt;</c> (HTML exportado da Ploomes);</item>
/// <item>texto <c>$proposta.Data de validade</c> ou <c>$proposta.Valor|extenso</c> (modelos importados).</item>
/// </list>
/// Estrutura: <c>data-each="itens|blocos|parcelas"</c> repete o elemento (com <c>data-filter</c> opcional) e
/// <c>data-if="expressão"</c> mostra o elemento só se a condição for verdadeira (mesma linguagem das fórmulas).
/// Valores entram sempre como texto (sem HTML do usuário). Elementos e atributos perigosos saem.
/// </summary>
public static partial class MotorDocumento
{
    private static readonly HashSet<string> ElementosProibidos =
        ["script", "iframe", "object", "embed", "form", "base", "meta", "link", "applet", "frame", "frameset", "noscript", "input", "button", "textarea", "select"];
    private static readonly HashSet<string> AtributosUrl = ["href", "src", "action", "formaction", "xlink:href", "srcset", "background", "poster"];

    /// <summary>Objetos que um modelo pode usar e os nomes da Ploomes/variações que levam a eles.</summary>
    private static readonly Dictionary<string, string[]> Raizes = new()
    {
        ["proposta"] = ["proposta", "documento", "cotacao", "orcamento"],
        ["cliente"] = ["cliente", "empresacliente"],
        ["contato"] = ["contato", "pessoa", "destinatario", "contatodaproposta"],
        ["negocio"] = ["negocio", "oportunidade"],
        ["usuario"] = ["usuario", "criador", "responsavel", "vendedor", "usuarioresponsavel"],
        ["empresa"] = ["empresa", "conta", "minhaempresa"],
        ["item"] = ["item", "produtodaproposta", "itemdaproposta"],
        ["bloco"] = ["bloco", "secao", "grupo"],
        ["parcela"] = ["parcela"],
        ["atividade"] = ["atividade", "tarefa"],
    };
    private static readonly Dictionary<string, string> RaizPorApelido =
        Raizes.SelectMany(kv => kv.Value.Select(a => (a, kv.Key))).ToDictionary(x => x.a, x => x.Key);

    public sealed record Resultado(string Html, IReadOnlyList<string> Avisos);

    private sealed record Escopo(Dictionary<string, RegistroDocumento> Objetos, List<RegistroDocumento>? ItensDoBloco, int? Indice)
    {
        public Escopo Com(string nome, RegistroDocumento r, List<RegistroDocumento>? itens, int indice)
            => new(new Dictionary<string, RegistroDocumento>(Objetos, StringComparer.OrdinalIgnoreCase) { [nome] = r }, itens ?? ItensDoBloco, indice);
    }

    private sealed class Contexto(DadosDocumento dados, IDocument doc)
    {
        public DadosDocumento Dados { get; } = dados;
        public IDocument Doc { get; } = doc;
        public SortedSet<string> Avisos { get; } = new(StringComparer.Ordinal);
    }

    public static Resultado Renderizar(string? html, DadosDocumento dados)
    {
        if (string.IsNullOrWhiteSpace(html)) return new("", []);
        var doc = new HtmlParser().ParseDocument(html);
        var ctx = new Contexto(dados, doc);
        var escopo = new Escopo(new Dictionary<string, RegistroDocumento>(dados.Raizes, StringComparer.OrdinalIgnoreCase), null, null);

        var saida = new StringBuilder();
        // Estilos do <head> (seções exportadas como documento completo) continuam valendo.
        foreach (var estilo in doc.Head?.QuerySelectorAll("style") ?? Enumerable.Empty<IElement>())
            if (EstiloSeguro(estilo.TextContent)) saida.Append(estilo.OuterHtml);
        if (doc.Body is { } body)
        {
            Processar(body, escopo, ctx);
            saida.Append(body.InnerHtml);
        }
        return new(saida.ToString(), ctx.Avisos.ToList());
    }

    // ---------------- Percurso ----------------

    private static void Processar(INode no, Escopo e, Contexto ctx)
    {
        foreach (var filho in no.ChildNodes.ToArray())
        {
            if (filho is IElement el) ProcessarElemento(el, e, ctx);
            else if (filho is IText t) SubstituirTexto(t, e, ctx);
            else if (filho.NodeType == NodeType.Comment) no.RemoveChild(filho);
        }
    }

    private static void ProcessarElemento(IElement el, Escopo e, Contexto ctx)
    {
        var nome = el.LocalName;
        if (ElementosProibidos.Contains(nome)) { el.Remove(); return; }
        LimparAtributos(el);
        if (nome == "style") { if (!EstiloSeguro(el.TextContent)) el.Remove(); return; }

        if (el.GetAttribute("data-each") is { } fonte) { Repetir(el, fonte, e, ctx); return; }
        if (el.GetAttribute("data-if") is { } condicao)
        {
            el.RemoveAttribute("data-if");
            if (!Verdadeiro(condicao, e, ctx)) { el.Remove(); return; }
        }
        if (nome == "field") { SubstituirCampo(el, e, ctx); return; }
        Processar(el, e, ctx);
    }

    private static void Repetir(IElement el, string fonte, Escopo e, Contexto ctx)
    {
        var filtro = el.GetAttribute("data-filter");
        el.RemoveAttribute("data-each");
        el.RemoveAttribute("data-filter");
        var lista = Lista(fonte, e, ctx);
        if (lista is null)
        {
            ctx.Avisos.Add($"Lista desconhecida em data-each=\"{fonte}\" (use itens, blocos ou parcelas).");
            el.Remove();
            return;
        }
        var pai = el.Parent;
        var indice = 0;
        foreach (var (variavel, registro, itens) in lista)
        {
            var escopo = e.Com(variavel, registro, itens, indice + 1);
            if (!string.IsNullOrWhiteSpace(filtro) && !Verdadeiro(filtro, escopo, ctx)) continue;
            indice++;
            var copia = (IElement)el.Clone(true);
            pai?.InsertBefore(copia, el);
            ProcessarElemento(copia, escopo with { Indice = indice }, ctx);
        }
        el.Remove();
    }

    private static List<(string Variavel, RegistroDocumento Registro, List<RegistroDocumento>? Itens)>? Lista(string fonte, Escopo e, Contexto ctx)
    {
        var n = RegistroDocumento.Normalizar(fonte);
        if (n.StartsWith("proposta") && n.Length > "proposta".Length) n = n["proposta".Length..];
        switch (n)
        {
            case "itens" or "produtos" or "item" or "produto":
                var itens = e.ItensDoBloco ?? ctx.Dados.Itens;
                return itens.Select(i => ("item", i, (List<RegistroDocumento>?)null)).ToList();
            case "blocoitens" or "blocoprodutos" or "secaoitens":
                return (e.ItensDoBloco ?? []).Select(i => ("item", i, (List<RegistroDocumento>?)null)).ToList();
            case "blocos" or "secoes" or "grupos":
                return ctx.Dados.Blocos.Select(b => ("bloco", b.Dados, (List<RegistroDocumento>?)b.Itens)).ToList();
            case "parcelas" or "pagamentos":
                return ctx.Dados.Parcelas.Select(p => ("parcela", p, (List<RegistroDocumento>?)null)).ToList();
            default:
                return null;
        }
    }

    // ---------------- Condições ----------------

    private static bool Verdadeiro(string expressao, Escopo e, Contexto ctx)
    {
        var variaveis = new Dictionary<string, object?>();
        foreach (var (nome, r) in e.Objetos) variaveis[$"${nome}"] = r.ParaExpressao();
        variaveis["$indice"] = e.Indice;
        // Variáveis que não existem neste ponto (ex.: $item fora da repetição) valem objeto vazio, não erro.
        foreach (var nome in Raizes.Keys) variaveis.TryAdd($"${nome}", new Dictionary<string, object?>());
        var r2 = AvaliadorFormula.Avaliar(expressao, variaveis, ctx.Dados.Fuso);
        if (!r2.Sucesso)
        {
            ctx.Avisos.Add($"Condição com erro (\"{Encurtar(expressao)}\"): {r2.Erro}");
            return false;
        }
        return r2.Valor switch
        {
            null => false,
            bool b => b,
            string s => s.Length > 0,
            double d => d != 0 && !double.IsNaN(d),
            decimal m => m != 0,
            int i => i != 0,
            long l => l != 0,
            _ => true,
        };
    }

    // ---------------- Campos ----------------

    private static void SubstituirCampo(IElement el, Escopo e, Contexto ctx)
    {
        var formato = el.GetAttribute("format") ?? el.GetAttribute("data-format");
        var caminho = el.GetAttribute("path");
        if (string.IsNullOrWhiteSpace(caminho) && el.GetAttribute("key") is { } chave && chave.StartsWith('$')) caminho = chave;
        string[]? segmentos = !string.IsNullOrWhiteSpace(caminho) ? SegmentosDoCaminho(caminho) : SegmentosPloomes(el.TextContent);

        if (segmentos is null)
        {
            ctx.Avisos.Add($"Campo sem caminho: {Encurtar(el.OuterHtml)}");
            el.Remove();
            return;
        }
        var rotulo = "$" + string.Join('.', segmentos);
        if (!FormatadorDocumento.FormatoValido(formato)) ctx.Avisos.Add($"Formato desconhecido \"{formato}\" em {rotulo}.");
        var valor = Resolver(segmentos, e, ctx, rotulo);

        var nos = Nos(valor, formato, ctx);
        // Estilo aplicado ao campo no editor (cor, negrito...) continua valendo.
        if (el.GetAttribute("style") is { Length: > 0 } || el.GetAttribute("class") is { Length: > 0 })
        {
            var span = ctx.Doc.CreateElement("span");
            if (el.GetAttribute("style") is { Length: > 0 } st) span.SetAttribute("style", st);
            if (el.GetAttribute("class") is { Length: > 0 } cl) span.SetAttribute("class", cl);
            foreach (var n in nos) span.AppendChild(n);
            el.Replace(span);
        }
        else if (nos.Count == 0) el.Remove();
        else el.Replace([.. nos]);
    }

    /// <summary>"$item.Produto.Nome" → ["item", "Produto", "Nome"].</summary>
    private static string[]? SegmentosDoCaminho(string caminho)
    {
        var partes = caminho.Trim().TrimStart('$').Split('.', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return partes.Length >= 1 ? partes : null;
    }

    /// <summary>"[Produto da proposta / Produto.Nome]" → ["item", "produto", "Nome"].</summary>
    private static string[]? SegmentosPloomes(string texto)
    {
        var t = texto.Trim().Trim('[', ']').Trim();
        var ponto = t.LastIndexOf('.');
        if (ponto <= 0 || ponto == t.Length - 1) return null;
        var entidade = t[..ponto].Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var campo = t[(ponto + 1)..].Trim();
        var raiz = RaizPorApelido.GetValueOrDefault(RegistroDocumento.Normalizar(entidade[0]), RegistroDocumento.Normalizar(entidade[0]));
        return [raiz, .. entidade.Skip(1), campo];
    }

    /// <summary>Acha o valor pelo caminho; null (com aviso) quando não existe.</summary>
    private static ValorTipado? Resolver(string[] segmentos, Escopo e, Contexto ctx, string rotulo)
    {
        var raiz = RegistroDocumento.Normalizar(segmentos[0]);
        if (raiz == "hoje" && segmentos.Length == 1) return new ValorTipado(ctx.Dados.Hoje, TipoValor.Data);
        raiz = RaizPorApelido.GetValueOrDefault(raiz, raiz);
        var resto = segmentos.Skip(1).ToArray();
        // "$produto.X" dentro da repetição de itens = produto do item.
        if (raiz == "produto" && e.Objetos.ContainsKey("item")) { raiz = "item"; resto = ["produto", .. resto]; }
        if (!e.Objetos.TryGetValue(raiz, out var atual))
        {
            ctx.Avisos.Add(Raizes.ContainsKey(raiz)
                ? $"{rotulo} está fora de uma repetição de {raiz} (data-each)."
                : $"Campo não encontrado: {rotulo}.");
            return null;
        }
        if (resto.Length == 0) { ctx.Avisos.Add($"Campo incompleto: {rotulo}."); return null; }
        for (var i = 0; i < resto.Length; i++)
        {
            if (!atual.TentarObter(resto[i], out var v)) { ctx.Avisos.Add($"Campo não encontrado: {rotulo}."); return null; }
            if (i == resto.Length - 1) return v;
            if (v.Valor is not RegistroDocumento proximo) { ctx.Avisos.Add($"Campo não encontrado: {rotulo}."); return null; }
            atual = proximo;
        }
        return null;
    }

    /// <summary>Valor como nós: texto (quebras de linha viram &lt;br&gt;) ou HTML de campo rico, já limpo.</summary>
    private static List<INode> Nos(ValorTipado? v, string? formato, Contexto ctx)
    {
        if (v is null || v.Valor is null || v.Valor is RegistroDocumento) return [];
        if (v.Tipo == TipoValor.Html && formato is null && v.Valor is string html)
        {
            var corpo = new HtmlParser().ParseDocument($"<body>{html}</body>").Body!;
            LimparSemCampos(corpo, ctx);
            return corpo.ChildNodes.Select(n => ctx.Doc.Import(n, true)).ToList();
        }
        var texto = FormatadorDocumento.Formatar(v, formato, ctx.Dados.SimboloMoeda, ctx.Dados.Fuso, ctx.Dados.Regional);
        var linhas = texto.Replace("\r\n", "\n").Split('\n');
        var nos = new List<INode>();
        for (var i = 0; i < linhas.Length; i++)
        {
            if (i > 0) nos.Add(ctx.Doc.CreateElement("br"));
            if (linhas[i].Length > 0) nos.Add(ctx.Doc.CreateTextNode(linhas[i]));
        }
        return nos;
    }

    /// <summary>Limpeza de HTML vindo de campo rico: só tira o perigoso (não interpreta campos dentro dele).</summary>
    private static void LimparSemCampos(INode no, Contexto ctx)
    {
        foreach (var filho in no.ChildNodes.ToArray())
        {
            if (filho is not IElement el) continue;
            if (ElementosProibidos.Contains(el.LocalName) || el.LocalName == "style") { el.Remove(); continue; }
            LimparAtributos(el);
            foreach (var a in el.Attributes.Where(a => a.Name.StartsWith("data-")).Select(a => a.Name).ToList()) el.RemoveAttribute(a);
            LimparSemCampos(el, ctx);
        }
    }

    [GeneratedRegex(@"\$(\p{L}[\p{L}\p{N}_]*)")]
    private static partial Regex RegexRaizTexto();

    [GeneratedRegex(@"^\|([A-Za-z0-9]+)")]
    private static partial Regex RegexFormatoTexto();

    /// <summary>
    /// Campos escritos como texto ("$proposta.Data de validade|data"). O nome pode ter espaços: vale o maior trecho
    /// que for um campo conhecido.
    /// </summary>
    private static void SubstituirTexto(IText t, Escopo e, Contexto ctx)
    {
        var texto = t.Data;
        if (texto.IndexOf('$') < 0) return;
        var sb = new StringBuilder();
        var pos = 0;
        var mudou = false;
        foreach (Match m in RegexRaizTexto().Matches(texto))
        {
            if (m.Index < pos) continue;
            var nomeRaiz = RegistroDocumento.Normalizar(m.Groups[1].Value);
            var raiz = RaizPorApelido.GetValueOrDefault(nomeRaiz, nomeRaiz);
            var fim = m.Index + m.Length;
            ValorTipado? valor;
            if (raiz == "hoje")
            {
                valor = new ValorTipado(ctx.Dados.Hoje, TipoValor.Data);
            }
            else
            {
                if (!Raizes.ContainsKey(raiz) && raiz != "produto") continue; // "$5", "$algo": não é campo
                if (fim >= texto.Length || texto[fim] != '.') continue;
                var alvoRaiz = raiz == "produto" && e.Objetos.ContainsKey("item") ? "item" : raiz;
                var prefixo = raiz == "produto" && alvoRaiz == "item" ? "produto" : null;
                if (!e.Objetos.TryGetValue(alvoRaiz, out var registro))
                {
                    ctx.Avisos.Add($"${m.Groups[1].Value} está fora de uma repetição de {raiz} (data-each).");
                    var palavraFora = Regex.Match(texto[(fim + 1)..], @"^[\p{L}\p{N}_]*").Length;
                    sb.Append(texto, pos, m.Index - pos);
                    pos = fim + 1 + palavraFora;
                    mudou = true;
                    continue;
                }
                if (prefixo is not null)
                {
                    if (!registro.TentarObter(prefixo, out var pv) || pv.Valor is not RegistroDocumento rp) continue;
                    registro = rp;
                }
                var (v, consumido) = MaiorCampo(registro, texto, fim + 1);
                if (v is null)
                {
                    // Tira só o "$raiz.Palavra" para não vazar o marcador ao cliente.
                    var palavra = Regex.Match(texto[(fim + 1)..], @"^[\p{L}\p{N}_]*").Length;
                    ctx.Avisos.Add($"Campo não encontrado: ${m.Groups[1].Value}.{texto.Substring(fim + 1, palavra)}");
                    sb.Append(texto, pos, m.Index - pos);
                    pos = fim + 1 + palavra;
                    mudou = true;
                    continue;
                }
                valor = v;
                fim = fim + 1 + consumido;
            }
            string? formato = null;
            var fm = RegexFormatoTexto().Match(texto[fim..]);
            if (fm.Success && FormatadorDocumento.FormatoValido(fm.Groups[1].Value)) { formato = fm.Groups[1].Value; fim += fm.Length; }

            sb.Append(texto, pos, m.Index - pos);
            sb.Append(valor is null || valor.Valor is RegistroDocumento ? "" : FormatadorDocumento.Formatar(valor, formato, ctx.Dados.SimboloMoeda, ctx.Dados.Fuso, ctx.Dados.Regional));
            pos = fim;
            mudou = true;
        }
        if (!mudou) return;
        sb.Append(texto, pos, texto.Length - pos);
        t.Data = sb.ToString();
    }

    /// <summary>Maior trecho a partir de <paramref name="inicio"/> que é um campo (seguindo "." em objetos).</summary>
    private static (ValorTipado? Valor, int Consumido) MaiorCampo(RegistroDocumento registro, string texto, int inicio)
    {
        var limite = Math.Min(texto.Length, inicio + 80);
        // Fins possíveis: antes de cada caractere que não é letra/número, ou no fim do texto.
        var fins = new List<int>();
        for (var i = inicio + 1; i <= limite; i++)
            // O nome termina em letra ou número: pontuação depois dele ("Nome,", "Nome (") continua no texto.
            if ((i == texto.Length || !char.IsLetterOrDigit(texto[i])) && char.IsLetterOrDigit(texto[i - 1])) fins.Add(i);
        for (var k = fins.Count - 1; k >= 0; k--)
        {
            var fim = fins[k];
            var trecho = texto[inicio..fim];
            if (trecho.Contains('.')) continue;
            if (!registro.TentarObter(trecho, out var v) || RegistroDocumento.Normalizar(trecho).Length == 0) continue;
            if (v.Valor is RegistroDocumento sub)
            {
                if (fim < texto.Length && texto[fim] == '.')
                {
                    var (vs, cs) = MaiorCampo(sub, texto, fim + 1);
                    if (vs is not null) return (vs, fim + 1 + cs - inicio);
                }
                continue;
            }
            return (v, fim - inicio);
        }
        return (null, 0);
    }

    // ---------------- Segurança ----------------

    private static void LimparAtributos(IElement el)
    {
        foreach (var atributo in el.Attributes.ToList())
        {
            var nome = atributo.Name.ToLowerInvariant();
            var valor = atributo.Value ?? "";
            if (nome.StartsWith("on")) { el.RemoveAttribute(atributo.Name); continue; }
            if (AtributosUrl.Contains(nome) && UrlPerigosa(valor, nome)) { el.RemoveAttribute(atributo.Name); continue; }
            if (nome == "style" && !EstiloSeguro(valor)) el.RemoveAttribute(atributo.Name);
        }
    }

    private static bool UrlPerigosa(string valor, string atributo)
    {
        var v = new string(valor.Where(c => !char.IsWhiteSpace(c) && !char.IsControl(c)).ToArray()).ToLowerInvariant();
        if (v.StartsWith("javascript:") || v.StartsWith("vbscript:")) return true;
        // data: só para imagens (logo embutido); nunca em links.
        return v.StartsWith("data:") && !(atributo is "src" or "srcset" && v.StartsWith("data:image/") && !v.StartsWith("data:image/svg"));
    }

    private static bool EstiloSeguro(string css)
    {
        var c = css.ToLowerInvariant();
        return !c.Contains("expression(") && !c.Contains("javascript:") && !c.Contains("vbscript:") && !c.Contains("-moz-binding") && !c.Contains("behavior:");
    }

    private static string Encurtar(string s) => s.Length <= 80 ? s : s[..77] + "...";
}
