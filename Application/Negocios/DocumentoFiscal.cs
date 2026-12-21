namespace AST.Comercial.Application.Negocios;

/// <summary>Validação de CPF e CNPJ pelos dígitos verificadores (aceita pontuação).</summary>
public static class DocumentoFiscal
{
    public static string Digitos(string? texto)
        => string.IsNullOrWhiteSpace(texto) ? string.Empty : new string(texto.Where(char.IsDigit).ToArray());

    /// <summary>CNPJ 00.000.000/0000-00 ou CPF 000.000.000-00 a partir dos dígitos; null se o tamanho não bater.</summary>
    public static string? Mascarar(string? documento)
    {
        var d = Digitos(documento);
        return d.Length switch
        {
            14 => $"{d[..2]}.{d[2..5]}.{d[5..8]}/{d[8..12]}-{d[12..]}",
            11 => $"{d[..3]}.{d[3..6]}.{d[6..9]}-{d[9..]}",
            _ => null
        };
    }

    /// <summary>
    /// Formas em que o mesmo documento pode estar gravado (como digitado, só dígitos, com máscara).
    /// Permite achar duplicados com uma consulta indexada em vez de normalizar a tabela inteira. Vazio se não for CPF/CNPJ.
    /// </summary>
    public static IReadOnlyList<string> Variantes(string? documento)
    {
        var mascara = Mascarar(documento);
        if (mascara is null) return [];
        return new[] { documento!.Trim(), Digitos(documento), mascara }.Distinct().ToList();
    }

    public static bool Valido(string? documento)
    {
        var d = Digitos(documento);
        if (d.Length == 11) return CpfValido(d);
        if (d.Length == 14) return CnpjValido(d);
        return false;
    }

    private static bool CpfValido(string d)
    {
        if (d.Distinct().Count() == 1) return false;
        return DigitoCpf(d, 9) == d[9] - '0' && DigitoCpf(d, 10) == d[10] - '0';
    }

    private static int DigitoCpf(string d, int tamanho)
    {
        var soma = 0;
        for (var i = 0; i < tamanho; i++) soma += (d[i] - '0') * (tamanho + 1 - i);
        var resto = soma * 10 % 11;
        return resto == 10 ? 0 : resto;
    }

    private static bool CnpjValido(string d)
    {
        if (d.Distinct().Count() == 1) return false;
        return DigitoCnpj(d, 12) == d[12] - '0' && DigitoCnpj(d, 13) == d[13] - '0';
    }

    private static int DigitoCnpj(string d, int tamanho)
    {
        var pesos = tamanho == 12 ? new[] { 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2 } : new[] { 6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2 };
        var soma = 0;
        for (var i = 0; i < tamanho; i++) soma += (d[i] - '0') * pesos[i];
        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }
}
