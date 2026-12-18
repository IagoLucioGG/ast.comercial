using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public class ChecklistServico(AppDbContext db) : IChecklistServico
{
    // ===== Configuração de checklists =====

    public IQueryable<ChecklistEtapa> ObterChecklists() => db.ChecklistsEtapa.AsNoTracking();

    public async Task<ChecklistEtapa> CriarChecklistAsync(Delta<ChecklistEtapa> delta, CancellationToken ct = default)
    {
        var alterados = delta.GetChangedPropertyNames().ToHashSet();
        var checklist = new ChecklistEtapa { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(checklist);
        checklist.EmpresaId = db.EmpresaIdAtual;

        if (checklist.EtapaFunilId <= 0 || !await db.EtapasFunil.AnyAsync(e => e.Id == checklist.EtapaFunilId, ct))
            throw new RegraNegocioException("A etapa informada não existe.");
        ValidarChecklist(checklist);

        if (!alterados.Contains(nameof(ChecklistEtapa.Ordem)))
        {
            var max = await db.ChecklistsEtapa.Where(c => c.EtapaFunilId == checklist.EtapaFunilId).MaxAsync(c => (int?)c.Ordem, ct);
            checklist.Ordem = (max ?? -1) + 1;
        }

        db.ChecklistsEtapa.Add(checklist);
        await db.SaveChangesAsync(ct);
        return checklist;
    }

    public async Task<ChecklistEtapa?> AtualizarChecklistAsync(long id, Delta<ChecklistEtapa> delta, CancellationToken ct = default)
    {
        var checklist = await db.ChecklistsEtapa.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (checklist is null) return null;
        var etapaId = checklist.EtapaFunilId;
        var empresaId = checklist.EmpresaId;
        delta.Patch(checklist);
        checklist.EtapaFunilId = etapaId;
        checklist.EmpresaId = empresaId;
        ValidarChecklist(checklist);
        await db.SaveChangesAsync(ct);
        return checklist;
    }

    public async Task<bool> RemoverChecklistAsync(long id, CancellationToken ct = default)
    {
        var checklist = await db.ChecklistsEtapa.Include(c => c.Itens).FirstOrDefaultAsync(c => c.Id == id, ct);
        if (checklist is null) return false;
        checklist.Ativo = false;
        foreach (var item in checklist.Itens) item.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public IQueryable<ItemChecklistEtapa> ObterItens() => db.ItensChecklistEtapa.AsNoTracking();

    public async Task<ItemChecklistEtapa> CriarItemAsync(Delta<ItemChecklistEtapa> delta, CancellationToken ct = default)
    {
        var alterados = delta.GetChangedPropertyNames().ToHashSet();
        var item = new ItemChecklistEtapa { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(item);
        item.EmpresaId = db.EmpresaIdAtual;

        if (item.ChecklistEtapaId <= 0 || !await db.ChecklistsEtapa.AnyAsync(c => c.Id == item.ChecklistEtapaId, ct))
            throw new RegraNegocioException("O checklist informado não existe.");
        ValidarItem(item);
        await ValidarCampoDoItemAsync(item, ct);

        if (!alterados.Contains(nameof(ItemChecklistEtapa.Ordem)))
        {
            var max = await db.ItensChecklistEtapa.Where(i => i.ChecklistEtapaId == item.ChecklistEtapaId).MaxAsync(i => (int?)i.Ordem, ct);
            item.Ordem = (max ?? -1) + 1;
        }

        db.ItensChecklistEtapa.Add(item);
        await db.SaveChangesAsync(ct);
        return item;
    }

    public async Task<ItemChecklistEtapa?> AtualizarItemAsync(long id, Delta<ItemChecklistEtapa> delta, CancellationToken ct = default)
    {
        var item = await db.ItensChecklistEtapa.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (item is null) return null;
        var checklistId = item.ChecklistEtapaId;
        var empresaId = item.EmpresaId;
        delta.Patch(item);
        item.ChecklistEtapaId = checklistId;
        item.EmpresaId = empresaId;
        ValidarItem(item);
        await ValidarCampoDoItemAsync(item, ct);
        await db.SaveChangesAsync(ct);
        return item;
    }

    public async Task<bool> RemoverItemAsync(long id, CancellationToken ct = default)
    {
        var item = await db.ItensChecklistEtapa.FirstOrDefaultAsync(i => i.Id == id, ct);
        if (item is null) return false;
        item.Ativo = false; // respostas já dadas ficam preservadas
        await db.SaveChangesAsync(ct);
        return true;
    }

    // ===== Checklist de um negócio =====

    public async Task<ChecklistAplicavelDto> ObterDoNegocioAsync(long negocioId, CancellationToken ct = default)
    {
        var negocio = await db.Negocios.AsNoTracking().Where(n => n.Id == negocioId)
            .Select(n => new { n.Id, n.EtapaId, EtapaNome = n.Etapa.Nome }).FirstOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException($"Negócio {negocioId} não encontrado.");

        var checklists = await db.ChecklistsEtapa.AsNoTracking()
            .Where(c => c.EtapaFunilId == negocio.EtapaId)
            .OrderBy(c => c.Ordem).ThenBy(c => c.Id)
            .Select(c => new
            {
                c.Id, c.Nome, c.Ordem,
                Itens = c.Itens.Where(i => i.Ativo).OrderBy(i => i.Ordem).ThenBy(i => i.Id)
                    .Select(i => new { i.Id, i.Texto, i.Obrigatorio, i.Ordem, i.CampoId }).ToList()
            })
            .ToListAsync(ct);

        var respostas = await db.RespostasChecklistNegocio.AsNoTracking()
            .Where(r => r.NegocioId == negocioId && r.Concluido)
            .Select(r => new { r.ItemChecklistEtapaId, r.ConcluidoPorUsuarioId, Nome = r.ConcluidoPorUsuario != null ? r.ConcluidoPorUsuario.Nome : null, r.ConcluidoEm })
            .ToListAsync(ct);
        var porItem = respostas.ToDictionary(r => r.ItemChecklistEtapaId);

        var campoIds = checklists.SelectMany(c => c.Itens).Where(i => i.CampoId != null).Select(i => i.CampoId!.Value).Distinct().ToList();
        var (porNegocio, ativos) = await CamposPreenchidosAsync([negocioId], campoIds, ct);
        var preenchidos = porNegocio.GetValueOrDefault(negocioId) ?? [];
        var nomesCampos = campoIds.Count == 0 ? [] : await db.Campos.AsNoTracking()
            .Where(c => campoIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, c => c.Nome, ct);

        var dtos = checklists.Select(c => new ChecklistNegocioDto(c.Id, c.Nome, c.Ordem,
            c.Itens.Select(i =>
            {
                if (i.CampoId is { } campoId && ativos.Contains(campoId))
                    return new ItemChecklistNegocioDto(i.Id, i.Texto, i.Obrigatorio, i.Ordem, preenchidos.Contains(campoId),
                        null, null, null, campoId, nomesCampos.GetValueOrDefault(campoId));
                porItem.TryGetValue(i.Id, out var r);
                return new ItemChecklistNegocioDto(i.Id, i.Texto, i.Obrigatorio, i.Ordem, r is not null,
                    r?.ConcluidoPorUsuarioId, r?.Nome, r?.ConcluidoEm);
            }).ToList())).ToList();

        var todos = dtos.SelectMany(c => c.Itens).ToList();
        return new ChecklistAplicavelDto(negocio.Id, negocio.EtapaId, negocio.EtapaNome,
            todos.Count, todos.Count(i => i.Concluido),
            todos.Count(i => i.Obrigatorio), todos.Count(i => i.Obrigatorio && i.Concluido), dtos);
    }

    public async Task<ChecklistAplicavelDto> MarcarItemAsync(long negocioId, long itemId, bool concluido, CancellationToken ct = default)
    {
        var etapaId = await db.Negocios.AsNoTracking().Where(n => n.Id == negocioId).Select(n => (long?)n.EtapaId).FirstOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException($"Negócio {negocioId} não encontrado.");

        var item = await db.ItensChecklistEtapa.AsNoTracking()
            .Where(i => i.Id == itemId && i.Ativo && i.ChecklistEtapa.Ativo)
            .Select(i => new { i.Id, i.ChecklistEtapa.EtapaFunilId, i.CampoId }).FirstOrDefaultAsync(ct)
            ?? throw new RegraNegocioException("O item do checklist não existe.");
        if (item.EtapaFunilId != etapaId)
            throw new RegraNegocioException("O item não pertence ao checklist da etapa atual do negócio.");
        if (item.CampoId is { } campoId && await db.Campos.AnyAsync(c => c.Id == campoId && c.Ativo, ct))
        {
            var nome = await db.Campos.AsNoTracking().Where(c => c.Id == campoId).Select(c => c.Nome).FirstOrDefaultAsync(ct);
            throw new RegraNegocioException($"Este item é concluído ao preencher o campo \"{nome ?? "ligado ao item"}\" do negócio.");
        }

        var resposta = await db.RespostasChecklistNegocio.FirstOrDefaultAsync(r => r.NegocioId == negocioId && r.ItemChecklistEtapaId == itemId, ct);
        if (resposta is null)
        {
            resposta = new RespostaChecklistNegocio { EmpresaId = db.EmpresaIdAtual, NegocioId = negocioId, ItemChecklistEtapaId = itemId };
            db.RespostasChecklistNegocio.Add(resposta);
        }
        resposta.Concluido = concluido;
        resposta.ConcluidoPorUsuarioId = concluido ? db.UsuarioIdAtual : null;
        resposta.ConcluidoEm = concluido ? DateTime.UtcNow : null;
        await db.SaveChangesAsync(ct);

        return await ObterDoNegocioAsync(negocioId, ct);
    }

    public async Task<List<ProgressoChecklistDto>> ObterProgressoPorFunilAsync(long funilId, CancellationToken ct = default)
    {
        // Itens ativos das etapas do funil
        var itens = await db.ItensChecklistEtapa.AsNoTracking()
            .Where(i => i.Ativo && i.ChecklistEtapa.Ativo && i.ChecklistEtapa.EtapaFunil.FunilId == funilId)
            .Select(i => new { i.Id, i.ChecklistEtapa.EtapaFunilId, i.Obrigatorio, i.CampoId })
            .ToListAsync(ct);
        if (itens.Count == 0) return [];
        var porEtapa = itens.GroupBy(i => i.EtapaFunilId).ToDictionary(g => g.Key, g => g.ToList());
        var etapaIds = porEtapa.Keys.ToList();

        // Negócios abertos nas etapas que têm checklist
        var negocios = await db.Negocios.AsNoTracking()
            .Where(n => n.FunilId == funilId && n.FechadoEm == null && etapaIds.Contains(n.EtapaId))
            .Select(n => new { n.Id, n.EtapaId })
            .ToListAsync(ct);
        if (negocios.Count == 0) return [];
        var negocioIds = negocios.Select(n => n.Id).ToList();

        // Itens marcados à mão e campos preenchidos, por negócio
        var marcados = (await db.RespostasChecklistNegocio.AsNoTracking()
                .Where(r => r.Concluido && negocioIds.Contains(r.NegocioId))
                .Select(r => new { r.NegocioId, r.ItemChecklistEtapaId })
                .ToListAsync(ct))
            .GroupBy(r => r.NegocioId).ToDictionary(g => g.Key, g => g.Select(r => r.ItemChecklistEtapaId).ToHashSet());
        var campoIds = itens.Where(i => i.CampoId != null).Select(i => i.CampoId!.Value).Distinct().ToList();
        var (preenchidos, ativos) = await CamposPreenchidosAsync(negocioIds, campoIds, ct);

        return negocios.Select(n =>
        {
            var doNegocio = porEtapa[n.EtapaId];
            var feitos = marcados.GetValueOrDefault(n.Id) ?? [];
            var campos = preenchidos.GetValueOrDefault(n.Id) ?? [];
            bool Feito(long id, long? campoId) => campoId is { } c && ativos.Contains(c) ? campos.Contains(c) : feitos.Contains(id);
            return new ProgressoChecklistDto(n.Id, doNegocio.Count, doNegocio.Count(i => Feito(i.Id, i.CampoId)),
                doNegocio.Count(i => i.Obrigatorio && !Feito(i.Id, i.CampoId)));
        }).ToList();
    }

    public async Task ValidarObrigatoriosAsync(long negocioId, long etapaId, CancellationToken ct = default)
    {
        var obrigatorios = await db.ItensChecklistEtapa.AsNoTracking()
            .Where(i => i.Ativo && i.Obrigatorio && i.ChecklistEtapa.Ativo && i.ChecklistEtapa.EtapaFunilId == etapaId)
            .OrderBy(i => i.ChecklistEtapa.Ordem).ThenBy(i => i.Ordem).ThenBy(i => i.Id)
            .Select(i => new
            {
                i.Texto, i.CampoId,
                Marcado = db.RespostasChecklistNegocio.Any(r => r.NegocioId == negocioId && r.ItemChecklistEtapaId == i.Id && r.Concluido),
            })
            .ToListAsync(ct);
        if (obrigatorios.Count == 0) return;

        var campoIds = obrigatorios.Where(i => i.CampoId != null).Select(i => i.CampoId!.Value).Distinct().ToList();
        var (porNegocio, ativos) = await CamposPreenchidosAsync([negocioId], campoIds, ct);
        var preenchidos = porNegocio.GetValueOrDefault(negocioId) ?? [];
        var pendentes = obrigatorios
            .Where(i => i.CampoId is { } c && ativos.Contains(c) ? !preenchidos.Contains(c) : !i.Marcado)
            .Select(i => i.Texto).ToList();
        if (pendentes.Count == 0) return;

        var nomeEtapa = await db.EtapasFunil.AsNoTracking().Where(e => e.Id == etapaId).Select(e => e.Nome).FirstOrDefaultAsync(ct) ?? $"#{etapaId}";
        throw new RegraNegocioException($"Conclua os itens obrigatórios da etapa {nomeEtapa}: {string.Join("; ", pendentes)}.");
    }

    /// <summary>
    /// Quais dos campos pedidos estão preenchidos em cada negócio. Campo do sistema: propriedade do negócio com valor;
    /// personalizado: valor ativo e não vazio. Devolve também os campos ainda ativos: item ligado a campo excluído
    /// volta a ser marcado à mão (senão travaria a etapa para sempre).
    /// </summary>
    private async Task<(Dictionary<long, HashSet<long>> Preenchidos, HashSet<long> Ativos)> CamposPreenchidosAsync(
        IReadOnlyCollection<long> negocioIds, IReadOnlyCollection<long> campoIds, CancellationToken ct)
    {
        var resultado = new Dictionary<long, HashSet<long>>();
        if (negocioIds.Count == 0 || campoIds.Count == 0) return (resultado, []);
        var empresaId = db.EmpresaIdAtual;
        var campos = await db.Campos.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.EmpresaId == empresaId && c.Ativo && c.EntidadeAlvo == EntidadeAlvo.Negocio && campoIds.Contains(c.Id))
            .ToListAsync(ct);
        var ativos = campos.Select(c => c.Id).ToHashSet();
        void Marcar(long negocioId, long campoId)
        {
            if (!resultado.TryGetValue(negocioId, out var s)) resultado[negocioId] = s = [];
            s.Add(campoId);
        }

        var personalizados = campos.Where(c => !c.Nativo).ToDictionary(c => c.Id);
        if (personalizados.Count > 0)
        {
            var ids = personalizados.Keys.ToList();
            var valores = await db.ValoresCampo.IgnoreQueryFilters().AsNoTracking()
                .Where(v => v.EmpresaId == empresaId && v.Ativo && v.EntidadeAlvo == EntidadeAlvo.Negocio
                            && negocioIds.Contains(v.RegistroId) && ids.Contains(v.CampoId))
                .ToListAsync(ct);
            foreach (var v in valores)
                if (!Vazio(Infrastructure.Formulas.MontadorContextoFormula.ValorParaFormula(personalizados[v.CampoId].Tipo, v)))
                    Marcar(v.RegistroId, v.CampoId);
        }

        var nativos = campos.Where(c => c.Nativo)
            .Select(c => (c.Id, Prop: typeof(Negocio).GetProperty(ContextoFormula.Apelido(c.Chave, EntidadeAlvo.Negocio))))
            .Where(x => x.Prop is not null).ToList();
        if (nativos.Count > 0)
        {
            var negocios = await db.Negocios.IgnoreQueryFilters().AsNoTracking()
                .Where(n => n.EmpresaId == empresaId && negocioIds.Contains(n.Id)).ToListAsync(ct);
            foreach (var n in negocios)
                foreach (var (id, prop) in nativos)
                    if (!Vazio(prop!.GetValue(n))) Marcar(n.Id, id);
        }
        return (resultado, ativos);

        static bool Vazio(object? v) => v switch
        {
            null => true,
            string s => s.Trim().Length == 0,
            System.Collections.ICollection c => c.Count == 0,
            _ => false,
        };
    }

    /// <summary>Campo ligado ao item: do negócio e ativo. Zero vira "sem campo".</summary>
    private async Task ValidarCampoDoItemAsync(ItemChecklistEtapa item, CancellationToken ct)
    {
        if (item.CampoId is null or 0) { item.CampoId = null; return; }
        if (!await db.Campos.AnyAsync(c => c.Id == item.CampoId && c.Ativo && c.EntidadeAlvo == EntidadeAlvo.Negocio, ct))
            throw new RegraNegocioException("O campo ligado ao item precisa ser um campo ativo do negócio.");
    }

    private static void ValidarChecklist(ChecklistEtapa c)
    {
        c.Nome = (c.Nome ?? string.Empty).Trim();
        if (c.Nome.Length == 0) throw new RegraNegocioException("Informe o nome do checklist.");
        if (c.Nome.Length > 200) throw new RegraNegocioException("O nome do checklist pode ter até 200 caracteres.");
    }

    private static void ValidarItem(ItemChecklistEtapa i)
    {
        i.Texto = (i.Texto ?? string.Empty).Trim();
        if (i.Texto.Length == 0) throw new RegraNegocioException("Informe o texto do item.");
        if (i.Texto.Length > 500) throw new RegraNegocioException("O texto do item pode ter até 500 caracteres.");
    }
}
