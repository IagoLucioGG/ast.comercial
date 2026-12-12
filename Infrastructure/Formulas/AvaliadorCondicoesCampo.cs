using System.Globalization;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Infrastructure.Formulas;

/// <summary>Estado de um campo num registro: as regras fixas combinadas com as fórmulas condicionais.</summary>
/// <param name="ObrigatorioPorRegra">Exigido pela fórmula de obrigatoriedade (não só pela regra fixa).</param>
public sealed record EstadoCampo(long CampoId, string Chave, bool Oculto, bool Obrigatorio, bool Bloqueado, bool ObrigatorioPorRegra = false);

/// <summary>
/// Valores ainda não salvos para avaliar as regras "ao vivo": propriedades nativas pelo nome (Valor, PrevisaoFechamento)
/// e campos personalizados pelo id. Sobrepõem o que está gravado.
/// </summary>
public sealed record ValoresEmEdicao(
    IReadOnlyDictionary<string, object?>? Nativos = null,
    IReadOnlyDictionary<long, object?>? Personalizados = null);

/// <summary>
/// Avalia as fórmulas condicionais dos campos (ocultar, tornar obrigatório, bloquear) com os dados do registro.
/// Fórmula com erro conta como falsa (o campo fica no comportamento fixo). Campo oculto nunca é exigido.
/// </summary>
public sealed class AvaliadorCondicoesCampo(AppDbContext db)
{
    private static readonly CultureInfo Invariante = CultureInfo.InvariantCulture;

    public async Task<Dictionary<string, EstadoCampo>> AvaliarAsync(
        EntidadeAlvo alvo, long registroId, long empresaId, CancellationToken ct = default, ValoresEmEdicao? edicao = null)
    {
        var campos = await db.Campos.IgnoreQueryFilters().AsNoTracking()
            .Include(c => c.Opcoes)
            .Where(c => c.EmpresaId == empresaId && c.Ativo && c.EntidadeAlvo == alvo)
            .OrderBy(c => c.Ordem).ThenBy(c => c.Id)
            .ToListAsync(ct);
        var resultado = new Dictionary<string, EstadoCampo>();
        var quem = db.QuemAcessaAtual;
        // Entram os campos com fórmula condicional, obrigatórios ou com permissão por campo.
        var relevantes = campos.Where(c => TemCondicao(c) || c.Obrigatorio || PermissoesCampo.TemRestricao(c)).ToList();
        if (relevantes.Count == 0) return resultado;

        // Fórmulas precisam do registro gravado (registro novo, sem id, só tem as regras fixas e as permissões).
        Dictionary<string, object?>? variaveis = null;
        if (registroId > 0 && relevantes.Any(TemCondicao) && RecalculadorFormulas.Entidades.Contains(alvo))
        {
            var personalizados = campos.Where(c => !c.Nativo).ToList();
            var valores = await db.ValoresCampo.IgnoreQueryFilters().AsNoTracking()
                .Where(v => v.EmpresaId == empresaId && v.EntidadeAlvo == alvo && v.RegistroId == registroId)
                .ToListAsync(ct);
            variaveis = await new MontadorContextoFormula(db).MontarAsync(alvo, registroId, empresaId, personalizados, valores, ct);
            if (variaveis is not null && edicao is not null) Sobrepor(variaveis, personalizados, edicao);
        }
        bool Formula(string? f) => variaveis is not null && Verdadeiro(f, variaveis);

        foreach (var c in relevantes)
        {
            var oculto = Formula(c.FormulaVisibilidade) || !PermissoesCampo.PodeVer(c, quem);
            var bloqueado = c.SomenteLeitura || Formula(c.FormulaSomenteLeitura) || !PermissoesCampo.PodeEditar(c, quem);
            // Oculto ou bloqueado para o usuário não é exigido dele (ele não consegue preencher).
            var podeExigir = !oculto && !bloqueado && PermissoesCampo.ExigidoPara(c, quem);
            var porRegra = podeExigir && Formula(c.FormulaObrigatoriedade);
            resultado[c.Chave] = new EstadoCampo(c.Id, c.Chave, oculto, porRegra || (podeExigir && c.Obrigatorio), bloqueado, porRegra);
        }
        return resultado;
    }

    public static bool TemCondicao(Campo c)
        => !string.IsNullOrWhiteSpace(c.FormulaVisibilidade) || !string.IsNullOrWhiteSpace(c.FormulaObrigatoriedade)
           || !string.IsNullOrWhiteSpace(c.FormulaSomenteLeitura);

    /// <summary>Coloca os valores em edição no $registro e no $campos, no tipo que a fórmula espera.</summary>
    private static void Sobrepor(Dictionary<string, object?> variaveis, List<Campo> personalizados, ValoresEmEdicao edicao)
    {
        if (edicao.Nativos is { Count: > 0 } && variaveis["$registro"] is Dictionary<string, object?> registro)
        {
            foreach (var (nome, bruto) in edicao.Nativos)
            {
                // Só propriedades que já existem no $registro (as mesmas que a fórmula enxerga).
                var chave = registro.Keys.FirstOrDefault(k => k.Equals(nome, StringComparison.OrdinalIgnoreCase));
                if (chave is null || registro[chave] is Dictionary<string, object?>) continue;
                registro[chave] = ConverterComo(registro[chave], Simples(bruto));
            }
        }

        if (edicao.Personalizados is { Count: > 0 } && variaveis["$campos"] is Dictionary<string, object?> campos)
        {
            foreach (var (campoId, bruto) in edicao.Personalizados)
            {
                var c = personalizados.FirstOrDefault(x => x.Id == campoId);
                if (c is null) continue;
                if (c.Tipo == TipoCampo.MultiLista)
                {
                    var ids = bruto is JsonElement { ValueKind: JsonValueKind.Array } arr
                        ? arr.EnumerateArray().Select(e => Convert.ToString(Simples(e), Invariante)).ToHashSet() : [];
                    campos[c.ObterApelido()] = c.Opcoes.Where(o => ids.Contains(o.Id.ToString(Invariante))).OrderBy(o => o.Ordem).Select(o => o.Rotulo).ToArray();
                    continue;
                }
                var v = Simples(bruto);
                campos[c.ObterApelido()] = c.Tipo switch
                {
                    TipoCampo.Referencia => Numero(v) is { } refId ? (object?)(long)refId : null,
                    TipoCampo.Lista => c.Opcoes.FirstOrDefault(o => o.Id.ToString(Invariante) == Convert.ToString(v, Invariante))?.Rotulo,
                    TipoCampo.Numero or TipoCampo.Decimal or TipoCampo.Moeda or TipoCampo.Percentagem => Numero(v),
                    TipoCampo.Data or TipoCampo.DataHora => Data(v),
                    TipoCampo.Booleano => v is bool b ? b : v is string s ? s.Equals("true", StringComparison.OrdinalIgnoreCase) : null,
                    _ => v is null ? null : Convert.ToString(v, Invariante),
                };
            }
        }
    }

    /// <summary>Converte o valor em edição para o tipo do valor gravado (número, data, booleano ou texto).</summary>
    private static object? ConverterComo(object? atual, object? novo)
    {
        if (novo is null || novo is string { Length: 0 }) return null;
        return atual switch
        {
            decimal or int or long or double => Numero(novo),
            DateTime => Data(novo),
            bool => novo is bool b ? b : Convert.ToString(novo, Invariante)?.Equals("true", StringComparison.OrdinalIgnoreCase),
            _ => novo is string ? novo : novo is decimal or bool ? novo : Convert.ToString(novo, Invariante),
        };
    }

    private static object? Simples(object? v) => v switch
    {
        JsonElement j => j.ValueKind switch
        {
            JsonValueKind.String => j.GetString(),
            JsonValueKind.Number => j.TryGetDecimal(out var d) ? d : null,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null,
        },
        _ => v,
    };

    private static decimal? Numero(object? v) => v switch
    {
        null => null,
        decimal d => d,
        int i => i,
        long l => l,
        double d => (decimal)d,
        string s when decimal.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Number, Invariante, out var n) => n,
        _ => null,
    };

    private static DateTime? Data(object? v) => v switch
    {
        DateTime dt => dt,
        string s when DateTime.TryParse(s, Invariante, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dt) => DateTime.SpecifyKind(dt, DateTimeKind.Utc),
        _ => null,
    };

    private static bool Verdadeiro(string? formula, IReadOnlyDictionary<string, object?> variaveis)
    {
        if (string.IsNullOrWhiteSpace(formula)) return false;
        var r = AvaliadorFormula.Avaliar(formula, variaveis);
        return r.Sucesso && r.Valor switch
        {
            bool b => b,
            decimal d => d != 0,
            string s => s.Length > 0,
            null => false,
            _ => true,
        };
    }
}
