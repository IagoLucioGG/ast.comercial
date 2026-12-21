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
        // Campo de produto que vale só para alguns grupos: fora do grupo do produto (o gravado, ou o que está em edição) fica oculto e não é exigido.
        long? grupoProduto = null;
        if (alvo == EntidadeAlvo.Produto && campos.Any(c => c.ValeParaGruposProduto.Count > 0))
        {
            if (edicao?.Nativos is { } nativos && nativos.Keys.Any(k => k.Equals("GrupoProdutoId", StringComparison.OrdinalIgnoreCase)))
                grupoProduto = Numero(Simples(nativos.First(k => k.Key.Equals("GrupoProdutoId", StringComparison.OrdinalIgnoreCase)).Value)) is { } g ? (long)g : null;
            else if (registroId > 0)
                grupoProduto = await db.Produtos.IgnoreQueryFilters().AsNoTracking().Where(p => p.Id == registroId && p.EmpresaId == empresaId).Select(p => p.GrupoProdutoId).FirstOrDefaultAsync(ct);
        }
        bool ForaDoGrupo(Campo c) => Application.Produtos.CamposDeProduto.ForaDoGrupo(c, grupoProduto);
        // Entram os campos com fórmula condicional, obrigatórios ou com permissão por campo.
        // Regras de campo (RegraCampo): só valem as de campo afetado e campo de origem ativos desta entidade.
        var idsCampos = campos.Select(c => c.Id).ToList();
        var regrasPorCampo = (await db.RegrasCampo.IgnoreQueryFilters().AsNoTracking()
                .Where(r => r.EmpresaId == empresaId && r.Ativo && idsCampos.Contains(r.CampoId) && idsCampos.Contains(r.CampoOrigemId))
                .OrderBy(r => r.Id).ToListAsync(ct))
            .GroupBy(r => r.CampoId).ToDictionary(g => g.Key, g => g.ToList());
        // Campo que só aparece em seção do formulário que o usuário não vê fica oculto para ele.
        var ocultosPorSecao = await Application.Campos.VisibilidadeSecoes.CamposOcultosAsync(db, alvo, quem, ct);
        var relevantes = campos.Where(c => ForaDoGrupo(c) || TemCondicao(c) || regrasPorCampo.ContainsKey(c.Id) || c.Obrigatorio || PermissoesCampo.TemRestricao(c) || ocultosPorSecao.Contains(c.Id)).ToList();
        if (relevantes.Count == 0) return resultado;

        // Fórmulas e regras precisam do registro gravado (registro novo, sem id, só tem as regras fixas e as permissões).
        Dictionary<string, object?>? variaveis = null;
        if (registroId > 0 && relevantes.Any(c => TemCondicao(c) || regrasPorCampo.ContainsKey(c.Id)) && RecalculadorFormulas.Entidades.Contains(alvo))
        {
            var personalizados = campos.Where(c => !c.Nativo).ToList();
            var valores = await db.ValoresCampo.IgnoreQueryFilters().AsNoTracking()
                .Where(v => v.EmpresaId == empresaId && v.EntidadeAlvo == alvo && v.RegistroId == registroId)
                .ToListAsync(ct);
            variaveis = await new MontadorContextoFormula(db).MontarAsync(alvo, registroId, empresaId, personalizados, valores, ct);
            if (variaveis is not null && edicao is not null) Sobrepor(variaveis, personalizados, edicao);
        }
        var fuso = await Fusos.FusoHorarioEmpresa.ObterAsync(db, empresaId, ct);
        bool Formula(string? f) => variaveis is not null && Verdadeiro(f, variaveis, fuso);

        // Quais ações das regras estão valendo para o campo (só com o registro carregado).
        HashSet<AcaoRegra> Acoes(Campo c, out bool temMostrar)
        {
            var ativas = new HashSet<AcaoRegra>();
            temMostrar = false;
            if (variaveis is null || !regrasPorCampo.TryGetValue(c.Id, out var regras)) return ativas;
            foreach (var r in regras)
            {
                var origem = campos.First(x => x.Id == r.CampoOrigemId);
                if (r.Acao == AcaoRegra.Mostrar) temMostrar = true;
                if (RegraVale(r, origem, alvo, variaveis, fuso)) ativas.Add(r.Acao);
            }
            return ativas;
        }

        foreach (var c in relevantes)
        {
            var acoes = Acoes(c, out var temMostrar);
            // "Mostrar" esconde o campo enquanto a condição não for atendida; "Esconder" esconde quando for.
            var oculto = Formula(c.FormulaVisibilidade) || acoes.Contains(AcaoRegra.Esconder)
                         || (temMostrar && !acoes.Contains(AcaoRegra.Mostrar)) || !PermissoesCampo.PodeVer(c, quem)
                         || ocultosPorSecao.Contains(c.Id) || ForaDoGrupo(c);
            // "Tornar editável" levanta o somente leitura fixo e o de fórmula; "tornar somente leitura" bloqueia e vale por último.
            var travaFixa = (c.SomenteLeitura || Formula(c.FormulaSomenteLeitura)) && !acoes.Contains(AcaoRegra.TornarEditavel);
            var bloqueado = travaFixa || acoes.Contains(AcaoRegra.TornarSomenteLeitura) || !PermissoesCampo.PodeEditar(c, quem);
            // Oculto ou bloqueado para o usuário não é exigido dele (ele não consegue preencher).
            var podeExigir = !oculto && !bloqueado && PermissoesCampo.ExigidoPara(c, quem);
            // "Tornar opcional" levanta o obrigatório fixo e o de fórmula; "tornar obrigatório" vale por último.
            var opcional = acoes.Contains(AcaoRegra.TornarOpcional);
            var porRegra = podeExigir && (acoes.Contains(AcaoRegra.TornarObrigatorio) || (!opcional && Formula(c.FormulaObrigatoriedade)));
            var fixo = podeExigir && c.Obrigatorio && !opcional;
            resultado[c.Chave] = new EstadoCampo(c.Id, c.Chave, oculto, porRegra || fixo, bloqueado, porRegra);
        }
        return resultado;
    }

    /// <summary>A condição da regra é atendida com os dados do registro? Origem sem valor só atende "vazio".</summary>
    private static bool RegraVale(RegraCampo r, Campo origem, EntidadeAlvo alvo, Dictionary<string, object?> variaveis, TimeZoneInfo fuso)
    {
        if (r.Operador == OperadorRegra.FormulaCustomizada) return Verdadeiro(r.FormulaCondicao, variaveis, fuso);
        object? atual = null;
        if (origem.Nativo)
        {
            if (variaveis.GetValueOrDefault("$registro") is Dictionary<string, object?> reg)
                atual = reg.GetValueOrDefault(ContextoFormula.Apelido(origem.Chave, alvo));
        }
        else if (variaveis.GetValueOrDefault("$campos") is Dictionary<string, object?> cp)
            atual = cp.GetValueOrDefault(origem.ObterApelido());
        return Comparar(atual, r.Operador, r.ValorComparacao is { } j ? Simples(j) : null);
    }

    private static bool EstaVazio(object? v) => v switch
    {
        null => true,
        string s => s.Trim().Length == 0,
        System.Collections.ICollection c => c.Count == 0,
        _ => false,
    };

    internal static bool Comparar(object? atual, OperadorRegra op, object? esperado)
    {
        switch (op)
        {
            case OperadorRegra.Vazio: return EstaVazio(atual);
            case OperadorRegra.NaoVazio: return !EstaVazio(atual);
        }
        if (EstaVazio(atual)) return op is OperadorRegra.Diferente or OperadorRegra.NaoContem && !EstaVazio(esperado);
        // MultiLista: "igual" e "contém" valem se alguma opção escolhida bate.
        if (atual is System.Collections.IEnumerable lista && atual is not string)
        {
            var itens = lista.Cast<object?>().Select(i => Convert.ToString(i, Invariante) ?? "").ToList();
            var alvoTexto = Convert.ToString(esperado, Invariante) ?? "";
            var achou = itens.Any(i => i.Equals(alvoTexto, StringComparison.OrdinalIgnoreCase));
            return op switch
            {
                OperadorRegra.Igual or OperadorRegra.Contem => achou,
                OperadorRegra.Diferente or OperadorRegra.NaoContem => !achou,
                _ => false,
            };
        }
        if (op is OperadorRegra.Contem or OperadorRegra.NaoContem)
        {
            var tem = (Convert.ToString(atual, Invariante) ?? "").Contains(Convert.ToString(esperado, Invariante) ?? "", StringComparison.OrdinalIgnoreCase);
            return op == OperadorRegra.Contem ? tem : !tem;
        }
        int? ordem = null;
        if (Numero(atual) is { } a && Numero(esperado) is { } b) ordem = a.CompareTo(b);
        else if (atual is DateTime da && Data(esperado) is { } db2) ordem = da.CompareTo(db2);
        else if (atual is bool ba && esperado is bool bb) ordem = ba == bb ? 0 : 1;
        else if (op is OperadorRegra.Igual or OperadorRegra.Diferente)
            ordem = string.Equals(Convert.ToString(atual, Invariante), Convert.ToString(esperado, Invariante), StringComparison.OrdinalIgnoreCase) ? 0 : 1;
        if (ordem is null) return false;
        return op switch
        {
            OperadorRegra.Igual => ordem == 0,
            OperadorRegra.Diferente => ordem != 0,
            OperadorRegra.Maior => ordem > 0,
            OperadorRegra.Menor => ordem < 0,
            OperadorRegra.MaiorOuIgual => ordem >= 0,
            OperadorRegra.MenorOuIgual => ordem <= 0,
            _ => false,
        };
    }

    public static bool TemCondicao(Campo c)
        => !string.IsNullOrWhiteSpace(c.FormulaVisibilidade) || !string.IsNullOrWhiteSpace(c.FormulaObrigatoriedade)
           || !string.IsNullOrWhiteSpace(c.FormulaSomenteLeitura);

    /// <summary>Coloca os valores em edição no $registro e no $campos, no tipo que a fórmula espera.</summary>
    internal static void Sobrepor(Dictionary<string, object?> variaveis, List<Campo> personalizados, ValoresEmEdicao edicao)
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
                if (c.Tipo == TipoCampo.Anexo) continue; // arquivos só mudam pelo upload
                if (c.PermiteMultiplosValores && Application.Campos.ConversorValorCampo.TipoAceitaMultiplos(c.Tipo))
                {
                    var itens = bruto is JsonElement { ValueKind: JsonValueKind.Array } lista
                        ? lista.EnumerateArray().Select(e => Simples(e)).Where(x => x is not null and not "").ToList() : [];
                    campos[c.ObterApelido()] = c.Tipo == TipoCampo.Numero
                        ? itens.Select(Numero).Where(n => n is not null).Select(n => (int)n!.Value).ToArray()
                        : itens.Select(x => Convert.ToString(x, Invariante) ?? "").ToArray();
                    continue;
                }
                var v = Simples(bruto);
                campos[c.ObterApelido()] = c.Tipo switch
                {
                    TipoCampo.Referencia => Numero(v) is { } refId ? (object?)(long)refId : null,
                    TipoCampo.Lista => c.Opcoes.FirstOrDefault(o => o.Id.ToString(Invariante) == Convert.ToString(v, Invariante))?.Rotulo,
                    TipoCampo.Numero or TipoCampo.Duracao or TipoCampo.Decimal or TipoCampo.Moeda or TipoCampo.Percentagem => Numero(v),
                    TipoCampo.Data or TipoCampo.DataHora or TipoCampo.DataRelativa => Data(v),
                    TipoCampo.Booleano or TipoCampo.Consentimento => v is bool b ? b : v is string s ? s.Equals("true", StringComparison.OrdinalIgnoreCase) : null,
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

    internal static object? Simples(object? v) => v switch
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

    internal static bool Verdadeiro(string? formula, IReadOnlyDictionary<string, object?> variaveis, TimeZoneInfo fuso)
    {
        if (string.IsNullOrWhiteSpace(formula)) return false;
        var r = AvaliadorFormula.Avaliar(formula, variaveis, fuso);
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
