using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Campos;

/// <summary>
/// Opções dos campos Lista/MultiLista: uso nos valores, renomeação refletida nos valores e cópia das listas de opções
/// compartilhadas para os campos que as usam. Os valores guardam o id da <see cref="OpcaoCampo"/> do próprio campo;
/// por isso a lista compartilhada é copiada para cada campo (ligada pelo ItemListaOpcoesId) e mudar a lista atualiza todos.
/// </summary>
public static class OpcoesCampoSincronia
{
    /// <summary>Algum valor ativo usa a opção?</summary>
    public static Task<bool> EmUsoAsync(AppDbContext db, long campoId, long opcaoId, CancellationToken ct)
        => db.ValoresCampo.AnyAsync(v => v.CampoId == campoId && v.Ativo && (v.OpcaoValorId == opcaoId || v.OpcoesValorIds.Contains(opcaoId)), ct);

    /// <summary>Os valores guardam o nome da opção (fórmulas e exportações): acompanha a renomeação.</summary>
    public static async Task RenomearNosValoresAsync(AppDbContext db, long campoId, long opcaoId, string novoRotulo, CancellationToken ct)
    {
        await db.ValoresCampo.Where(v => v.OpcaoValorId == opcaoId).ExecuteUpdateAsync(s => s.SetProperty(v => v.OpcaoValorNome, novoRotulo), ct);
        // MultiLista: refaz a lista de nomes dos valores que têm a opção.
        var multi = await db.ValoresCampo.Where(v => v.CampoId == campoId && v.OpcoesValorIds.Contains(opcaoId)).ToListAsync(ct);
        if (multi.Count == 0) return;
        var rotulos = await db.OpcoesCampo.Where(o => o.CampoId == campoId).ToDictionaryAsync(o => o.Id, o => o.Rotulo, ct);
        foreach (var v in multi)
            v.ValorTextoGrande = ConversorValorCampo.RotulosJson(v.OpcoesValorIds.Where(rotulos.ContainsKey).Select(o => rotulos[o]));
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Todos os campos ativos que usam a lista.</summary>
    public static Task<List<Campo>> CamposDaListaAsync(AppDbContext db, long listaId, CancellationToken ct)
        => db.Campos.Where(c => c.ListaOpcoesId == listaId).ToListAsync(ct);

    /// <summary>Atualiza as opções de todos os campos que usam a lista.</summary>
    public static async Task SincronizarListaAsync(AppDbContext db, long listaId, CancellationToken ct)
    {
        foreach (var campo in await CamposDaListaAsync(db, listaId, ct))
            await SincronizarCampoAsync(db, campo, ct);
    }

    /// <summary>
    /// Deixa as opções do campo iguais aos itens da lista dele: cria o que falta, atualiza nome, ordem, cor e inatividade,
    /// e retira o que saiu da lista (inativa se algum valor usa, apaga se não). Opções próprias do campo com o mesmo nome
    /// de um item passam a seguir o item (os valores já gravados continuam valendo).
    /// </summary>
    public static async Task SincronizarCampoAsync(AppDbContext db, Campo campo, CancellationToken ct)
    {
        if (campo.ListaOpcoesId is not { } listaId) return;
        var itens = await db.ItensListaOpcoes.Where(i => i.ListaOpcoesId == listaId).ToListAsync(ct);
        var opcoes = await db.OpcoesCampo.Where(o => o.CampoId == campo.Id).ToListAsync(ct);
        var casadas = new HashSet<long>();
        var renomeadas = new List<OpcaoCampo>();

        foreach (var item in itens)
        {
            var opcao = opcoes.FirstOrDefault(o => o.ItemListaOpcoesId == item.Id)
                ?? opcoes.FirstOrDefault(o => o.ItemListaOpcoesId is null && !casadas.Contains(o.Id) && string.Equals(o.Rotulo, item.Rotulo, StringComparison.OrdinalIgnoreCase));
            if (opcao is null)
            {
                opcao = new OpcaoCampo { EmpresaId = campo.EmpresaId, CampoId = campo.Id };
                db.OpcoesCampo.Add(opcao);
                opcoes.Add(opcao);
            }
            else
            {
                casadas.Add(opcao.Id);
                if (opcao.Id != 0 && opcao.Rotulo != item.Rotulo) renomeadas.Add(opcao);
            }
            opcao.ItemListaOpcoesId = item.Id;
            opcao.Rotulo = item.Rotulo;
            opcao.Valor = item.Rotulo;
            opcao.Ordem = item.Ordem;
            opcao.Cor = item.Cor;
            opcao.Inativa = item.Inativo;
        }

        var itemIds = itens.Select(i => i.Id).ToHashSet();
        foreach (var opcao in opcoes.Where(o => o.Id != 0 && !casadas.Contains(o.Id) && !(o.ItemListaOpcoesId is { } vinc && itemIds.Contains(vinc))))
        {
            // Saiu da lista (ou era própria e não tem item correspondente).
            if (await EmUsoAsync(db, campo.Id, opcao.Id, ct)) { opcao.Inativa = true; opcao.ItemListaOpcoesId = null; }
            else opcao.Ativo = false;
        }
        await db.SaveChangesAsync(ct);
        foreach (var o in renomeadas) await RenomearNosValoresAsync(db, campo.Id, o.Id, o.Rotulo, ct);
    }

    /// <summary>Campo deixou de usar a lista: as opções ficam como opções próprias do campo (os valores não mudam).</summary>
    public static async Task DesligarListaAsync(AppDbContext db, Campo campo, CancellationToken ct)
    {
        var opcoes = await db.OpcoesCampo.Where(o => o.CampoId == campo.Id && o.ItemListaOpcoesId != null).ToListAsync(ct);
        foreach (var o in opcoes) o.ItemListaOpcoesId = null;
        if (opcoes.Count > 0) await db.SaveChangesAsync(ct);
    }
}
