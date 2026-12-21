using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Produtos;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public class ItemNegocioServico(AppDbContext db, IFilaAutomacaoPublicador publicador, IFluxoAprovacaoServico fluxos) : IItemNegocioServico
{
    public IQueryable<ItemNegocio> ObterTodos() => db.ItensNegocio.AsNoTracking();

    /// <summary>Total = quantidade × preço × (1 − desconto/100), com 2 casas.</summary>
    public static decimal CalcularTotal(decimal quantidade, decimal preco, decimal descontoPercentual)
        => Math.Round(quantidade * preco * (1 - descontoPercentual / 100m), 2, MidpointRounding.AwayFromZero);

    public async Task<ItemNegocio> CriarAsync(Delta<ItemNegocio> delta, CancellationToken ct = default)
    {
        var alterados = delta.GetChangedPropertyNames().ToHashSet();
        var item = new ItemNegocio { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(item);
        return await CriarItemAsync(item, alterados, null, ct);
    }

    public async Task<ItemNegocio> CriarKitAsync(NovoItemKit dados, CancellationToken ct = default)
    {
        var item = new ItemNegocio { NegocioId = dados.NegocioId, ProdutoId = dados.ProdutoId, Quantidade = dados.Quantidade ?? 1, Desconto = dados.Desconto ?? 0 };
        var alterados = new HashSet<string> { nameof(ItemNegocio.NegocioId), nameof(ItemNegocio.ProdutoId) };
        if (!string.IsNullOrWhiteSpace(dados.Descricao)) { item.Descricao = dados.Descricao; alterados.Add(nameof(ItemNegocio.Descricao)); }
        if (dados.PrecoUnitario is { } preco) { item.PrecoUnitario = preco; alterados.Add(nameof(ItemNegocio.PrecoUnitario)); }
        var produto = await db.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == dados.ProdutoId, ct);
        if (produto is not { EhKit: true }) throw new RegraNegocioException("O produto informado não é um kit.");
        return await CriarItemAsync(item, alterados, dados.Partes ?? [], ct);
    }

    /// <param name="partes">Partes escolhidas do kit (ids de ParteKit). Nulo = padrão do kit (só vale se não há escolha a fazer).</param>
    private async Task<ItemNegocio> CriarItemAsync(ItemNegocio item, HashSet<string> alterados, IReadOnlyCollection<long>? partes, CancellationToken ct)
    {
        item.EmpresaId = db.EmpresaIdAtual;
        if (item.NegocioId <= 0 || !await db.Negocios.AnyAsync(n => n.Id == item.NegocioId, ct))
            throw new RegraNegocioException("O negócio informado não existe.");
        EscolhaKit? escolha = null;
        if (item.ProdutoId is not null)
        {
            var produto = await db.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == item.ProdutoId, ct)
                ?? throw new RegraNegocioException("O produto informado não existe.");
            if (!alterados.Contains(nameof(ItemNegocio.Descricao)) || string.IsNullOrWhiteSpace(item.Descricao))
                item.Descricao = produto.Nome;
            var moeda = await MoedaDoNegocioAsync(item.NegocioId, ct);
            if (produto.EhKit) escolha = await KitsProduto.EscolherAsync(db, produto.Id, partes, moeda, ct);
            if (!alterados.Contains(nameof(ItemNegocio.PrecoUnitario)))
                item.PrecoUnitario = produto.EhKit && produto.PrecoPelasPartes ? escolha!.SomaPartes
                    : (await PrecosProduto.ObterAsync(db, produto.Id, moeda, ct)).Preco;
        }
        if (!alterados.Contains(nameof(ItemNegocio.Ordem)))
        {
            var maxOrdem = await db.ItensNegocio.Where(i => i.NegocioId == item.NegocioId).MaxAsync(i => (int?)i.Ordem, ct);
            item.Ordem = (maxOrdem ?? -1) + 1;
        }
        Validar(item);
        item.Total = CalcularTotal(item.Quantidade, item.PrecoUnitario, item.Desconto);
        db.ItensNegocio.Add(item);
        await db.SaveChangesAsync(ct);
        if (escolha is not null) await GravarPartesAsync(item, escolha, ct);
        // Produto no negócio é filtro das regras de aprovação: entrou produto, a aprovação reabre.
        if (item.ProdutoId is not null) await fluxos.ReabrirAprovacaoNegocioAsync(item.NegocioId, ct);
        return item;
    }

    public async Task<ItemNegocio?> AtualizarAsync(long id, Delta<ItemNegocio> delta, CancellationToken ct = default)
    {
        var item = await db.ItensNegocio.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (item is null) return null;
        var alterados = delta.GetChangedPropertyNames().ToHashSet();
        var negocioId = item.NegocioId;
        var empresaId = item.EmpresaId;
        var produtoAnterior = item.ProdutoId;
        delta.Patch(item);
        item.NegocioId = negocioId; // o item nunca troca de negócio
        item.EmpresaId = empresaId;
        EscolhaKit? escolha = null;
        if (item.ProdutoId is not null && item.ProdutoId != produtoAnterior)
        {
            var produto = await db.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == item.ProdutoId, ct)
                ?? throw new RegraNegocioException("O produto informado não existe.");
            if (!alterados.Contains(nameof(ItemNegocio.Descricao))) item.Descricao = produto.Nome;
            var moeda = await MoedaDoNegocioAsync(negocioId, ct);
            if (produto.EhKit) escolha = await KitsProduto.EscolherAsync(db, produto.Id, null, moeda, ct);
            if (!alterados.Contains(nameof(ItemNegocio.PrecoUnitario)))
                item.PrecoUnitario = produto.EhKit && produto.PrecoPelasPartes ? escolha!.SomaPartes
                    : (await PrecosProduto.ObterAsync(db, produto.Id, moeda, ct)).Preco;
        }
        Validar(item);
        item.Total = CalcularTotal(item.Quantidade, item.PrecoUnitario, item.Desconto);
        if (item.ProdutoId != produtoAnterior)
        {
            // As partes pertenciam ao kit anterior.
            db.PartesItem.RemoveRange(await db.PartesItem.Where(p => p.ItemNegocioId == id).ToListAsync(ct));
        }
        await db.SaveChangesAsync(ct);
        if (escolha is not null) await GravarPartesAsync(item, escolha, ct);
        if (item.ProdutoId != produtoAnterior) await fluxos.ReabrirAprovacaoNegocioAsync(negocioId, ct);
        return item;
    }

    public async Task<bool> RemoverAsync(long id, CancellationToken ct = default)
    {
        var item = await db.ItensNegocio.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (item is null) return false;
        item.Ativo = false;
        await db.SaveChangesAsync(ct);
        if (item.ProdutoId is not null) await fluxos.ReabrirAprovacaoNegocioAsync(item.NegocioId, ct);
        return true;
    }

    public async Task<ItemNegocio?> DefinirPartesAsync(long id, IReadOnlyCollection<long> partes, CancellationToken ct = default)
    {
        var item = await db.ItensNegocio.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (item is null || !await db.Negocios.AnyAsync(n => n.Id == item.NegocioId, ct)) return null;
        var produto = item.ProdutoId is null ? null : await db.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == item.ProdutoId, ct);
        if (produto is not { EhKit: true }) throw new RegraNegocioException("O item não é um kit.");
        var escolha = await KitsProduto.EscolherAsync(db, produto.Id, partes, await MoedaDoNegocioAsync(item.NegocioId, ct), ct);
        db.PartesItem.RemoveRange(await db.PartesItem.Where(p => p.ItemNegocioId == id).ToListAsync(ct));
        if (produto.PrecoPelasPartes)
        {
            item.PrecoUnitario = escolha.SomaPartes;
            item.Total = CalcularTotal(item.Quantidade, item.PrecoUnitario, item.Desconto);
        }
        await db.SaveChangesAsync(ct);
        await GravarPartesAsync(item, escolha, ct);
        return item;
    }

    public async Task<List<ParteItemDto>> ObterPartesAsync(long negocioId, CancellationToken ct = default)
    {
        if (!await db.Negocios.AnyAsync(n => n.Id == negocioId, ct)) throw new KeyNotFoundException($"Negócio {negocioId} não encontrado.");
        return await (from p in db.PartesItem.AsNoTracking()
                      join i in db.ItensNegocio.AsNoTracking() on p.ItemNegocioId equals i.Id
                      where i.NegocioId == negocioId
                      orderby i.Ordem, i.Id, p.Ordem, p.Id
                      select new ParteItemDto(p.Id, i.Id, p.ParteKitId, p.ProdutoId, p.Nome, p.Codigo, p.Grupo, p.Quantidade, p.PrecoUnitario)).ToListAsync(ct);
    }

    private async Task GravarPartesAsync(ItemNegocio item, EscolhaKit escolha, CancellationToken ct)
    {
        foreach (var parte in escolha.Partes)
        {
            parte.EmpresaId = item.EmpresaId;
            parte.ItemNegocioId = item.Id;
            db.PartesItem.Add(parte);
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task<long?> MoedaDoNegocioAsync(long negocioId, CancellationToken ct)
        => await db.Negocios.AsNoTracking().Where(n => n.Id == negocioId).Select(n => n.MoedaId).FirstOrDefaultAsync(ct);

    public async Task ReordenarAsync(long negocioId, IReadOnlyList<long> ids, CancellationToken ct = default)
    {
        if (!await db.Negocios.AnyAsync(n => n.Id == negocioId, ct))
            throw new KeyNotFoundException($"Negócio {negocioId} não encontrado.");
        var itens = await db.ItensNegocio.Where(i => i.NegocioId == negocioId).ToListAsync(ct);
        if (ids.Distinct().Count() != ids.Count)
            throw new RegraNegocioException("A lista de itens para ordenar tem repetidos.");
        var porId = itens.ToDictionary(i => i.Id);
        if (ids.Any(i => !porId.ContainsKey(i)))
            throw new RegraNegocioException("Há itens que não pertencem a este negócio.");
        var ordem = 0;
        foreach (var itemId in ids) porId[itemId].Ordem = ordem++;
        // Itens não citados ficam depois, na ordem em que já estavam
        foreach (var restante in itens.Where(i => !ids.Contains(i.Id)).OrderBy(i => i.Ordem).ThenBy(i => i.Id))
            restante.Ordem = ordem++;
        await db.SaveChangesAsync(ct);
    }

    public async Task<ValorPelosItensDto> AtualizarValorPelosItensAsync(long negocioId, CancellationToken ct = default)
    {
        var negocio = await db.Negocios.FirstOrDefaultAsync(n => n.Id == negocioId, ct)
            ?? throw new KeyNotFoundException($"Negócio {negocioId} não encontrado.");
        var totais = await db.ItensNegocio.AsNoTracking().Where(i => i.NegocioId == negocioId).Select(i => i.Total).ToListAsync(ct);
        if (totais.Count == 0)
            throw new RegraNegocioException("O negócio não tem produtos para somar.");
        negocio.Valor = Math.Round(totais.Sum(), 2, MidpointRounding.AwayFromZero);
        await db.SaveChangesAsync(ct);
        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = negocio.EmpresaId,
            RegistroId = negocio.Id,
            EntidadeAlvo = "Negocio",
            Gatilho = "Editado",
            DisparadoPor = db.UsuarioAtual
        }, ct);
        return new ValorPelosItensDto(negocio.Id, negocio.Valor.Value, negocio.MoedaId, totais.Count);
    }

    public async Task<PrecoSugeridoDto> ObterPrecoSugeridoAsync(long produtoId, long? negocioId, CancellationToken ct = default)
    {
        long? moedaNegocio = null;
        if (negocioId is not null)
            moedaNegocio = await db.Negocios.AsNoTracking().Where(n => n.Id == negocioId).Select(n => n.MoedaId).FirstOrDefaultAsync(ct);
        return await PrecosProduto.ObterAsync(db, produtoId, moedaNegocio, ct);
    }

    private static void Validar(ItemNegocio item)
    {
        item.Descricao = (item.Descricao ?? string.Empty).Trim();
        if (item.Descricao.Length == 0) throw new RegraNegocioException("Informe a descrição do item.");
        if (item.Descricao.Length > 300) throw new RegraNegocioException("A descrição do item pode ter até 300 caracteres.");
        if (item.Quantidade <= 0) throw new RegraNegocioException("A quantidade deve ser maior que zero.");
        if (item.Quantidade > 99_999_999m) throw new RegraNegocioException("Quantidade acima do limite permitido.");
        if (item.PrecoUnitario < 0) throw new RegraNegocioException("O preço não pode ser negativo.");
        if (item.PrecoUnitario > 9_999_999_999m) throw new RegraNegocioException("Preço acima do limite permitido.");
        if (item.Desconto < 0 || item.Desconto > 100) throw new RegraNegocioException("O desconto deve ficar entre 0 e 100%.");
    }
}
