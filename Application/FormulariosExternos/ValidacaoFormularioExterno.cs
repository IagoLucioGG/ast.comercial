using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AST.Comercial.Application.Negocios;
using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Application.FormulariosExternos;

/// <summary>Campo do sistema (propriedade de Cliente, Contato ou Negócio) que o formulário externo pode pedir.</summary>
public sealed record CampoSistema(EntidadeAlvo Entidade, string Nome, string Rotulo, TipoCampo Tipo, int Max, string? Mascara = null)
{
    public string Chave => $"{Entidade}.{Nome}";
}

/// <summary>O que o formulário externo oferece e como valida cada tipo. Tudo aqui é executado no servidor.</summary>
public static partial class ValidacaoFormularioExterno
{
    public const int MaxTextoPadrao = 2000;
    public const int MaxTextoLongo = 5000;
    public const int MaxCampos = 60;

    public static readonly IReadOnlyList<CampoSistema> CamposSistema =
    [
        new(EntidadeAlvo.Cliente, "Nome", "Nome do cliente", TipoCampo.Texto, 200),
        new(EntidadeAlvo.Cliente, "RazaoSocial", "Razão social", TipoCampo.Texto, 300),
        new(EntidadeAlvo.Cliente, "Documento", "CNPJ", TipoCampo.Texto, 20),
        new(EntidadeAlvo.Cliente, "Email", "E-mail", TipoCampo.Email, 150),
        new(EntidadeAlvo.Cliente, "Telefone", "Telefone", TipoCampo.Telefone, 30),
        new(EntidadeAlvo.Cliente, "Site", "Site", TipoCampo.Texto, 300),
        new(EntidadeAlvo.Cliente, "Cep", "CEP", TipoCampo.Cep, 10, "99999-999"),
        new(EntidadeAlvo.Cliente, "Endereco", "Endereço", TipoCampo.Texto, 300),
        new(EntidadeAlvo.Cliente, "Bairro", "Bairro", TipoCampo.Texto, 100),
        new(EntidadeAlvo.Cliente, "Complemento", "Complemento", TipoCampo.Texto, 100),
        new(EntidadeAlvo.Cliente, "Cidade", "Cidade", TipoCampo.Texto, 100),
        new(EntidadeAlvo.Cliente, "Estado", "Estado (UF)", TipoCampo.Texto, 2),
        new(EntidadeAlvo.Cliente, "Observacoes", "Observações", TipoCampo.TextoLongo, MaxTextoPadrao),
        new(EntidadeAlvo.PessoaContato, "Nome", "Nome do contato", TipoCampo.Texto, 200),
        new(EntidadeAlvo.PessoaContato, "Email", "E-mail do contato", TipoCampo.Email, 150),
        new(EntidadeAlvo.PessoaContato, "Telefone", "Telefone do contato", TipoCampo.Telefone, 30),
        new(EntidadeAlvo.PessoaContato, "Cargo", "Cargo", TipoCampo.Texto, 100),
        new(EntidadeAlvo.PessoaContato, "Documento", "CPF", TipoCampo.Texto, 20),
        new(EntidadeAlvo.PessoaContato, "Observacoes", "Observações do contato", TipoCampo.TextoLongo, MaxTextoPadrao),
        new(EntidadeAlvo.Negocio, "Titulo", "Título do negócio", TipoCampo.Texto, 300),
        new(EntidadeAlvo.Negocio, "Valor", "Valor estimado", TipoCampo.Moeda, 0),
        new(EntidadeAlvo.Negocio, "PrevisaoFechamento", "Previsão de fechamento", TipoCampo.Data, 0),
    ];

    public static readonly EntidadeAlvo[] Entidades = [EntidadeAlvo.Cliente, EntidadeAlvo.PessoaContato, EntidadeAlvo.Negocio];

    /// <summary>Tipos de campo personalizado que o formulário externo sabe pedir e gravar. Os demais não são oferecidos.</summary>
    public static readonly HashSet<TipoCampo> TiposSuportados =
    [
        TipoCampo.Texto, TipoCampo.TextoLongo, TipoCampo.Numero, TipoCampo.Decimal, TipoCampo.Moeda, TipoCampo.Data,
        TipoCampo.DataHora, TipoCampo.Booleano, TipoCampo.Lista, TipoCampo.MultiLista, TipoCampo.Email, TipoCampo.Telefone,
        TipoCampo.Cpf, TipoCampo.Cnpj, TipoCampo.Cep, TipoCampo.Percentagem, TipoCampo.Endereco,
    ];

    public static CampoSistema? ObterSistema(string chave)
        => CamposSistema.FirstOrDefault(c => string.Equals(c.Chave, chave, StringComparison.Ordinal));

    /// <summary>Id do campo personalizado de uma chave "Campo.123".</summary>
    public static long? IdCampoPersonalizado(string chave)
        => chave.StartsWith("Campo.", StringComparison.Ordinal) && long.TryParse(chave.AsSpan(6), NumberStyles.None, CultureInfo.InvariantCulture, out var id) ? id : null;

    /// <summary>Campo personalizado que o formulário pode usar (ativo, comum, sem fórmula e sem restrição por pessoa).</summary>
    public static bool Oferecivel(Campo c)
        => c.Ativo && !c.Nativo && Entidades.Contains(c.EntidadeAlvo) && TiposSuportados.Contains(c.Tipo)
           && string.IsNullOrWhiteSpace(c.Formula)
           && c.VisivelParaUsuarios.Count + c.VisivelParaEquipes.Count + c.VisivelParaPerfis.Count == 0
           && c.EditavelPorUsuarios.Count + c.EditavelPorEquipes.Count + c.EditavelPorPerfis.Count == 0;

    // ------------------------------------------------------------------ texto

    [GeneratedRegex(@"<\s*/?\s*[a-zA-Z!?]")]
    private static partial Regex HtmlRegex();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailRegex();

    [GeneratedRegex(@"^[0-9 ()+\-.]+$")]
    private static partial Regex TelefoneRegex();

    /// <summary>Texto do JSON (texto ou número). Objeto, lista e booleano não valem como texto.</summary>
    public static bool TentarTexto(JsonElement v, out string? texto)
    {
        texto = null;
        switch (v.ValueKind)
        {
            case JsonValueKind.Undefined or JsonValueKind.Null: return true;
            case JsonValueKind.String: texto = v.GetString(); return true;
            case JsonValueKind.Number: texto = v.GetRawText(); return true;
            default: return false;
        }
    }

    /// <summary>Tira caracteres de controle e espaços das pontas. Sem multilinha, quebras viram espaço.</summary>
    public static string Limpar(string texto, bool multilinha)
    {
        var sb = new StringBuilder(texto.Length);
        foreach (var c in texto.Normalize(NormalizationForm.FormC))
        {
            if (c is '\n' or '\r' or '\t') sb.Append(multilinha && c != '\t' ? c : ' ');
            else if (!char.IsControl(c)) sb.Append(c);
        }
        var limpo = sb.ToString().Trim();
        return multilinha ? limpo.Replace("\r\n", "\n").Replace('\r', '\n') : limpo;
    }

    /// <summary>Erro se o texto traz marcação HTML (a tela pública só aceita texto simples).</summary>
    public static string? ErroHtml(string rotulo, string texto)
        => HtmlRegex().IsMatch(texto) ? $"O campo \"{rotulo}\" não aceita HTML." : null;

    public static string? ErroFormato(TipoCampo tipo, string rotulo, string texto)
    {
        switch (tipo)
        {
            case TipoCampo.Email:
                if (texto.Length > 150 || !EmailRegex().IsMatch(texto)) return $"Informe um e-mail válido em \"{rotulo}\".";
                break;
            case TipoCampo.Telefone:
                if (!TelefoneRegex().IsMatch(texto) || DocumentoFiscal.Digitos(texto).Length is < 8 or > 15)
                    return $"Informe um telefone válido em \"{rotulo}\".";
                break;
            case TipoCampo.Cpf:
                if (DocumentoFiscal.Digitos(texto).Length != 11 || !DocumentoFiscal.Valido(texto)) return $"Informe um CPF válido em \"{rotulo}\".";
                break;
            case TipoCampo.Cnpj:
                if (DocumentoFiscal.Digitos(texto).Length != 14 || !DocumentoFiscal.Valido(texto)) return $"Informe um CNPJ válido em \"{rotulo}\".";
                break;
            case TipoCampo.Cep:
                if (DocumentoFiscal.Digitos(texto).Length != 8) return $"Informe um CEP válido em \"{rotulo}\".";
                break;
        }
        return null;
    }

    /// <summary>
    /// Valida e normaliza o valor de um campo do sistema. Devolve o valor pronto para gravar (texto, decimal ou data)
    /// ou nulo quando vazio; <paramref name="erro"/> traz a mensagem para o visitante.
    /// </summary>
    public static object? ValidarSistema(CampoSistema campo, string rotulo, JsonElement valor, out string? erro)
    {
        erro = null;
        if (campo.Tipo is TipoCampo.Moeda)
        {
            if (!TentarTexto(valor, out var t)) { erro = $"Informe um valor válido em \"{rotulo}\"."; return null; }
            t = t?.Trim();
            if (string.IsNullOrEmpty(t)) return null;
            if (!TentarDecimal(t, out var d) || d < 0 || d > 9_999_999_999_999m) { erro = $"Informe um valor válido em \"{rotulo}\"."; return null; }
            return Math.Round(d, 2);
        }
        if (campo.Tipo is TipoCampo.Data)
        {
            if (!TentarTexto(valor, out var t)) { erro = $"Informe uma data válida em \"{rotulo}\"."; return null; }
            t = t?.Trim();
            if (string.IsNullOrEmpty(t)) return null;
            if (t.Length > 10 || !DateTime.TryParseExact(t, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt) || dt.Year is < 1900 or > 2200)
            { erro = $"Informe uma data válida em \"{rotulo}\"."; return null; }
            return DateTime.SpecifyKind(dt, DateTimeKind.Utc);
        }

        if (!TentarTexto(valor, out var texto)) { erro = $"Valor inválido em \"{rotulo}\"."; return null; }
        if (texto is null) return null;
        var multilinha = campo.Tipo == TipoCampo.TextoLongo;
        texto = Limpar(texto, multilinha);
        if (texto.Length == 0) return null;
        if (texto.Length > Math.Max(campo.Max, 40)) { erro = $"O campo \"{rotulo}\" aceita até {Math.Max(campo.Max, 40)} caracteres."; return null; }
        if ((erro = ErroHtml(rotulo, texto)) is not null) return null;

        switch (campo.Nome)
        {
            case "Documento" when campo.Entidade == EntidadeAlvo.Cliente:
                if (!DocumentoFiscal.Valido(texto)) { erro = $"Informe um CNPJ ou CPF válido em \"{rotulo}\"."; return null; }
                return DocumentoFiscal.Mascarar(texto);
            case "Documento":
                if (DocumentoFiscal.Digitos(texto).Length != 11 || !DocumentoFiscal.Valido(texto)) { erro = $"Informe um CPF válido em \"{rotulo}\"."; return null; }
                return DocumentoFiscal.Mascarar(texto);
            case "Cep":
            {
                var d = DocumentoFiscal.Digitos(texto);
                if (d.Length != 8) { erro = $"Informe um CEP válido em \"{rotulo}\"."; return null; }
                return $"{d[..5]}-{d[5..]}";
            }
            case "Estado":
                if (texto.Length != 2 || !texto.All(char.IsLetter)) { erro = $"Informe a sigla do estado (2 letras) em \"{rotulo}\"."; return null; }
                return texto.ToUpperInvariant();
            case "Site":
            {
                var url = texto.Contains("://") ? texto : "https://" + texto;
                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || !uri.Host.Contains('.'))
                { erro = $"Informe um endereço de site válido em \"{rotulo}\"."; return null; }
                if (url.Length > campo.Max) { erro = $"O campo \"{rotulo}\" aceita até {campo.Max} caracteres."; return null; }
                return url;
            }
        }
        if ((erro = ErroFormato(campo.Tipo, rotulo, texto)) is not null) return null;
        if (campo.Max > 0 && texto.Length > campo.Max) { erro = $"O campo \"{rotulo}\" aceita até {campo.Max} caracteres."; return null; }
        return texto;
    }

    public static bool TentarDecimal(string texto, out decimal valor)
    {
        // "1.234,56" (pt-BR) ou "1234.56"
        var t = texto.Trim();
        if (t.Contains(',')) t = t.Replace(".", "").Replace(',', '.');
        return decimal.TryParse(t, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out valor);
    }
}
