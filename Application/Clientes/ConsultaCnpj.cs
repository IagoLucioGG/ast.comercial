using System.Text.Json;
using System.Text.Json.Serialization;

namespace AST.Comercial.Application.Clientes;

/// <summary>Dados da Receita que o cadastro de cliente usa para pré-preencher o formulário (JSON em PascalCase).</summary>
public sealed record DadosCnpjDto(
    [property: JsonPropertyName("RazaoSocial")] string? RazaoSocial,
    [property: JsonPropertyName("NomeFantasia")] string? NomeFantasia,
    [property: JsonPropertyName("Email")] string? Email,
    [property: JsonPropertyName("Telefone")] string? Telefone,
    [property: JsonPropertyName("Cep")] string? Cep,
    [property: JsonPropertyName("Endereco")] string? Endereco,
    [property: JsonPropertyName("Cidade")] string? Cidade,
    [property: JsonPropertyName("Estado")] string? Estado,
    [property: JsonPropertyName("Situacao")] string? Situacao);

/// <summary>Falha ao consultar o serviço externo (indisponível, lento ou resposta inválida).</summary>
public sealed class ConsultaCnpjIndisponivelException(string mensagem, Exception? inner = null) : Exception(mensagem, inner);

/// <summary>Consulta de CNPJ numa fonte pública. Devolve null quando o CNPJ não existe.</summary>
public interface ICnpjConsulta
{
    Task<DadosCnpjDto?> ConsultarAsync(string cnpjSomenteDigitos, CancellationToken ct = default);
}

/// <summary>Validação do CNPJ e leitura da resposta da BrasilAPI. Funções puras, testáveis sem rede.</summary>
public static class CnpjUtil
{
    /// <summary>Remove tudo que não é dígito.</summary>
    public static string SomenteDigitos(string? texto)
        => new((texto ?? "").Where(char.IsAsciiDigit).ToArray());

    /// <summary>14 dígitos, não todos iguais, com os dois dígitos verificadores corretos.</summary>
    public static bool EhValido(string? texto)
    {
        var d = SomenteDigitos(texto);
        if (d.Length != 14 || d.Distinct().Count() == 1) return false;
        int[] p1 = [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
        int[] p2 = [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
        return Digito(d, p1) == d[12] - '0' && Digito(d, p2) == d[13] - '0';
    }

    private static int Digito(string d, int[] pesos)
    {
        var soma = 0;
        for (var i = 0; i < pesos.Length; i++) soma += (d[i] - '0') * pesos[i];
        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }

    /// <summary>"1133334444" → "(11) 3333-4444"; "11999998888" → "(11) 99999-8888". Fora disso devolve só os dígitos.</summary>
    public static string? FormatarTelefone(string? bruto)
    {
        var d = SomenteDigitos(bruto);
        if (d.Length == 0) return null;
        return d.Length switch
        {
            10 => $"({d[..2]}) {d[2..6]}-{d[6..]}",
            11 => $"({d[..2]}) {d[2..7]}-{d[7..]}",
            _ => d
        };
    }

    /// <summary>Converte o JSON da BrasilAPI (snake_case) no DTO. Lança JsonException se não for um objeto JSON.</summary>
    public static DadosCnpjDto MapearBrasilApi(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var r = doc.RootElement;
        if (r.ValueKind != JsonValueKind.Object) throw new JsonException("Resposta inesperada.");

        string? Txt(string nome)
        {
            if (!r.TryGetProperty(nome, out var v) || v.ValueKind == JsonValueKind.Null) return null;
            var s = v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString();
            return string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        }

        var cep = SomenteDigitos(Txt("cep"));
        var logradouro = Txt("logradouro") ?? "";
        var numero = Txt("numero");
        var complemento = Txt("complemento");
        var bairro = Txt("bairro");

        var partes = new List<string>();
        var ruaNumero = string.Join(", ", new[] { string.IsNullOrEmpty(logradouro) ? null : logradouro, numero }.Where(x => x is not null));
        if (ruaNumero.Length > 0) partes.Add(ruaNumero);
        if (complemento is not null) partes.Add(complemento);
        if (bairro is not null) partes.Add(bairro);

        return new DadosCnpjDto(
            Txt("razao_social"), Txt("nome_fantasia"), Txt("email")?.ToLowerInvariant(),
            FormatarTelefone(Txt("ddd_telefone_1")),
            cep.Length == 8 ? $"{cep[..5]}-{cep[5..]}" : (cep.Length == 0 ? null : cep),
            partes.Count == 0 ? null : string.Join(" - ", partes),
            Txt("municipio"), Txt("uf")?.ToUpperInvariant(), Txt("descricao_situacao_cadastral"));
    }
}
