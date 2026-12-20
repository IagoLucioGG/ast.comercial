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
        // Opção inativada continua valendo para quem já a tinha escolhida (reenviar o mesmo valor não falha).
        var mantidas = new HashSet<long>(vc.OpcoesValorIds);
        if (vc.OpcaoValorId is { } atual) mantidas.Add(atual);
        Limpar(vc);
        if (campo.PermiteMultiplosValores && TipoAceitaMultiplos(campo.Tipo))
        {
            AplicarMultiplos(vc, campo, valor);
            return;
        }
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
            case TipoCampo.Duracao:
                vc.ValorInteiro = Duracao(campo, valor);
                break;
            case TipoCampo.Cor:
                vc.ValorTexto = CorCampo.Normalizar(valor.ValueKind == JsonValueKind.String ? valor.GetString() : null)
                    ?? throw new RegraNegocioException($"O campo \"{campo.Nome}\" precisa de uma cor no formato #RRGGBB.");
                break;
            case TipoCampo.DataRelativa:
                throw new RegraNegocioException($"O campo \"{campo.Nome}\" é calculado e não pode ser preenchido.");
            case TipoCampo.Consentimento or TipoCampo.Assinatura:
                throw new RegraNegocioException($"O campo \"{campo.Nome}\" é registrado pelo próprio campo (aceite ou assinatura), não por esta gravação.");
            case TipoCampo.Lista:
                var opcao = Opcao(campo, valor, opcoes, mantidas);
                vc.OpcaoValorId = opcao.Id;
                vc.OpcaoValorNome = opcao.Rotulo;
                break;
            case TipoCampo.MultiLista:
                var escolhidas = Opcoes(campo, valor, opcoes, mantidas);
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

    /// <summary>Tipos que aceitam uma lista de valores no mesmo campo (flag PermiteMultiplosValores).</summary>
    public static bool TipoAceitaMultiplos(TipoCampo tipo)
        => tipo is TipoCampo.Texto or TipoCampo.Email or TipoCampo.Telefone or TipoCampo.Numero or TipoCampo.Anexo;

    public const int MaximoValoresPorCampo = 50;

    /// <summary>
    /// Campo com vários valores: cada item passa pelas mesmas regras do campo simples (tamanho, máscara, número inteiro,
    /// mínimo e máximo). Sem repetidos, na ordem enviada, até 50. Guarda a lista em ValorTextoGrande (JSON); a coluna
    /// do tipo fica com o primeiro valor (Número) e ValorTexto com todos separados por "; " (para filtros "contém").
    /// </summary>
    private static void AplicarMultiplos(ValorCampo vc, Campo campo, JsonElement valor)
    {
        var itens = valor.ValueKind == JsonValueKind.Array ? valor.EnumerateArray().ToList() : [valor];
        itens = itens.Where(i => !EhVazio(i)).ToList();
        if (itens.Count > MaximoValoresPorCampo)
            throw new RegraNegocioException($"O campo \"{campo.Nome}\" aceita no máximo {MaximoValoresPorCampo} valores.");
        var textos = new List<string>();
        var numeros = new List<int>();
        foreach (var item in itens)
        {
            if (campo.Tipo == TipoCampo.Numero)
            {
                var n = Numero(campo, item);
                if (n != decimal.Truncate(n) || n > int.MaxValue || n < int.MinValue)
                    throw new RegraNegocioException($"O campo \"{campo.Nome}\" aceita apenas números inteiros.");
                if (!numeros.Contains((int)n)) numeros.Add((int)n);
            }
            else
            {
                var t = Texto(campo, item);
                if (!textos.Contains(t, StringComparer.OrdinalIgnoreCase)) textos.Add(t);
            }
        }
        if (campo.Tipo == TipoCampo.Numero)
        {
            vc.ValorInteiro = numeros[0];
            vc.ValorTextoGrande = JsonSerializer.Serialize(numeros);
            vc.ValorTexto = Juntar(numeros.Select(n => n.ToString(CultureInfo.InvariantCulture)));
        }
        else
        {
            vc.ValorTextoGrande = JsonSerializer.Serialize(textos);
            vc.ValorTexto = Juntar(textos);
        }
    }

    private static string Juntar(IEnumerable<string> itens)
    {
        var s = string.Join("; ", itens);
        return s.Length > 500 ? s[..500] : s;
    }

    /// <summary>Valores de um campo com vários valores (texto ou número, em texto invariante); vazio se não houver.</summary>
    public static List<string> LerMultiplos(ValorCampo vc)
    {
        if (string.IsNullOrWhiteSpace(vc.ValorTextoGrande)) return [];
        try
        {
            using var doc = JsonDocument.Parse(vc.ValorTextoGrande);
            return doc.RootElement.ValueKind == JsonValueKind.Array
                ? doc.RootElement.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.String ? e.GetString()! : e.ToString()).ToList()
                : [];
        }
        catch (JsonException) { return []; }
    }

    /// <summary>Lê o valor levando em conta o campo (lista de valores nos campos com PermiteMultiplosValores).</summary>
    public static object? Ler(ValorCampo vc, Campo campo)
    {
        if (campo.PermiteMultiplosValores && TipoAceitaMultiplos(campo.Tipo) && campo.Tipo != TipoCampo.Anexo)
        {
            var lista = LerMultiplos(vc);
            return campo.Tipo == TipoCampo.Numero ? lista.Select(s => int.Parse(s, CultureInfo.InvariantCulture)).ToArray() : lista.ToArray();
        }
        if (campo.Tipo == TipoCampo.Anexo) return vc.OpcoesValorIds.ToArray();
        return Ler(vc, campo.Tipo);
    }

    /// <summary>Valor simples (string, número, bool ou data) para devolver à tela.</summary>
    public static object? Ler(ValorCampo vc, TipoCampo tipo) => tipo switch
    {
        TipoCampo.TextoLongo or TipoCampo.Html => vc.ValorTextoGrande,
        TipoCampo.Numero or TipoCampo.Duracao => vc.ValorInteiro,
        TipoCampo.Decimal or TipoCampo.Moeda or TipoCampo.Percentagem => vc.ValorDecimal,
        TipoCampo.Consentimento => vc.ValorBooleano,
        TipoCampo.Data or TipoCampo.DataRelativa => vc.ValorDataHora?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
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

    /// <summary>Duração em minutos: número (minutos) ou texto ("1h30", "1:30", "90").</summary>
    private static int Duracao(Campo campo, JsonElement valor)
    {
        int? minutos = valor.ValueKind switch
        {
            JsonValueKind.Number when valor.TryGetDecimal(out var d) && d == decimal.Truncate(d) && d >= 0 && d <= DuracaoCampo.MaximoMinutos => (int)d,
            JsonValueKind.String => DuracaoCampo.Ler(valor.GetString()),
            _ => null,
        };
        if (minutos is not { } m)
            throw new RegraNegocioException($"O campo \"{campo.Nome}\" precisa de uma duração válida (ex.: 1h30 ou 90 minutos).");
        if (campo.ValorMinimo is { } min && m < min)
            throw new RegraNegocioException($"O campo \"{campo.Nome}\" não pode ser menor que {DuracaoCampo.Formatar((int)min)}.");
        if (campo.ValorMaximo is { } max && m > max)
            throw new RegraNegocioException($"O campo \"{campo.Nome}\" não pode ser maior que {DuracaoCampo.Formatar((int)max)}.");
        return m;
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
    private static List<OpcaoCampo> Opcoes(Campo campo, JsonElement valor, IEnumerable<OpcaoCampo> opcoes, ISet<long> mantidas)
    {
        var erro = new RegraNegocioException($"Escolha opções válidas para o campo \"{campo.Nome}\".");
        if (valor.ValueKind != JsonValueKind.Array || valor.GetArrayLength() > 200) throw erro;
        var ids = new HashSet<long>();
        foreach (var item in valor.EnumerateArray()) ids.Add(Id(item) ?? throw erro);
        var validas = opcoes.Where(o => o.Ativo && ids.Contains(o.Id) && (!o.Inativa || mantidas.Contains(o.Id))).OrderBy(o => o.Ordem).ThenBy(o => o.Id).ToList();
        if (validas.Count != ids.Count) throw erro;
        return validas;
    }

    private static OpcaoCampo Opcao(Campo campo, JsonElement valor, IEnumerable<OpcaoCampo> opcoes, ISet<long> mantidas)
    {
        var id = Id(valor);
        var opcao = id is null ? null : opcoes.FirstOrDefault(o => o.Id == id && o.Ativo && (!o.Inativa || mantidas.Contains(o.Id)));
        return opcao ?? throw new RegraNegocioException($"Escolha uma opção válida para o campo \"{campo.Nome}\".");
    }
}
