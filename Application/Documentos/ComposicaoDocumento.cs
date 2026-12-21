using System.Net;
using System.Text;

namespace AST.Comercial.Application.Documentos;

/// <summary>Margens em milímetros e quebra de página entre seções (vale na impressão e no PDF).</summary>
public sealed record LayoutDocumento(
    int MargemSuperior = 15, int MargemInferior = 15, int MargemLateral = 15, bool QuebraEntreSecoes = true,
    int AlturaCabecalho = 20, int AlturaRodape = 15, bool NumerarPaginas = true)
{
    public static int Limitar(int? mm, int padrao) => Math.Clamp(mm ?? padrao, 0, 60);
}

/// <summary>
/// Monta a página do documento: cabeçalho, seções e rodapé, em A4 com as margens do modelo.
/// O HTML de cada parte já vem do <see cref="MotorDocumento"/> (limpo); aqui só entra o invólucro fixo.
/// </summary>
public static class ComposicaoDocumento
{
    public const string ClasseSecao = "doc-secao";

    /// <summary>Envolve o HTML de uma seção do modelo.</summary>
    public static string Secao(string nome, string html)
        => $"<section class=\"{ClasseSecao}\" data-secao=\"{WebUtility.HtmlEncode(nome)}\">{html}</section>";

    public static string Montar(string? cabecalho, string? corpo, string? rodape, LayoutDocumento layout, string? titulo)
    {
        var (sup, inf, lat) = (layout.MargemSuperior, layout.MargemInferior, layout.MargemLateral);
        var quebra = layout.QuebraEntreSecoes
            ? $".{ClasseSecao} + .{ClasseSecao} {{ break-before: page; page-break-before: always; }}"
            : "";
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\">");
        sb.Append($"<title>{WebUtility.HtmlEncode(titulo ?? "Documento")}</title><style>");
        sb.Append($"@page {{ size: A4; margin: {sup}mm {lat}mm {inf}mm {lat}mm; }}");
        sb.Append("html { background: #f1f3f5; } body { margin: 0; font-family: Arial, Helvetica, sans-serif; color: #1f2933; font-size: 14px; line-height: 1.45; }");
        sb.Append($".doc-pagina {{ box-sizing: border-box; max-width: 210mm; margin: 0 auto; padding: {sup}mm {lat}mm {inf}mm; background: #fff; }}");
        sb.Append(".doc-cabecalho { margin-bottom: 12px; } .doc-rodape { margin-top: 16px; } .doc-pagina img { max-width: 100%; }");
        sb.Append(".doc-pagina table { border-collapse: collapse; }");
        sb.Append(quebra);
        sb.Append($"@media screen {{ .{ClasseSecao} + .{ClasseSecao} {{ border-top: 1px dashed #c3c9d0; margin-top: 24px; padding-top: 24px; }} }}");
        sb.Append($"@media print {{ html {{ background: none; }} .doc-pagina {{ max-width: none; padding: 0; }} }}");
        // Celular: margens menores e tabelas largas rolam de lado em vez de estourar a página (o PDF usa print e não muda).
        sb.Append("@media screen and (max-width: 640px) { .doc-pagina { padding: 16px; } .doc-pagina h1 { font-size: 1.5em; }"
            + " .doc-corpo table { display: block; max-width: 100%; overflow-x: auto; } }");
        sb.Append("</style></head><body><div class=\"doc-pagina\">");
        if (!string.IsNullOrWhiteSpace(cabecalho)) sb.Append("<header class=\"doc-cabecalho\">").Append(cabecalho).Append("</header>");
        sb.Append("<main class=\"doc-corpo\">").Append(corpo).Append("</main>");
        if (!string.IsNullOrWhiteSpace(rodape)) sb.Append("<footer class=\"doc-rodape\">").Append(rodape).Append("</footer>");
        sb.Append("</div></body></html>");
        return sb.ToString();
    }
}
