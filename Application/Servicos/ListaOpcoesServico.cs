using AST.Comercial.Application.Campos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public class ListaOpcoesServico(AppDbContext db) : IListaOpcoesServico
{
    private const int MaximoItens = 500;

    public async Task<List<ListaOpcoesDto>> ListarAsync(CancellationToken ct = default)
    {
        var listas = await db.ListasOpcoes.AsNoTracking().Include(l => l.Itens).OrderBy(l => l.Nome).ToListAsync(ct);
        var dtos = new List<ListaOpcoesDto>();
        foreach (var l in listas) dtos.Add(await ParaDtoAsync(l, ct));
        return dtos;
    }

    public async Task<ListaOpcoesDto?> ObterAsync(long id, CancellationToken ct = default)
    {
        var lista = await db.ListasOpcoes.AsNoTracking().Include(l => l.Itens).FirstOrDefaultAsync(l => l.Id == id, ct);
        return lista is null ? null : await ParaDtoAsync(lista, ct);
    }

    private async Task<ListaOpcoesDto> ParaDtoAsync(ListaOpcoes l, CancellationToken ct)
    {
        var itemIds = l.Itens.Select(i => i.Id).ToList();
        // Opções (nos campos) copiadas dos itens que algum valor usa.
        var copias = await db.OpcoesCampo.AsNoTracking().Where(o => o.ItemListaOpcoesId != null && itemIds.Contains(o.ItemListaOpcoesId.Value))
            .Select(o => new { o.Id, o.CampoId, Item = o.ItemListaOpcoesId!.Value }).ToListAsync(ct);
        var emUso = new HashSet<long>();
        foreach (var c in copias)
            if (await OpcoesCampoSincronia.EmUsoAsync(db, c.CampoId, c.Id, ct)) emUso.Add(c.Item);
        var campos = await db.Campos.AsNoTracking().Where(c => c.ListaOpcoesId == l.Id).OrderBy(c => c.Nome)
            .Select(c => new CampoDaListaDto(c.Id, c.Nome, c.EntidadeAlvo.ToString())).ToListAsync(ct);
        var itens = l.Itens.OrderBy(i => i.Ordem).ThenBy(i => i.Id)
            .Select(i => new ItemListaOpcoesDto(i.Id, i.Rotulo, i.Ordem, i.Cor, i.Inativo, emUso.Contains(i.Id))).ToList();
        return new ListaOpcoesDto(l.Id, l.Nome, l.Descricao, itens, campos);
    }

    public async Task<ListaOpcoesDto> CriarAsync(ListaOpcoesRequest corpo, CancellationToken ct = default)
    {
        var lista = new ListaOpcoes { EmpresaId = db.EmpresaIdAtual };
        await AplicarCabecalhoAsync(lista, corpo, ct);
        db.ListasOpcoes.Add(lista);
        AplicarItensNovos(lista, corpo.Itens);
        await db.SaveChangesAsync(ct);
        return (await ObterAsync(lista.Id, ct))!;
    }

    public async Task<ListaOpcoesDto?> AtualizarAsync(long id, ListaOpcoesRequest corpo, CancellationToken ct = default)
    {
        var lista = await db.ListasOpcoes.Include(l => l.Itens).FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lista is null) return null;
        await AplicarCabecalhoAsync(lista, corpo, ct);

        var pedidos = ValidarItens(corpo.Itens);
        var existentes = lista.Itens.ToDictionary(i => i.Id);
        var mantidos = new HashSet<long>();
        foreach (var p in pedidos)
        {
            if (p.Id is { } itemId)
            {
                if (!existentes.TryGetValue(itemId, out var item)) throw new RegraNegocioException("Um dos itens da lista não existe mais. Recarregue a tela.");
                mantidos.Add(itemId);
                (item.Rotulo, item.Ordem, item.Cor, item.Inativo) = (p.Rotulo!.Trim(), p.Ordem ?? item.Ordem, LimparCor(p.Cor), p.Inativo);
            }
            else
                lista.Itens.Add(new ItemListaOpcoes { EmpresaId = lista.EmpresaId, Rotulo = p.Rotulo!.Trim(), Ordem = p.Ordem ?? 0, Cor = LimparCor(p.Cor), Inativo = p.Inativo });
        }
        // Item que saiu da lista: em uso só deixa de poder ser escolhido (valores antigos continuam mostrados); sem uso, é apagado.
        foreach (var item in existentes.Values.Where(i => !mantidos.Contains(i.Id)))
        {
            var copias = await db.OpcoesCampo.AsNoTracking().Where(o => o.ItemListaOpcoesId == item.Id).Select(o => new { o.Id, o.CampoId }).ToListAsync(ct);
            var usado = false;
            foreach (var c in copias) usado |= await OpcoesCampoSincronia.EmUsoAsync(db, c.CampoId, c.Id, ct);
            if (usado) item.Inativo = true;
            else item.Ativo = false;
        }
        await db.SaveChangesAsync(ct);
        await OpcoesCampoSincronia.SincronizarListaAsync(db, lista.Id, ct);
        return await ObterAsync(id, ct);
    }

    public async Task<bool> RemoverAsync(long id, CancellationToken ct = default)
    {
        var lista = await db.ListasOpcoes.Include(l => l.Itens).FirstOrDefaultAsync(l => l.Id == id, ct);
        if (lista is null) return false;
        var campos = await db.Campos.AsNoTracking().Where(c => c.ListaOpcoesId == id).Select(c => c.Nome).ToListAsync(ct);
        if (campos.Count > 0)
            throw new RegraNegocioException($"Esta lista é usada por {(campos.Count == 1 ? "um campo" : campos.Count + " campos")}: {string.Join(", ", campos.Take(5))}{(campos.Count > 5 ? "..." : "")}. Troque a lista desses campos antes de excluir.");
        lista.Ativo = false;
        foreach (var i in lista.Itens) i.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    private async Task AplicarCabecalhoAsync(ListaOpcoes lista, ListaOpcoesRequest corpo, CancellationToken ct)
    {
        var nome = (corpo.Nome ?? "").Trim();
        if (nome.Length == 0) throw new RegraNegocioException("Informe o nome da lista.");
        if (nome.Length > 200) throw new RegraNegocioException("O nome da lista pode ter até 200 caracteres.");
        var descricao = string.IsNullOrWhiteSpace(corpo.Descricao) ? null : corpo.Descricao.Trim();
        if (descricao is { Length: > 500 }) throw new RegraNegocioException("A descrição pode ter até 500 caracteres.");
        var minusculo = nome.ToLower();
        if (await db.ListasOpcoes.AnyAsync(l => l.Id != lista.Id && l.Nome.ToLower() == minusculo, ct))
            throw new RegraNegocioException("Já existe uma lista com esse nome.");
        (lista.Nome, lista.Descricao) = (nome, descricao);
    }

    private static void AplicarItensNovos(ListaOpcoes lista, List<ItemListaOpcoesRequest>? itens)
    {
        foreach (var p in ValidarItens(itens))
            lista.Itens.Add(new ItemListaOpcoes { EmpresaId = lista.EmpresaId, Rotulo = p.Rotulo!.Trim(), Ordem = p.Ordem ?? 0, Cor = LimparCor(p.Cor), Inativo = p.Inativo });
    }

    private static List<ItemListaOpcoesRequest> ValidarItens(List<ItemListaOpcoesRequest>? itens)
    {
        itens ??= [];
        if (itens.Count > MaximoItens) throw new RegraNegocioException($"A lista aceita até {MaximoItens} itens.");
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < itens.Count; i++)
        {
            var rotulo = (itens[i].Rotulo ?? "").Trim();
            if (rotulo.Length == 0) throw new RegraNegocioException("Todo item da lista precisa de um nome.");
            if (rotulo.Length > 200) throw new RegraNegocioException("O nome do item pode ter até 200 caracteres.");
            if (!vistos.Add(rotulo)) throw new RegraNegocioException($"O item \"{rotulo}\" está repetido.");
            // Sem ordem informada, vale a posição na lista enviada.
            itens[i] = itens[i] with { Ordem = itens[i].Ordem ?? i };
        }
        return itens;
    }

    private static string? LimparCor(string? cor) => string.IsNullOrWhiteSpace(cor) ? null : cor.Trim()[..Math.Min(20, cor.Trim().Length)];
}
