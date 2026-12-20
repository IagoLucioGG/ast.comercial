using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Produtos;

public sealed record GrupoKitDto(long Id, string Nome, bool ApenasUm, int Ordem);
public sealed record ParteKitDto(long Id, long? GrupoId, long ProdutoId, string Nome, string? Codigo, decimal Preco, decimal Quantidade, bool Opcional, int Ordem);
public sealed record KitDto(long ProdutoId, bool EhKit, bool PrecoPelasPartes, List<GrupoKitDto> Grupos, List<ParteKitDto> Partes);

/// <summary>Grupo na gravação do kit. <c>Chave</c> é um nome temporário que as partes usam para apontar o grupo.</summary>
public sealed record GrupoKitEntrada(string? Chave, string? Nome, bool ApenasUm);
/// <summary>Parte na gravação do kit. <c>Grupo</c> é a <c>Chave</c> de um grupo (vazio = sem grupo).</summary>
public sealed record ParteKitEntrada(string? Grupo, long ProdutoId, decimal Quantidade, bool Opcional);
public sealed record KitEntrada(bool EhKit, bool PrecoPelasPartes, List<GrupoKitEntrada>? Grupos, List<ParteKitEntrada>? Partes);

/// <summary>Parte escolhida de um item (negócio ou proposta), como a tela mostra.</summary>
public sealed record ParteItemDto(long Id, long ItemId, long? ParteKitId, long? ProdutoId, string Nome, string? Codigo, string? Grupo, decimal Quantidade, decimal PrecoUnitario);

/// <summary>Resultado de escolher as partes de um kit: o que o item guarda e a soma das partes (quantidade × preço).</summary>
public sealed record EscolhaKit(List<ParteItem> Partes, decimal SomaPartes);

/// <summary>
/// Kits: um produto composto por partes (outros produtos, com quantidade), em grupos comuns ou "escolha apenas um" e
/// com partes opcionais. Guarda a estrutura do kit, recusa ciclos e resolve as partes que um item de negócio ou de
/// proposta guarda. Parte que também é kit entra como uma linha só, pelo preço do próprio produto.
/// </summary>
public static class KitsProduto
{
    public const int MaximoPartes = 100;
    public const int MaximoGrupos = 20;

    public static async Task<KitDto> ObterAsync(AppDbContext db, long produtoId, CancellationToken ct)
    {
        var produto = await db.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == produtoId, ct)
            ?? throw new KeyNotFoundException($"Produto {produtoId} não encontrado.");
        var grupos = await db.GruposParteKit.AsNoTracking().Where(g => g.ProdutoId == produtoId)
            .OrderBy(g => g.Ordem).ThenBy(g => g.Id).ToListAsync(ct);
        var partes = await db.PartesKit.AsNoTracking().Where(p => p.ProdutoId == produtoId)
            .OrderBy(p => p.Ordem).ThenBy(p => p.Id).ToListAsync(ct);
        var ids = partes.Select(p => p.ProdutoParteId).Distinct().ToList();
        var produtos = await db.Produtos.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        return new KitDto(
            produtoId, produto.EhKit, produto.PrecoPelasPartes,
            grupos.Select(g => new GrupoKitDto(g.Id, g.Nome, g.ApenasUm, g.Ordem)).ToList(),
            partes.Where(p => produtos.ContainsKey(p.ProdutoParteId)).Select(p =>
            {
                var pr = produtos[p.ProdutoParteId];
                return new ParteKitDto(p.Id, p.GrupoParteKitId, pr.Id, pr.Nome, pr.Codigo, pr.Preco, p.Quantidade, p.Opcional, p.Ordem);
            }).ToList());
    }

    /// <summary>Substitui a estrutura do kit. Confere grupos, partes e ciclos antes de gravar.</summary>
    public static async Task<KitDto> SalvarAsync(AppDbContext db, long produtoId, KitEntrada entrada, CancellationToken ct)
    {
        var produto = await db.Produtos.FirstOrDefaultAsync(p => p.Id == produtoId, ct)
            ?? throw new KeyNotFoundException($"Produto {produtoId} não encontrado.");
        var grupos = entrada.Grupos ?? [];
        var partes = entrada.Partes ?? [];
        if (!entrada.EhKit) { grupos = []; partes = []; }
        else
        {
            if (partes.Count == 0) throw new RegraNegocioException("O kit precisa de ao menos uma parte.");
            if (partes.Count > MaximoPartes) throw new RegraNegocioException($"O kit aceita até {MaximoPartes} partes.");
            if (grupos.Count > MaximoGrupos) throw new RegraNegocioException($"O kit aceita até {MaximoGrupos} grupos.");
        }

        // Grupos: nome obrigatório e único; a chave liga as partes ao grupo.
        var nomes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var porChave = new Dictionary<string, GrupoKitEntrada>(StringComparer.OrdinalIgnoreCase);
        foreach (var g in grupos)
        {
            var nome = (g.Nome ?? "").Trim();
            if (nome.Length == 0) throw new RegraNegocioException("Informe o nome de cada grupo do kit.");
            if (nome.Length > 100) throw new RegraNegocioException("O nome do grupo pode ter até 100 caracteres.");
            if (!nomes.Add(nome)) throw new RegraNegocioException($"O grupo \"{nome}\" está repetido.");
            var chave = string.IsNullOrWhiteSpace(g.Chave) ? nome : g.Chave.Trim();
            if (!porChave.TryAdd(chave, g with { Nome = nome })) throw new RegraNegocioException("Há grupos com a mesma chave.");
        }

        var idsPartes = partes.Select(p => p.ProdutoId).Distinct().ToList();
        var existentes = await db.Produtos.AsNoTracking().Where(p => idsPartes.Contains(p.Id) && p.Ativo).Select(p => p.Id).ToListAsync(ct);
        var repetidas = new HashSet<(string, long)>();
        foreach (var p in partes)
        {
            if (p.ProdutoId == produtoId) throw new RegraNegocioException("O kit não pode conter a si mesmo.");
            if (!existentes.Contains(p.ProdutoId)) throw new RegraNegocioException("Há parte que não é um produto cadastrado.");
            if (p.Quantidade <= 0) throw new RegraNegocioException("A quantidade de cada parte deve ser maior que zero.");
            if (p.Quantidade > 99_999_999m) throw new RegraNegocioException("Quantidade da parte acima do limite permitido.");
            var chaveGrupo = string.IsNullOrWhiteSpace(p.Grupo) ? "" : p.Grupo.Trim();
            if (chaveGrupo.Length > 0 && !porChave.ContainsKey(chaveGrupo)) throw new RegraNegocioException("Há parte em um grupo que não existe.");
            if (!repetidas.Add((chaveGrupo.ToLowerInvariant(), p.ProdutoId))) throw new RegraNegocioException("O mesmo produto aparece duas vezes no mesmo grupo do kit.");
        }
        foreach (var (chave, g) in porChave.Where(x => x.Value.ApenasUm))
        {
            var quantas = partes.Count(p => string.Equals(p.Grupo?.Trim(), chave, StringComparison.OrdinalIgnoreCase));
            if (quantas < 2) throw new RegraNegocioException($"O grupo \"{g.Nome}\" (escolha apenas um) precisa de ao menos duas partes.");
        }
        if (await TemCicloAsync(db, produtoId, idsPartes, ct))
            throw new RegraNegocioException("O kit não pode conter a si mesmo, direta ou indiretamente.");

        // Substitui a estrutura: apaga e grava de novo (itens já criados guardam a própria cópia das partes).
        db.PartesKit.RemoveRange(await db.PartesKit.Where(p => p.ProdutoId == produtoId).ToListAsync(ct));
        db.GruposParteKit.RemoveRange(await db.GruposParteKit.Where(g => g.ProdutoId == produtoId).ToListAsync(ct));
        await db.SaveChangesAsync(ct);

        var criados = new Dictionary<string, GrupoParteKit>(StringComparer.OrdinalIgnoreCase);
        var ordem = 0;
        foreach (var (chave, g) in porChave)
        {
            var novo = new GrupoParteKit { EmpresaId = produto.EmpresaId, ProdutoId = produtoId, Nome = g.Nome!, ApenasUm = g.ApenasUm, Ordem = ordem++ };
            db.GruposParteKit.Add(novo);
            criados[chave] = novo;
        }
        await db.SaveChangesAsync(ct);
        ordem = 0;
        foreach (var p in partes)
        {
            var chaveGrupo = string.IsNullOrWhiteSpace(p.Grupo) ? null : p.Grupo.Trim();
            db.PartesKit.Add(new ParteKit
            {
                EmpresaId = produto.EmpresaId, ProdutoId = produtoId, ProdutoParteId = p.ProdutoId, Quantidade = p.Quantidade,
                GrupoParteKitId = chaveGrupo is null ? null : criados[chaveGrupo].Id,
                // Em grupo "apenas um" a escolha é do grupo; "opcional" não se aplica à parte.
                Opcional = p.Opcional && !(chaveGrupo is not null && porChave[chaveGrupo].ApenasUm),
                Ordem = ordem++,
            });
        }
        produto.EhKit = entrada.EhKit;
        produto.PrecoPelasPartes = entrada.EhKit && entrada.PrecoPelasPartes;
        await db.SaveChangesAsync(ct);
        return await ObterAsync(db, produtoId, ct);
    }

    /// <summary>Algum dos novos filhos leva de volta ao kit? (busca em profundidade no grafo kit → parte de todos os kits da empresa)</summary>
    private static async Task<bool> TemCicloAsync(AppDbContext db, long kitId, IEnumerable<long> novosFilhos, CancellationToken ct)
    {
        var arestas = (await db.PartesKit.AsNoTracking().Where(p => p.ProdutoId != kitId).Select(p => new { p.ProdutoId, p.ProdutoParteId }).ToListAsync(ct))
            .GroupBy(a => a.ProdutoId).ToDictionary(g => g.Key, g => g.Select(a => a.ProdutoParteId).ToList());
        var visitados = new HashSet<long>();
        var pilha = new Stack<long>(novosFilhos);
        while (pilha.Count > 0)
        {
            var atual = pilha.Pop();
            if (atual == kitId) return true;
            if (!visitados.Add(atual)) continue;
            if (arestas.TryGetValue(atual, out var filhos)) foreach (var f in filhos) pilha.Push(f);
        }
        return false;
    }

    /// <summary>
    /// Partes que o item guarda para o kit. Sem escolha (<paramref name="escolhidas"/> nulo) vale o padrão: as partes que
    /// entram sempre; se o kit tem grupo "apenas um", a escolha é obrigatória. Com escolha, cada grupo "apenas um" precisa de
    /// exatamente uma parte, e as partes opcionais entram só se escolhidas. Partes obrigatórias entram sempre.
    /// </summary>
    public static async Task<EscolhaKit> EscolherAsync(AppDbContext db, long kitId, IReadOnlyCollection<long>? escolhidas, long? moedaId, CancellationToken ct)
    {
        var grupos = await db.GruposParteKit.AsNoTracking().Where(g => g.ProdutoId == kitId).OrderBy(g => g.Ordem).ThenBy(g => g.Id).ToListAsync(ct);
        var partes = await db.PartesKit.AsNoTracking().Where(p => p.ProdutoId == kitId).OrderBy(p => p.Ordem).ThenBy(p => p.Id).ToListAsync(ct);
        if (partes.Count == 0) throw new RegraNegocioException("O kit não tem partes cadastradas.");
        var pedidas = escolhidas?.ToHashSet();
        if (pedidas is not null && pedidas.Any(id => partes.All(p => p.Id != id)))
            throw new RegraNegocioException("Há parte escolhida que não pertence a este kit.");

        var entram = new List<ParteKit>();
        foreach (var g in grupos.Where(g => g.ApenasUm))
        {
            var doGrupo = partes.Where(p => p.GrupoParteKitId == g.Id).ToList();
            var marcadas = pedidas is null ? [] : doGrupo.Where(p => pedidas.Contains(p.Id)).ToList();
            if (marcadas.Count == 0) throw new RegraNegocioException($"Escolha uma parte do grupo \"{g.Nome}\".");
            if (marcadas.Count > 1) throw new RegraNegocioException($"O grupo \"{g.Nome}\" aceita só uma parte.");
            entram.Add(marcadas[0]);
        }
        var idsApenasUm = grupos.Where(g => g.ApenasUm).Select(g => (long?)g.Id).ToHashSet();
        foreach (var p in partes.Where(p => p.GrupoParteKitId is null || !idsApenasUm.Contains(p.GrupoParteKitId)))
            if (!p.Opcional || (pedidas?.Contains(p.Id) ?? false)) entram.Add(p);
        entram = [.. entram.OrderBy(p => p.Ordem).ThenBy(p => p.Id)];

        var ids = entram.Select(p => p.ProdutoParteId).Distinct().ToList();
        var produtos = await db.Produtos.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);
        var nomesGrupo = grupos.ToDictionary(g => g.Id, g => g.Nome);
        var itens = new List<ParteItem>();
        var soma = 0m;
        var ordem = 0;
        foreach (var p in entram)
        {
            if (!produtos.TryGetValue(p.ProdutoParteId, out var produto))
                throw new RegraNegocioException("Uma das partes do kit não existe mais. Revise o kit.");
            var preco = (await PrecosProduto.ObterAsync(db, produto.Id, moedaId, ct)).Preco;
            soma += p.Quantidade * preco;
            itens.Add(new ParteItem
            {
                ParteKitId = p.Id, ProdutoId = produto.Id, Nome = produto.Nome, Codigo = produto.Codigo,
                Grupo = p.GrupoParteKitId is { } gid ? nomesGrupo.GetValueOrDefault(gid) : null,
                Quantidade = p.Quantidade, PrecoUnitario = preco, Ordem = ordem++,
            });
        }
        return new EscolhaKit(itens, Math.Round(soma, 2, MidpointRounding.AwayFromZero));
    }

    /// <summary>Texto curto das partes para listas e documentos: "2× Monitor · 1× Teclado".</summary>
    public static string Resumo(IEnumerable<ParteItem> partes)
        => string.Join(" · ", partes.OrderBy(p => p.Ordem).ThenBy(p => p.Id)
            .Select(p => $"{p.Quantidade.ToString("0.####", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}× {p.Nome}"));
}
