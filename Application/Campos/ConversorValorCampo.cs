using System.Globalization;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Application.Campos;

/// <summary>
/// Converte o valor enviado pela tela (JSON) para as colunas tipadas de <see cref="ValorCampo"/> e de volta.
/// Função pura: não acessa banco, por isso é coberta por testes unitários.
/// </summary>
public static class ConversorValorCampo
{
    public static bool EhVazio(JsonElement valor) => valor.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => true,
        JsonValueKind.String => string.IsNullOrWhiteSpace(valor.GetString()),
        JsonValueKind.Array => valor.GetArrayLength() == 0,
        _ => false
    };

    /// <summary>Zera todas as colunas de valor (a linha continua existindo).</summary>
    public static void Limpar(ValorCampo vc)
    {
        vc.ValorTexto = null;
        vc.ValorTextoGrande = null;
        vc.ValorInteiro = null;
        vc.ValorDecimal = null;
        vc.ValorDataHora = null;
        vc.ValorBooleano = null;
        vc.OpcaoValorId = null;
        vc.OpcaoValorNome = null;
        vc.OpcoesValorIds = [];
        vc.ReferenciaValorId = null;
    }

    /// <summary>Grava o valor na coluna correspondente ao tipo do campo. Lança RegraNegocioException se for inválido.</summary>
    public static void Aplicar(ValorCampo vc, Campo campo, JsonElement valor, IEnumerable<OpcaoCampo> opcoes)
    {
        Limpar(vc);
        switch (campo.Tipo)
        {
            case TipoCampo.Texto or TipoCampo.Email or TipoCampo.Telefone or TipoCampo.Endereco
                or TipoCampo.Cpf or TipoCampo.Cnpj or TipoCampo.Cep or TipoCampo.Imagem:
                vc.ValorTexto = Texto(campo, valor);
                break;
            case TipoCampo.TextoLongo or TipoCampo.Html:
                vc.ValorTextoGrande = Texto(campo, valor);
                break;
            case TipoCampo.Numero:
                var inteiro = Numero(campo, valor);
                if (inteiro != decimal.Truncate(inteiro) || inteiro > int.MaxValue || inteiro < int.MinValue)
                    throw new RegraNegocioException($"O campo \"{campo.Nome}\" aceita apenas números inteiros.");
                vc.ValorInteiro = (int)inteiro;
                break;
            case TipoCampo.Decimal or TipoCampo.Moeda or TipoCampo.Percentagem:
                vc.ValorDecimal = Numero(campo, valor);
                break;
            case TipoCampo.Data or TipoCampo.DataHora:
                vc.ValorDataHora = DataHora(campo, valor);
                break;
            case TipoCampo.Booleano:
                vc.ValorBooleano = Booleano(campo, valor);
                break;
            case TipoCampo.Lista:
                var opcao = Opcao(campo, valor, opcoes);
                vc.OpcaoValorId = opcao.Id;
                vc.OpcaoValorNome = opcao.Rotulo;
                break;
            case TipoCampo.MultiLista:
                var escolhidas = Opcoes(campo, valor, opcoes);
                vc.OpcoesValorIds = [.. escolhidas.Select(o => o.Id)];
                vc.ValorTextoGrande = RotulosJson(escolhidas.Select(o => o.Rotulo));
                break;
            case TipoCampo.Referencia:
                // A existência do registro (na empresa) é conferida por quem chama: aqui não há banco.
                vc.ReferenciaValorId = Id(valor) is > 0 and var refId ? refId
                    : throw new RegraNegocioException($"Escolha um registro válido para o campo \"{campo.Nome}\".");
                break;
            default:
                throw new RegraNegocioException($"O tipo do campo \"{campo.Nome}\" ainda não pode ser preenchido por esta tela.");
        }
    }

    /// <summary>Valor simples (string, número, bool ou data) para devolver à tela.</summary>
    public static object? Ler(ValorCampo vc, TipoCampo tipo) => tipo switch
    {
        TipoCampo.TextoLongo or TipoCampo.Html => vc.ValorTextoGrande,
        TipoCampo.Numero => vc.ValorInteiro,
        TipoCampo.Decimal or TipoCampo.Moeda or TipoCampo.Percentagem => vc.ValorDecimal,
        TipoCampo.Data => vc.ValorDataHora?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        TipoCampo.DataHora => vc.ValorDataHora,
        TipoCampo.Booleano => vc.ValorBooleano,
        TipoCampo.Lista => vc.OpcaoValorId,
        TipoCampo.MultiLista => vc.OpcoesValorIds.ToArray(),
        TipoCampo.Referencia => vc.ReferenciaValorId,
        _ => vc.ValorTexto
    };

    private static string Texto(Campo campo, JsonElement valor)
    {
        var texto = (valor.ValueKind == JsonValueKind.String ? valor.GetString() : valor.ToString())!.Trim();
        if (campo.TamanhoMinimo is { } min && texto.Length < min)
            throw new RegraNegocioException($"O campo \"{campo.Nome}\" deve ter pelo menos {min} caracteres.");
        if (campo.TamanhoMaximo is { } max && texto.Length > max)
            throw new RegraNegocioException($"O campo \"{campo.Nome}\" deve ter no máximo {max} caracteres.");
        MascaraCampo.Validar(campo, texto);
        return texto;
    }

    private static decimal Numero(Campo campo, JsonElement valor)
    {
        decimal n;
        if (valor.ValueKind == JsonValueKind.Number && valor.TryGetDecimal(out var d)) n = d;
        else if (valor.ValueKind == JsonValueKind.String
                 && decimal.TryParse(valor.GetString()!.Trim().Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var s)) n = s;
        else throw new RegraNegocioException($"O campo \"{campo.Nome}\" precisa de um número válido.");

        if (campo.ValorMinimo is { } min && n < min)
            throw new RegraNegocioException($"O campo \"{campo.Nome}\" não pode ser menor que {min}.");
        if (campo.ValorMaximo is { } max && n > max)
            throw new RegraNegocioException($"O campo \"{campo.Nome}\" não pode ser maior que {max}.");
        return n;
    }

    private static DateTime DataHora(Campo campo, JsonElement valor)
    {
        if (valor.ValueKind == JsonValueKind.String
            && DateTime.TryParse(valor.GetString(), CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dt))
            return campo.Tipo == TipoCampo.Data ? DateTime.SpecifyKind(dt.Date, DateTimeKind.Utc) : DateTime.SpecifyKind(dt, DateTimeKind.Utc);
        throw new RegraNegocioException($"O campo \"{campo.Nome}\" precisa de uma data válida.");
    }

    private static bool Booleano(Campo campo, JsonElement valor) => valor.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.String when bool.TryParse(valor.GetString(), out var b) => b,
        _ => throw new RegraNegocioException($"O campo \"{campo.Nome}\" precisa ser verdadeiro ou falso.")
    };

    private static long? Id(JsonElement valor)
        => valor.ValueKind == JsonValueKind.Number && valor.TryGetInt64(out var n) ? n
         : valor.ValueKind == JsonValueKind.String && long.TryParse(valor.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) ? s
         : null;

    /// <summary>Rótulos da MultiLista como lista JSON (lidos por fórmulas e integrações).</summary>
    public static string RotulosJson(IEnumerable<string> rotulos) => JsonSerializer.Serialize(rotulos.ToArray());

    public static string[] LerRotulos(ValorCampo vc)
    {
        if (string.IsNullOrWhiteSpace(vc.ValorTextoGrande)) return [];
        try { return JsonSerializer.Deserialize<string[]>(vc.ValorTextoGrande) ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>MultiLista: lista de ids (sem repetidos), todas opções ativas do próprio campo, na ordem das opções.</summary>
    private static List<OpcaoCampo> Opcoes(Campo campo, JsonElement valor, IEnumerable<OpcaoCampo> opcoes)
    {
        var erro = new RegraNegocioException($"Escolha opções válidas para o campo \"{campo.Nome}\".");
        if (valor.ValueKind != JsonValueKind.Array || valor.GetArrayLength() > 200) throw erro;
        var ids = new HashSet<long>();
        foreach (var item in valor.EnumerateArray()) ids.Add(Id(item) ?? throw erro);
        var validas = opcoes.Where(o => o.Ativo && ids.Contains(o.Id)).OrderBy(o => o.Ordem).ThenBy(o => o.Id).ToList();
        if (validas.Count != ids.Count) throw erro;
        return validas;
    }

    private static OpcaoCampo Opcao(Campo campo, JsonElement valor, IEnumerable<OpcaoCampo> opcoes)
    {
        var id = Id(valor);
        var opcao = id is null ? null : opcoes.FirstOrDefault(o => o.Id == id && o.Ativo);
        return opcao ?? throw new RegraNegocioException($"Escolha uma opção válida para o campo \"{campo.Nome}\".");
    }
}
