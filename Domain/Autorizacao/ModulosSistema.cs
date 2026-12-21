namespace AST.Comercial.Domain.Autorizacao;

/// <summary>
/// Módulos que a empresa e cada perfil de acesso podem ligar ou desligar. Padrão: todos ligados.
/// O estado é guardado como lista (separada por vírgula) dos módulos DESLIGADOS, para que um módulo novo nasça ligado.
/// </summary>
public static class ModulosSistema
{
    public const string Atividades = "atividades";
    public const string Propostas = "propostas";
    public const string Pedidos = "pedidos";
    public const string Produtos = "produtos";
    public const string Metas = "metas";
    public const string Relatorios = "relatorios";
    public const string Aprovacoes = "aprovacoes";
    public const string Ast = "ast";

    public sealed record Modulo(string Chave, string Rotulo);

    public static readonly Modulo[] Todos =
    [
        new(Atividades, "Atividades"),
        new(Propostas, "Propostas"),
        new(Pedidos, "Pedidos"),
        new(Produtos, "Produtos"),
        new(Metas, "Metas"),
        new(Relatorios, "Relatórios"),
        new(Aprovacoes, "Aprovações"),
        new(Ast, "Ast (assistente)"),
    ];

    public static bool Existe(string? chave) => chave is not null && Todos.Any(m => m.Chave == chave);

    public static string Rotulo(string chave) => Todos.FirstOrDefault(m => m.Chave == chave)?.Rotulo ?? chave;

    /// <summary>Lê a lista guardada (ignora chaves desconhecidas e repetidas).</summary>
    public static string[] Ler(string? guardado)
        => string.IsNullOrWhiteSpace(guardado)
            ? []
            : [.. guardado.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Select(c => c.ToLowerInvariant()).Where(Existe).Distinct()];

    /// <summary>Normaliza a lista para gravar (ordem do catálogo, sem repetidos). Vazio = tudo ligado.</summary>
    public static string Gravar(IEnumerable<string>? desligados)
    {
        var set = (desligados ?? []).Select(c => c.Trim().ToLowerInvariant()).ToHashSet();
        return string.Join(',', Todos.Where(m => set.Contains(m.Chave)).Select(m => m.Chave));
    }
}
