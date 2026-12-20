using AST.Comercial.Application.Produtos;
using AST.Comercial.Application.Propostas;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>Kit na proposta: <c>Partes</c> são ids de ParteKit escolhidos (vazio = padrão do kit, se não houver escolha a fazer).</summary>
public record NovoItemKitProposta(long PropostaId, long ProdutoId, double? Quantidade, double? Desconto, long? SecaoId, int? Ordem, decimal? PrecoUnitario, List<long>? Partes);

/// <summary>Itens de proposta que são kits: escolha das partes e preço (do kit ou soma das partes, com lista de preço).</summary>
public partial class PropostaServico
{
    public async Task<ItemProposta> CriarKitAsync(NovoItemKitProposta dados, CancellationToken ct = default)
    {
        await RevisoesProposta.ExigirUltimaAsync(db, dados.PropostaId, ct);
        var proposta = await db.Propostas.AsNoTracking().FirstOrDefaultAsync(p => p.Id == dados.PropostaId, ct)
            ?? throw new RegraNegocioException("A proposta informada não existe.");
        var produto = await db.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == dados.ProdutoId, ct)
            ?? throw new RegraNegocioException("O produto informado não existe.");
        if (!produto.EhKit) throw new RegraNegocioException("O produto informado não é um kit.");
        var quantidade = dados.Quantidade ?? 1;
        var desconto = dados.Desconto ?? 0;
        if (quantidade <= 0) throw new RegraNegocioException("A quantidade deve ser maior que zero.");
        if (desconto < 0 || desconto > 100) throw new RegraNegocioException("O desconto deve ficar entre 0 e 100%.");
        var escolha = await KitsProduto.EscolherAsync(db, produto.Id, dados.Partes ?? [], proposta.MoedaId, ct);
        var preco = dados.PrecoUnitario
            ?? (produto.PrecoPelasPartes ? escolha.SomaPartes : (await PrecosProduto.ObterAsync(db, produto.Id, proposta.MoedaId, ct)).Preco);
        if (preco < 0) throw new RegraNegocioException("O preço não pode ser negativo.");
        var ordem = dados.Ordem ?? ((await db.ItensProposta.Where(i => i.PropostaId == dados.PropostaId).MaxAsync(i => (int?)i.Ordem, ct) ?? 0) + 1);
        var item = new ItemProposta
        {
            EmpresaId = db.EmpresaIdAtual, PropostaId = dados.PropostaId, SecaoId = dados.SecaoId, ProdutoId = produto.Id,
            ProdutoNome = produto.Nome, ProdutoCodigo = produto.Codigo, Quantidade = quantidade, PrecoUnitario = preco, Desconto = desconto,
            Ordem = ordem, MoedaId = proposta.MoedaId,
        };
        item.Total = TotalDoItem(item);
        db.ItensProposta.Add(item);
        await db.SaveChangesAsync(ct);
        await GravarPartesAsync(item, escolha, ct);
        await fluxos.AvaliarPropostaAsync(item.PropostaId, ct);
        return item;
    }

    public async Task<ItemProposta?> DefinirPartesKitAsync(long id, IReadOnlyCollection<long> partes, CancellationToken ct = default)
    {
        var item = await db.ItensProposta.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (item is null || !await db.Propostas.AnyAsync(p => p.Id == item.PropostaId, ct)) return null;
        await RevisoesProposta.ExigirUltimaAsync(db, item.PropostaId, ct);
        var produto = item.ProdutoId is null ? null : await db.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == item.ProdutoId, ct);
        if (produto is not { EhKit: true }) throw new RegraNegocioException("O item não é um kit.");
        var moeda = await db.Propostas.AsNoTracking().Where(p => p.Id == item.PropostaId).Select(p => p.MoedaId).FirstOrDefaultAsync(ct);
        var escolha = await KitsProduto.EscolherAsync(db, produto.Id, partes, moeda, ct);
        db.PartesItem.RemoveRange(await db.PartesItem.Where(p => p.ItemPropostaId == id).ToListAsync(ct));
        if (produto.PrecoPelasPartes)
        {
            item.PrecoUnitario = escolha.SomaPartes;
            item.Total = TotalDoItem(item);
        }
        await db.SaveChangesAsync(ct);
        await GravarPartesAsync(item, escolha, ct);
        await fluxos.AvaliarPropostaAsync(item.PropostaId, ct);
        return item;
    }

    public async Task<List<Produtos.ParteItemDto>> ObterPartesKitAsync(long propostaId, CancellationToken ct = default)
    {
        if (!await db.Propostas.AnyAsync(p => p.Id == propostaId, ct)) throw new KeyNotFoundException($"Proposta {propostaId} não encontrada.");
        return await (from p in db.PartesItem.AsNoTracking()
                      join i in db.ItensProposta.AsNoTracking() on p.ItemPropostaId equals i.Id
                      where i.PropostaId == propostaId
                      orderby i.Ordem, i.Id, p.Ordem, p.Id
                      select new Produtos.ParteItemDto(p.Id, i.Id, p.ParteKitId, p.ProdutoId, p.Nome, p.Codigo, p.Grupo, p.Quantidade, p.PrecoUnitario)).ToListAsync(ct);
    }

    private async Task GravarPartesAsync(ItemProposta item, EscolhaKit escolha, CancellationToken ct)
    {
        foreach (var parte in escolha.Partes)
        {
            parte.EmpresaId = item.EmpresaId;
            parte.ItemPropostaId = item.Id;
            db.PartesItem.Add(parte);
        }
        await db.SaveChangesAsync(ct);
    }

    private static decimal TotalDoItem(ItemProposta i)
    {
        var fator = 1m - (decimal)(i.Desconto ?? 0) / 100m;
        if (fator < 0m) fator = 0m;
        return Arredondar((decimal)(i.Quantidade ?? 0) * (i.PrecoUnitario ?? 0m) * fator);
    }
}
