using System.Net;
using System.Text.RegularExpressions;

namespace AST.Comercial.Application.Documentos;

/// <summary>
/// Mensagens curtas com variáveis do registro (e-mail das automações, aviso das regras de aprovação).
/// Reaproveita a substituição do <see cref="MotorDocumento"/> ($cliente.Nome, $negocio.Valor|moeda...): os valores entram
/// sempre como texto, então nada do que vem do registro vira HTML. Variável sem valor fica vazia.
/// </summary>
public static partial class ModeloMensagem
{
    /// <summary>Texto simples (assunto, aviso na tela): sem HTML e numa linha só.</summary>
    public static string Texto(string? modelo, DadosDocumento dados)
    {
        if (string.IsNullOrWhiteSpace(modelo)) return "";
        var resultado = MotorDocumento.Renderizar(WebUtility.HtmlEncode(modelo), dados);
        var texto = WebUtility.HtmlDecode(resultado.Html.Replace("<br>", " "));
        return Espacos().Replace(texto, " ").Trim();
    }

    /// <summary>
    /// Corpo do e-mail. Sem tags, o modelo é texto (quebras de linha viram &lt;br&gt;); com tags, é HTML simples
    /// e o motor remove o que for perigoso (script, eventos, links javascript:). Devolve o HTML e a versão em texto.
    /// </summary>
    public static (string Html, string Texto) Corpo(string? modelo, DadosDocumento dados)
    {
        var origem = modelo ?? "";
        var ehHtml = TemTags().IsMatch(origem);
        var html = ehHtml ? origem : WebUtility.HtmlEncode(origem).Replace("\r\n", "\n").Replace("\n", "<br>");
        var renderizado = MotorDocumento.Renderizar(html, dados).Html;
        return ($"<div style=\"font-family:Arial,Helvetica,sans-serif;font-size:14px;color:#222;line-height:1.5\">{renderizado}</div>", ParaTexto(renderizado));
    }

    /// <summary>Versão em texto de um trecho de HTML (parágrafos e quebras viram linhas).</summary>
    public static string ParaTexto(string html)
    {
        var s = Quebras().Replace(html, "\n");
        s = Tags().Replace(s, "");
        s = WebUtility.HtmlDecode(s);
        return Linhas().Replace(s.Replace("\r", ""), "\n\n").Trim();
    }

    [GeneratedRegex(@"<\s*/?\s*[a-zA-Z!]")]
    private static partial Regex TemTags();

    [GeneratedRegex(@"<\s*br\s*/?>|</\s*(p|div|li|tr|h[1-6])\s*>", RegexOptions.IgnoreCase)]
    private static partial Regex Quebras();

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex Linhas();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Espacos();
}
