using System.Globalization;

using AST.Comercial.Application.Conta;
namespace AST.Comercial.Application.Documentos;

/// <summary>
/// Formata valores do documento em pt-BR. Formatos aceitos no modelo (atributo <c>format</c> ou sufixo <c>|formato</c>):
/// moeda (c), data (d), datahora, numero (n0), decimal (n2), percentual (p), extenso, maiusculas, minusculas, simnao.
/// Sem formato, vale o tipo do campo (moeda para valores, data para datas...).
/// </summary>
public static class FormatadorDocumento
{
    private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
    /// <summary>Formato conhecido? (nome normalizado)</summary>
    public static bool FormatoValido(string? formato) => formato is null || Canonico(formato) is not null;

    private static string? Canonico(string formato) => RegistroDocumento.Normalizar(formato) switch
    {
        "" => "",
        "c" or "moeda" or "currency" or "dinheiro" => "moeda",
        "d" or "data" or "date" => "data",
        "dt" or "g" or "datahora" or "datetime" => "datahora",
        "n0" or "numero" or "inteiro" => "numero",
        "n" or "n2" or "decimal" => "decimal",
        "p" or "percentual" or "porcentagem" or "percent" => "percentual",
        "extenso" or "porextenso" => "extenso",
        "maiusculas" or "maiusculo" or "upper" => "maiusculas",
        "minusculas" or "minusculo" or "lower" => "minusculas",
        "simnao" or "booleano" => "simnao",
        _ => null,
    };

    public static string Formatar(ValorTipado v, string? formato, string simboloMoeda, TimeZoneInfo? fuso = null, FormatoRegional? regional = null)
    {
        if (v.Valor is null) return "";
        fuso ??= Infrastructure.Fusos.FusoHorarioEmpresa.Brasilia;
        var r = regional ?? FormatoRegional.Padrao;
        var c = r.Cultura;
        var f = formato is null ? "" : Canonico(formato) ?? "";
        switch (f)
        {
            case "maiusculas": return Formatar(v, null, simboloMoeda, fuso, r).ToUpper(c);
            case "minusculas": return Formatar(v, null, simboloMoeda, fuso, r).ToLower(c);
            case "moeda": return Numero(v.Valor) is { } m ? Moeda(m, simboloMoeda, c) : Texto(v.Valor, fuso, r);
            case "decimal": return Numero(v.Valor) is { } d ? d.ToString("N2", c) : Texto(v.Valor, fuso, r);
            case "numero": return Numero(v.Valor) is { } n ? Math.Round(n, 0, MidpointRounding.AwayFromZero).ToString("N0", c) : Texto(v.Valor, fuso, r);
            case "percentual": return Numero(v.Valor) is { } p ? $"{p.ToString("0.##", c)}%" : Texto(v.Valor, fuso, r);
            case "data": return Data(v.Valor, fuso) is { } dt ? dt.ToString(r.Data, c) : Texto(v.Valor, fuso, r);
            case "datahora": return Data(v.Valor, fuso) is { } dh ? dh.ToString(r.DataHora, c) : Texto(v.Valor, fuso, r);
            case "simnao": return v.Valor is bool b ? (b ? "Sim" : "Não") : Texto(v.Valor, fuso, r);
            case "extenso":
                if (Numero(v.Valor) is not { } e) return Texto(v.Valor, fuso, r);
                return v.Tipo == TipoValor.Moeda ? Extenso.Reais(e) : Extenso.Numero(e);
        }
        return v.Tipo switch
        {
            TipoValor.Moeda => Formatar(v, "moeda", simboloMoeda, fuso, r),
            TipoValor.Decimal => Numero(v.Valor) is { } d ? d.ToString("#,##0.##", c) : Texto(v.Valor, fuso, r),
            TipoValor.Numero => Formatar(v, "numero", simboloMoeda, fuso, r),
            TipoValor.Percentual => Formatar(v, "percentual", simboloMoeda, fuso, r),
            TipoValor.Data => Formatar(v, "data", simboloMoeda, fuso, r),
            TipoValor.DataHora => Formatar(v, "datahora", simboloMoeda, fuso, r),
            TipoValor.Booleano => Formatar(v, "simnao", simboloMoeda, fuso, r),
            _ => Texto(v.Valor, fuso, r),
        };
    }
    public static string Moeda(decimal valor, string simbolo, CultureInfo? cultura = null)
        => $"{(string.IsNullOrWhiteSpace(simbolo) ? "R$" : simbolo)} {valor.ToString("N2", cultura ?? Br)}";
    private static string Texto(object valor, TimeZoneInfo fuso, FormatoRegional r) => valor switch
    {
        bool b => b ? "Sim" : "Não",
        DateTime d => Data(d, fuso)!.Value.ToString(r.Data, r.Cultura),
        decimal m => m.ToString("#,##0.##", r.Cultura),
        double x => x.ToString("#,##0.##", r.Cultura),
        IFormattable fm => fm.ToString(null, r.Cultura),
        _ => valor.ToString() ?? "",
    };
    private static decimal? Numero(object valor) => valor switch
    {
        decimal m => m,
        double d when !double.IsNaN(d) && !double.IsInfinity(d) => (decimal)d,
        float f => (decimal)f,
        int i => i,
        long l => l,
        string s when decimal.TryParse(s, NumberStyles.Number, Br, out var x) => x,
        string s when decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var y) => y,
        _ => null,
    };

    /// <summary>Datas gravadas em UTC aparecem no fuso da conta.</summary>
    private static DateTime? Data(object valor, TimeZoneInfo fuso) => valor switch
    {
        DateTime d when d.Kind == DateTimeKind.Utc => TimeZoneInfo.ConvertTimeFromUtc(d, fuso),
        DateTime d => d,
        DateTimeOffset o => TimeZoneInfo.ConvertTime(o, fuso).DateTime,
        string s when DateTime.TryParse(s, Br, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var x) => TimeZoneInfo.ConvertTimeFromUtc(x, fuso),
        _ => null,
    };
}

/// <summary>Números e valores por extenso em português ("mil duzentos e trinta reais e cinquenta centavos").</summary>
public static class Extenso
{
    private static readonly string[] Unidades =
        ["zero", "um", "dois", "três", "quatro", "cinco", "seis", "sete", "oito", "nove", "dez", "onze", "doze", "treze",
         "quatorze", "quinze", "dezesseis", "dezessete", "dezoito", "dezenove"];
    private static readonly string[] Dezenas = ["", "", "vinte", "trinta", "quarenta", "cinquenta", "sessenta", "setenta", "oitenta", "noventa"];
    private static readonly string[] Centenas =
        ["", "cento", "duzentos", "trezentos", "quatrocentos", "quinhentos", "seiscentos", "setecentos", "oitocentos", "novecentos"];
    private static readonly (long Valor, string Singular, string Plural)[] Escalas =
        [(1_000_000_000_000, "trilhão", "trilhões"), (1_000_000_000, "bilhão", "bilhões"), (1_000_000, "milhão", "milhões"), (1_000, "mil", "mil")];

    public static string Reais(decimal valor)
    {
        var negativo = valor < 0;
        valor = Math.Round(Math.Abs(valor), 2, MidpointRounding.AwayFromZero);
        var inteiro = (long)Math.Floor(valor);
        var centavos = (int)((valor - inteiro) * 100);
        var partes = new List<string>();
        if (inteiro > 0)
        {
            // "um milhão de reais", "dois bilhões de reais": escala cheia leva "de".
            var de = inteiro >= 1_000_000 && inteiro % 1_000_000 == 0 ? " de" : "";
            partes.Add($"{Inteiro(inteiro)}{de} {(inteiro == 1 ? "real" : "reais")}");
        }
        if (centavos > 0) partes.Add($"{Inteiro(centavos)} {(centavos == 1 ? "centavo" : "centavos")}");
        if (partes.Count == 0) return "zero real";
        var texto = string.Join(" e ", partes);
        return negativo ? $"menos {texto}" : texto;
    }

    public static string Numero(decimal valor)
    {
        var inteiro = (long)Math.Round(Math.Abs(valor), 0, MidpointRounding.AwayFromZero);
        return (valor < 0 ? "menos " : "") + Inteiro(inteiro);
    }

    public static string Inteiro(long n)
    {
        if (n == 0) return Unidades[0];
        var grupos = new List<(int Valor, string Texto)>();
        var resto = n;
        foreach (var (escala, singular, plural) in Escalas)
        {
            var g = (int)(resto / escala);
            resto %= escala;
            if (g == 0) continue;
            var texto = escala == 1_000 && g == 1 ? "mil" : $"{Centena(g)} {(g == 1 ? singular : plural)}";
            grupos.Add((g, texto));
        }
        if (resto > 0) grupos.Add(((int)resto, Centena((int)resto)));

        // O último grupo liga com "e" quando é menor que cem ou centena redonda ("mil e quinhentos", "mil e vinte").
        var saida = grupos[0].Texto;
        for (var i = 1; i < grupos.Count; i++)
        {
            var (valor, texto) = grupos[i];
            var ultimo = i == grupos.Count - 1;
            saida += ultimo && (valor < 100 || valor % 100 == 0) ? $" e {texto}" : (ultimo ? $" {texto}" : $", {texto}");
        }
        return saida;
    }

    private static string Centena(int n)
    {
        if (n == 100) return "cem";
        var partes = new List<string>();
        if (n >= 100) partes.Add(Centenas[n / 100]);
        var r = n % 100;
        if (r > 0)
            partes.Add(r < 20 ? Unidades[r] : r % 10 == 0 ? Dezenas[r / 10] : $"{Dezenas[r / 10]} e {Unidades[r % 10]}");
        return string.Join(" e ", partes);
    }
}
