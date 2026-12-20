using System.Collections.Concurrent;

namespace AST.Comercial.Application.IntegracoesProntas;

/// <summary>
/// Limite dos webhooks públicos de entrada (RD Station), por IP e por conexão, em memória. Conta toda tentativa
/// com token válido. Os limites são maiores que os do formulário externo: o RD envia de poucos IPs, em rajadas.
/// </summary>
public static class LimitadorWebhookPublico
{
    public const int LimiteIpPorJanela = 120;
    public static readonly TimeSpan JanelaIp = TimeSpan.FromMinutes(1);
    public const int LimiteConexaoPorJanela = 3000;
    public static readonly TimeSpan JanelaConexao = TimeSpan.FromHours(1);
    private const int MaxEntradas = 50_000;

    private sealed class Janela(DateTime inicio) { public DateTime Inicio = inicio; public int Quantidade; }
    private static readonly ConcurrentDictionary<string, Janela> Contadores = new();
    private static DateTime _ultimaLimpeza = DateTime.UtcNow;

    public static bool Permitir(string escopo, long conexaoId, string ip, DateTime? agora = null)
    {
        var t = agora ?? DateTime.UtcNow;
        Limpar(t);
        var okIp = Contar($"{escopo}:ip:{conexaoId}:{ip}", JanelaIp, LimiteIpPorJanela, t);
        var okConexao = Contar($"{escopo}:c:{conexaoId}", JanelaConexao, LimiteConexaoPorJanela, t);
        return okIp && okConexao;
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
            if (agora - j.Inicio > JanelaConexao * 2) Contadores.TryRemove(chave, out _);
    }
}
