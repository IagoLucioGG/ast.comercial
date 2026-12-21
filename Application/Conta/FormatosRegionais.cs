using System.Globalization;

namespace AST.Comercial.Application.Conta;

/// <summary>Formato de números, moeda e datas de um idioma/região (usado nos documentos).</summary>
public sealed record FormatoRegional(string Idioma, CultureInfo Cultura, string Data, string DataHora)
{
    public static readonly FormatoRegional Padrao = FormatosRegionais.Formato("pt-BR");
}

public sealed record PaisConta(string Codigo, string Nome, string Ddi, string Mascara);

/// <summary>
/// Idioma/região da conta (pt-BR padrão, en-US e es) e países para a máscara e o DDI dos telefones.
/// Só formatação: os textos da interface continuam em português. Espelho no front: formatosRegionais.ts.
/// </summary>
public static class FormatosRegionais
{
    public const string IdiomaPadrao = "pt-BR";
    public const string PaisPadrao = "BR";

    public static readonly IReadOnlyList<string> Idiomas = ["pt-BR", "en-US", "es"];

    /// <summary>Máscara no padrão do sistema: 9 = dígito. Cobre o número nacional (sem o DDI).</summary>
    public static readonly IReadOnlyList<PaisConta> Paises =
    [
        new("BR", "Brasil", "55", "(99) 99999-9999"),
        new("PT", "Portugal", "351", "999 999 999"),
        new("US", "Estados Unidos", "1", "(999) 999-9999"),
        new("AR", "Argentina", "54", "(99) 9999-9999"),
        new("MX", "México", "52", "(99) 9999 9999"),
        new("ES", "Espanha", "34", "999 99 99 99"),
        new("CL", "Chile", "56", "9 9999 9999"),
        new("CO", "Colômbia", "57", "999 999 9999"),
        new("UY", "Uruguai", "598", "9999 9999"),
        new("PY", "Paraguai", "595", "(999) 999-999"),
        new("PE", "Peru", "51", "999 999 999"),
        new("GB", "Reino Unido", "44", "9999 999999"),
    ];

    public static string? NormalizarIdioma(string? idioma)
    {
        var v = (idioma ?? "").Trim();
        return Idiomas.FirstOrDefault(i => string.Equals(i, v, StringComparison.OrdinalIgnoreCase));
    }

    public static PaisConta? Pais(string? codigo)
    {
        var v = (codigo ?? "").Trim();
        return Paises.FirstOrDefault(p => string.Equals(p.Codigo, v, StringComparison.OrdinalIgnoreCase));
    }

    public static string DdiDe(string? pais) => (Pais(pais) ?? Pais(PaisPadrao)!).Ddi;

    public static FormatoRegional Formato(string? idioma)
    {
        var id = NormalizarIdioma(idioma) ?? IdiomaPadrao;
        return id switch
        {
            "en-US" => new(id, CultureInfo.GetCultureInfo("en-US"), "MM/dd/yyyy", "MM/dd/yyyy hh:mm tt"),
            "es" => new(id, CultureInfo.GetCultureInfo("es-ES"), "dd/MM/yyyy", "dd/MM/yyyy HH:mm"),
            _ => new(id, CultureInfo.GetCultureInfo("pt-BR"), "dd/MM/yyyy", "dd/MM/yyyy HH:mm"),
        };
    }
}
