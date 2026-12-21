using System.Globalization;

namespace AST.Comercial.Application.Conta;

/// <summary>
/// Cores da marca da empresa: validação (#RGB ou #RRGGBB), contraste (WCAG) e variações.
/// A cor principal é a do menu lateral e do cabeçalho dos e-mails; a de destaque é a dos botões, links e itens ativos.
/// Mesmo cálculo do front (marca.ts).
/// </summary>
public static class CoresMarca
{
    public const double ContrasteMinimoTexto = 4.5;

    /// <summary>Devolve a cor como #rrggbb minúsculo; null se não for uma cor hexadecimal válida.</summary>
    public static string? Normalizar(string? cor)
    {
        var v = (cor ?? "").Trim();
        if (v.StartsWith('#')) v = v[1..];
        if (v.Length == 3) v = string.Concat(v.Select(c => new string(c, 2)));
        if (v.Length != 6 || !v.All(Uri.IsHexDigit)) return null;
        return "#" + v.ToLowerInvariant();
    }

    public static (int R, int G, int B) Rgb(string hex)
        => (int.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber), int.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber), int.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber));

    private static string Hex(double r, double g, double b)
        => $"#{Math.Clamp((int)Math.Round(r), 0, 255):x2}{Math.Clamp((int)Math.Round(g), 0, 255):x2}{Math.Clamp((int)Math.Round(b), 0, 255):x2}";

    public static double Luminancia(string hex)
    {
        var (r, g, b) = Rgb(hex);
        static double Canal(int c)
        {
            var s = c / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Canal(r) + 0.7152 * Canal(g) + 0.0722 * Canal(b);
    }

    /// <summary>Razão de contraste WCAG entre duas cores (1 a 21).</summary>
    public static double Contraste(string a, string b)
    {
        var la = Luminancia(a);
        var lb = Luminancia(b);
        var (maior, menor) = la >= lb ? (la, lb) : (lb, la);
        return (maior + 0.05) / (menor + 0.05);
    }

    /// <summary>Texto (branco ou grafite) que fica mais legível sobre a cor.</summary>
    public static string CorTexto(string fundo)
        => Contraste(fundo, "#ffffff") >= Contraste(fundo, "#111827") ? "#ffffff" : "#111827";

    /// <summary>Mistura a cor com branco (fracao 0..1 de branco): gera as variações claras.</summary>
    public static string Clarear(string hex, double fracao)
    {
        var (r, g, b) = Rgb(hex);
        return Hex(r + (255 - r) * fracao, g + (255 - g) * fracao, b + (255 - b) * fracao);
    }

    /// <summary>Mistura a cor com preto (fracao 0..1 de preto).</summary>
    public static string Escurecer(string hex, double fracao)
    {
        var (r, g, b) = Rgb(hex);
        return Hex(r * (1 - fracao), g * (1 - fracao), b * (1 - fracao));
    }

    /// <summary>Avisos de legibilidade (não impedem salvar).</summary>
    public static List<string> Avisos(string? principal, string? destaque)
    {
        var avisos = new List<string>();
        if (Normalizar(destaque) is { } d)
        {
            var c = Contraste(d, "#ffffff");
            if (c < ContrasteMinimoTexto)
                avisos.Add($"A cor de destaque tem contraste {c.ToString("0.0", CultureInfo.GetCultureInfo("pt-BR"))}:1 com o fundo branco. Links e textos coloridos podem ficar ilegíveis (o mínimo recomendado é 4,5:1). Use um tom mais escuro.");
        }
        if (Normalizar(principal) is { } p && Normalizar(destaque) is { } d2)
        {
            var c = Contraste(p, d2);
            if (c < 1.5)
                avisos.Add("A cor principal e a de destaque são muito parecidas. O item ativo do menu quase não se distingue do fundo.");
        }
        return avisos;
    }
}
