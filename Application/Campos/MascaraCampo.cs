namespace AST.Comercial.Application.Campos;

/// <summary>
/// Máscara de preenchimento de um campo de texto. <c>9</c> (ou <c>#</c>) = dígito, <c>A</c> = letra,
/// <c>*</c> = qualquer caractere; qualquer outro caractere é literal. Mesma regra do formulário (mascaraCampo.ts).
/// </summary>
public static class MascaraCampo
{
    private static bool EhPosicao(char m) => m is '9' or '#' or 'A' or '*';

    private static bool Cabe(char m, char c) => m switch
    {
        '9' or '#' => c is >= '0' and <= '9',
        'A' => char.IsLetter(c),
        _ => !char.IsControl(c),
    };

    /// <summary>O valor tem o mesmo tamanho da máscara e cada caractere cabe na sua posição (literais iguais).</summary>
    public static bool Confere(string mascara, string valor)
    {
        if (valor.Length != mascara.Length) return false;
        for (var i = 0; i < mascara.Length; i++)
            if (EhPosicao(mascara[i]) ? !Cabe(mascara[i], valor[i]) : mascara[i] != valor[i]) return false;
        return true;
    }

    /// <summary>Exemplo para a mensagem de erro: 9 vira "0", A vira "A", * vira "X". Ex.: AAA-9999 → AAA-0000.</summary>
    public static string Exemplo(string mascara)
        => string.Concat(mascara.Select(m => m is '9' or '#' ? '0' : m is 'A' ? 'A' : m == '*' ? 'X' : m));

    /// <summary>Lança RegraNegocioException se o valor não bater com a máscara do campo (sem máscara, aceita).</summary>
    public static void Validar(Domain.Entidades.Campo campo, string valor)
    {
        if (string.IsNullOrWhiteSpace(campo.Mascara) || campo.Tipo != Domain.Entidades.TipoCampo.Texto) return;
        if (!Confere(campo.Mascara.Trim(), valor))
            throw new RegraNegocioException($"O campo \"{campo.Nome}\" deve seguir o formato {campo.Mascara.Trim()} (ex.: {Exemplo(campo.Mascara.Trim())}).");
    }
}
