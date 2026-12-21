using System.Collections.Concurrent;

namespace AST.Comercial.Application.FormulariosExternos;

/// <summary>
/// Limite de envios dos formulários externos, por IP e por formulário (em memória, vale em qualquer ambiente).
/// Conta toda tentativa, mesmo a que falha na validação. O limite geral de requisições anônimas por IP
/// (RateLimitMiddleware) continua valendo por cima deste, fora do ambiente de desenvolvimento.
/// </summary>
public static class LimitadorEnvioFormularioExterno
{
    public const int LimiteIpPorJanela = 10;
    public static readonly TimeSpan JanelaIp = TimeSpan.FromMinutes(10);
    public const int LimiteFormularioPorJanela = 300;
    public static readonly TimeSpan JanelaFormulario = TimeSpan.FromHours(1);
    private const int MaxEntradas = 50_000;

    private sealed class Janela(DateTime inicio) { public DateTime Inicio = inicio; public int Quantidade; }

    private static readonly ConcurrentDictionary<string, Janela> Contadores = new();
    private static DateTime _ultimaLimpeza = DateTime.UtcNow;

    /// <summary>Registra a tentativa. Falso quando o IP ou o formulário passou do limite.</summary>
    public static bool Permitir(long formularioId, string ip, DateTime? agora = null)
    {
        var t = agora ?? DateTime.UtcNow;
        Limpar(t);
        var okIp = Contar($"ip:{formularioId}:{ip}", JanelaIp, LimiteIpPorJanela, t);
        var okForm = Contar($"f:{formularioId}", JanelaFormulario, LimiteFormularioPorJanela, t);
        return okIp && okForm;
    }

    private static bool Contar(string chave, TimeSpan janela, int limite, DateTime agora)
    {
        var c = Contadores.GetOrAdd(chave, _ => new Janela(agora));
        lock (c)
        {
            if (agora - c.Inicio > janela) { c.Inicio = agora; c.Quantidade = 0; }
            c.Quantidade++;
            return c.Quantidade <= limite;
        }
    }

    private static void Limpar(DateTime agora)
    {
        if (Contadores.Count < MaxEntradas && (agora - _ultimaLimpeza).TotalMinutes < 5) return;
        _ultimaLimpeza = agora;
        foreach (var (chave, j) in Contadores)
        {
            var janela = chave.StartsWith("ip:", StringComparison.Ordinal) ? JanelaIp : JanelaFormulario;
            if (agora - j.Inicio > janela * 2) Contadores.TryRemove(chave, out _);
        }
    }
}
