using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Infrastructure.Formulas;

/// <summary>Estado de um campo num registro: as regras fixas combinadas com as fórmulas condicionais.</summary>
public sealed record EstadoCampo(long CampoId, string Chave, bool Oculto, bool Obrigatorio, bool Bloqueado);

/// <summary>
/// Avalia as fórmulas condicionais dos campos (ocultar, tornar obrigatório, bloquear) com os dados atuais do registro.
/// Fórmula com erro conta como falsa (o campo fica no comportamento fixo). Campo oculto nunca é exigido.
/// </summary>
public sealed class AvaliadorCondicoesCampo(AppDbContext db)
{
    public async Task<Dictionary<string, EstadoCampo>> AvaliarAsync(EntidadeAlvo alvo, long registroId, long empresaId, CancellationToken ct = default)
    {
        var campos = await db.Campos.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.EmpresaId == empresaId && c.Ativo && c.EntidadeAlvo == alvo)
            .OrderBy(c => c.Ordem).ThenBy(c => c.Id)
            .ToListAsync(ct);
        var resultado = new Dictionary<string, EstadoCampo>();
        var comCondicao = campos.Where(TemCondicao).ToList();
        if (comCondicao.Count == 0 || !RecalculadorFormulas.Entidades.Contains(alvo)) return resultado;

        var personalizados = campos.Where(c => !c.Nativo).ToList();
        var valores = await db.ValoresCampo.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.EmpresaId == empresaId && v.EntidadeAlvo == alvo && v.RegistroId == registroId)
            .ToListAsync(ct);
        var variaveis = await new MontadorContextoFormula(db).MontarAsync(alvo, registroId, empresaId, personalizados, valores, ct);
        if (variaveis is null) return resultado;

        foreach (var c in comCondicao)
        {
            var oculto = Verdadeiro(c.FormulaVisibilidade, variaveis);
            var obrigatorio = !oculto && (c.Obrigatorio || Verdadeiro(c.FormulaObrigatoriedade, variaveis));
            var bloqueado = c.SomenteLeitura || Verdadeiro(c.FormulaSomenteLeitura, variaveis);
            resultado[c.Chave] = new EstadoCampo(c.Id, c.Chave, oculto, obrigatorio, bloqueado);
        }
        return resultado;
    }

    public static bool TemCondicao(Campo c)
        => !string.IsNullOrWhiteSpace(c.FormulaVisibilidade) || !string.IsNullOrWhiteSpace(c.FormulaObrigatoriedade)
           || !string.IsNullOrWhiteSpace(c.FormulaSomenteLeitura);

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
