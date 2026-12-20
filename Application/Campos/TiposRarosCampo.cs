using System.Globalization;
using System.Text.RegularExpressions;
using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Application.Campos;

/// <summary>
/// Campo Duração: horas e minutos guardados como minutos inteiros (soma direto em metas e relatórios).
/// Aceita número (minutos) ou texto: "90", "1:30", "1h30", "1h 30min", "45min", "2h".
/// </summary>
public static partial class DuracaoCampo
{
    /// <summary>Teto: 99.999 horas.</summary>
    public const int MaximoMinutos = 99_999 * 60 + 59;

    [GeneratedRegex(@"^\s*(?:(\d+)\s*(?::|h|hs|hr|hrs|horas?)\s*(?:(\d{1,2})\s*(?:m|min|mins|minutos?)?)?|(\d+)\s*(?:m|min|mins|minutos?))\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Padrao();

    /// <summary>Minutos do valor informado; null quando não é uma duração válida (negativa, com minutos acima de 59 ou grande demais).</summary>
    public static int? Ler(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var t = texto.Trim();
        if (int.TryParse(t, NumberStyles.None, CultureInfo.InvariantCulture, out var puro)) return puro <= MaximoMinutos ? puro : null;
        var m = Padrao().Match(t);
        if (!m.Success) return null;
        long total;
        if (m.Groups[3].Success) total = long.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        else
        {
            var horas = long.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
            var minutos = m.Groups[2].Success ? long.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
            if (minutos > 59) return null;
            total = horas * 60 + minutos;
        }
        return total <= MaximoMinutos ? (int)total : null;
    }

    /// <summary>"1h30", "2h", "45min", "0min".</summary>
    public static string Formatar(int minutos)
    {
        var h = minutos / 60;
        var m = minutos % 60;
        return h == 0 ? $"{m}min" : m == 0 ? $"{h}h" : $"{h}h{m:00}";
    }
}

/// <summary>Campo Cor: <c>#RRGGBB</c> em maiúsculas (aceita <c>#RGB</c>, que vira <c>#RRGGBB</c>).</summary>
public static partial class CorCampo
{
    [GeneratedRegex(@"^#(?:[0-9A-Fa-f]{3}|[0-9A-Fa-f]{6})$")]
    private static partial Regex Padrao();

    public static string? Normalizar(string? texto)
    {
        var t = texto?.Trim();
        if (t is null || !Padrao().IsMatch(t)) return null;
        var hex = t[1..].ToUpperInvariant();
        if (hex.Length == 3) hex = string.Concat(hex.Select(c => $"{c}{c}"));
        return "#" + hex;
    }
}

/// <summary>
/// Campo Data relativa: "somar N dias/semanas/meses à criação do registro ou a outro campo de data".
/// O campo guarda só a configuração; a conta é uma fórmula gerada (<see cref="Campo.Formula"/>) que o recalculador de fórmulas
/// já executa ao salvar o registro e ao mudar a configuração. Assim a data relativa também aparece em fórmulas, relatórios e documentos
/// como qualquer campo calculado, sem um segundo mecanismo de cálculo.
/// </summary>
public static class DataRelativaCampo
{
    public const string BaseCriacao = "criacao";
    public static readonly string[] Unidades = ["dias", "semanas", "meses"];

    /// <summary>
    /// Fórmula equivalente à configuração (a base já deve estar validada: <c>criacao</c> ou apelido de campo).
    /// Campo Data guarda meia-noite UTC do dia; <c>diaCivil</c> volta ao mesmo dia no fuso da conta antes de somar.
    /// </summary>
    public static string GerarFormula(string baseData, bool baseEhData, int quantidade, string unidade)
    {
        var origem = baseData == BaseCriacao ? "$registro.CriadoEm" : baseEhData ? $"diaCivil($campos.{baseData})" : $"$campos.{baseData}";
        var n = quantidade.ToString(CultureInfo.InvariantCulture);
        return unidade switch
        {
            "semanas" => $"adicionarDias({origem}, {(quantidade * 7).ToString(CultureInfo.InvariantCulture)})",
            "meses" => $"adicionarMeses({origem}, {n})",
            _ => $"adicionarDias({origem}, {n})",
        };
    }
    /// <summary>Apelidos aceitos como base: letras, números e sublinhado (o apelido é o nome na fórmula).</summary>
    public static bool ApelidoValido(string? apelido) => !string.IsNullOrEmpty(apelido) && apelido.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
}
