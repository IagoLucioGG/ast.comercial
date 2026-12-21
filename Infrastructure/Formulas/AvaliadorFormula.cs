using System.Collections;
using System.Globalization;
using Jint;
using Jint.Native;
using Jint.Runtime;

namespace AST.Comercial.Infrastructure.Formulas;

/// <summary>Resultado de uma avaliação: valor convertido para .NET (null quando vazio) ou mensagem de erro.</summary>
public sealed record ResultadoFormula(bool Sucesso, object? Valor, string? Erro)
{
    public static ResultadoFormula Ok(object? valor) => new(true, valor, null);
    public static ResultadoFormula Falha(string erro) => new(false, null, erro);
}

/// <summary>
/// Executa fórmulas JavaScript de campos com o Jint, isoladas: sem acesso ao .NET (CLR desligado),
/// modo estrito e limites de tempo, instruções, memória e recursão. Função pura (sem banco), testável.
/// A fórmula é uma expressão (<c>$registro.Valor * 0.05</c>) ou um corpo com <c>return</c>.
/// </summary>
public static class AvaliadorFormula
{
    public static readonly TimeSpan TempoMaximo = TimeSpan.FromMilliseconds(200);

    /// <summary>Funções auxiliares em português, disponíveis em toda fórmula.</summary>
    public const string Auxiliares = """
        function vazio(v) { return v === null || v === undefined || v === '' || (typeof v === 'number' && isNaN(v)); }
        function hoje() { var d = new Date(); return new Date(d.getFullYear(), d.getMonth(), d.getDate()); }
        function diasEntre(inicio, fim) {
          if (vazio(inicio) || vazio(fim)) return null;
          var a = new Date(inicio), b = new Date(fim);
          var ua = Date.UTC(a.getFullYear(), a.getMonth(), a.getDate()), ub = Date.UTC(b.getFullYear(), b.getMonth(), b.getDate());
          return Math.round((ub - ua) / 86400000);
        }
        function adicionarDias(data, dias) { if (vazio(data)) return null; var r = new Date(data); r.setDate(r.getDate() + (dias || 0)); return r; }
        function adicionarMeses(data, meses) {
          if (vazio(data)) return null;
          var r = new Date(data), dia = r.getDate();
          r.setDate(1); r.setMonth(r.getMonth() + (meses || 0));
          r.setDate(Math.min(dia, new Date(r.getFullYear(), r.getMonth() + 1, 0).getDate()));
          return r;
        }
        function diaCivil(data) { if (vazio(data)) return null; var d = new Date(data); return new Date(d.getUTCFullYear(), d.getUTCMonth(), d.getUTCDate()); }
        function arredondar(numero, casas) { if (vazio(numero)) return null; var f = Math.pow(10, casas || 0); return Math.round(Number(numero) * f) / f; }
        function primeiroPreenchido() { for (var i = 0; i < arguments.length; i++) { if (!vazio(arguments[i])) return arguments[i]; } return null; }
        """;

    /// <summary>Monta o script final: expressão vira <c>return (expr)</c>; com <c>return</c> é usado como corpo.</summary>
    public static string MontarScript(string formula)
    {
        var corpo = System.Text.RegularExpressions.Regex.IsMatch(formula, @"\breturn\b")
            ? formula
            : $"return ({formula}\n);";
        return $"(function () {{ 'use strict';\n{corpo}\n}})()";
    }

    /// <summary>Confere só a sintaxe. Devolve null quando está tudo certo.</summary>
    public static string? ValidarSintaxe(string? formula)
    {
        if (string.IsNullOrWhiteSpace(formula)) return null;
        try
        {
            Engine.PrepareScript(MontarScript(formula));
            return null;
        }
        catch (Exception ex)
        {
            // A fórmula ocupa as linhas 2..(1+n) do script montado; erro depois disso = terminou antes da hora.
            var linhas = formula.Split('\n').Length;
            var pos = System.Text.RegularExpressions.Regex.Match(ex.Message, @"\(<anonymous>:(\d+):(\d+)\)");
            var mensagem = TraduzirErro(ex.Message);
            if (pos.Success && int.Parse(pos.Groups[1].Value) > linhas + 1)
                return "Erro de sintaxe: a fórmula está incompleta (termina com um operador ou falta fechar parênteses, aspas ou chaves).";
            if (pos.Success && linhas > 1)
                return $"Erro de sintaxe na linha {int.Parse(pos.Groups[1].Value) - 1}: {mensagem}";
            return "Erro de sintaxe: " + mensagem;
        }
    }

    /// <summary>
    /// Avalia a fórmula. <paramref name="variaveis"/> são as raízes (<c>$registro</c>, <c>$campos</c>, <c>$cliente</c>...),
    /// cada uma um dicionário (aninhado) de valores simples: string, número, bool, DateTime ou null.
    /// </summary>
    public static ResultadoFormula Avaliar(string formula, IReadOnlyDictionary<string, object?> variaveis, TimeZoneInfo? fuso = null)
    {
        if (string.IsNullOrWhiteSpace(formula)) return ResultadoFormula.Ok(null);
        try
        {
            var engine = new Engine(o => o
                .Strict()
                .LocalTimeZone(fuso ?? Fusos.FusoHorarioEmpresa.Brasilia)
                .Culture(CultureInfo.GetCultureInfo("pt-BR"))
                .TimeoutInterval(TempoMaximo)
                .MaxStatements(20_000)
                .LimitMemory(8_000_000)
                .LimitRecursion(64));

            engine.Execute(Auxiliares);
            foreach (var (nome, valor) in variaveis)
                engine.SetValue(nome, ParaJs(engine, valor));

            var resultado = engine.Evaluate(MontarScript(formula));
            return ResultadoFormula.Ok(ParaDotNet(resultado));
        }
        catch (JavaScriptException ex) { return ResultadoFormula.Falha(TraduzirErro(ex.Message)); }
        catch (TimeoutException) { return ResultadoFormula.Falha("A fórmula demorou demais (limite de 200 ms). Verifique se há repetições sem fim."); }
        catch (StatementsCountOverflowException) { return ResultadoFormula.Falha("A fórmula executou instruções demais. Verifique se há repetições sem fim."); }
        catch (MemoryLimitExceededException) { return ResultadoFormula.Falha("A fórmula usou memória demais."); }
        catch (RecursionDepthOverflowException) { return ResultadoFormula.Falha("A fórmula chama a si mesma vezes demais."); }
        catch (Exception ex) { return ResultadoFormula.Falha(TraduzirErro(ex.Message)); }
    }

    /// <summary>Converte valores .NET em JavaScript: dicionários viram objetos, DateTime vira Date.</summary>
    private static JsValue ParaJs(Engine engine, object? valor)
    {
        switch (valor)
        {
            case null: return JsValue.Null;
            case JsValue js: return js;
            case string s: return new JsString(s);
            case bool b: return b ? JsBoolean.True : JsBoolean.False;
            case DateTime dt: return JsValue.FromObject(engine, dt.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(dt, DateTimeKind.Utc) : dt);
            case decimal m: return new JsNumber((double)m);
            case double d: return new JsNumber(d);
            case float f: return new JsNumber(f);
            case int i: return new JsNumber(i);
            case long l: return new JsNumber(l);
            case IDictionary<string, object?> dic:
            {
                var obj = new JsObject(engine);
                foreach (var (k, v) in dic) obj.Set(k, ParaJs(engine, v));
                return obj;
            }
            case IEnumerable lista:
            {
                var itens = lista.Cast<object?>().Select(x => ParaJs(engine, x)).ToArray();
                return new JsArray(engine, itens);
            }
            default: return new JsString(valor.ToString() ?? "");
        }
    }

    /// <summary>JavaScript → .NET: número vira decimal (NaN/Infinito viram null), Date vira DateTime UTC.</summary>
    private static object? ParaDotNet(JsValue valor)
    {
        if (valor.IsNull() || valor.IsUndefined()) return null;
        if (valor.IsBoolean()) return valor.AsBoolean();
        if (valor.IsNumber())
        {
            var d = valor.AsNumber();
            if (double.IsNaN(d) || double.IsInfinity(d)) return null;
            return d is > (double)decimal.MaxValue or < (double)decimal.MinValue ? null : (decimal)d;
        }
        if (valor.IsString()) return valor.AsString();
        if (valor.IsDate()) return valor.AsDate().ToDateTime().ToUniversalTime();
        return valor.ToString();
    }

    /// <summary>Mensagens do motor em português para os erros mais comuns.</summary>
    public static string TraduzirErro(string mensagem)
    {
        var m = System.Text.RegularExpressions.Regex.Replace(mensagem.Trim(), @"^Could not prepare script:\s*", "");
        m = System.Text.RegularExpressions.Regex.Replace(m, @"\s*\(<anonymous>:\d+:\d+\)", "").Trim();
        var naoDefinido = System.Text.RegularExpressions.Regex.Match(m, @"^(\S+) is not defined");
        if (naoDefinido.Success) return $"\"{naoDefinido.Groups[1].Value}\" não existe. Confira o nome na lista de campos.";
        var semPropriedade = System.Text.RegularExpressions.Regex.Match(m, @"Cannot read propert(?:y|ies) of (null|undefined)(?: \(reading '([^']+)'\))?");
        if (semPropriedade.Success)
            return semPropriedade.Groups[2].Success
                ? $"Não foi possível ler \"{semPropriedade.Groups[2].Value}\": o item anterior está vazio. Use vazio(...) ou ?. para tratar."
                : "Um dos itens da fórmula está vazio. Use vazio(...) ou ?. para tratar.";
        if (m.Contains("is not a function", StringComparison.Ordinal)) return "Função inexistente: " + m.Replace(" is not a function", "");
        if (m.Contains("Unexpected end of input", StringComparison.Ordinal)) return "A fórmula terminou antes da hora (falta fechar parênteses, aspas ou chaves?).";
        if (m.StartsWith("Unexpected token", StringComparison.Ordinal)) return "Símbolo inesperado: " + m["Unexpected token".Length..].Trim();
        return m;
    }
}
