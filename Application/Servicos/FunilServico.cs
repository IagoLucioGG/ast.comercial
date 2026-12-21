using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Negocios;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public class FunilServico(AppDbContext db, IFilaAutomacaoPublicador publicador, IPermissaoServico permissoes) : IFunilServico
{
    // Retorna a entidade (e não DTO) para casar com o EDM "Funis" e permitir $expand/$select/$count.
    // Funis restritos que o usuário não pode ver ficam de fora (o administrador vê todos).
    public IQueryable<Funil> ObterTodos()
    {
        var ocultos = db.FunisOcultosAtual;
        return db.Funis.AsNoTracking().Where(f => !ocultos.Contains(f.Id));
    }

    public async Task<Funil?> ObterPorIdAsync(long id, CancellationToken ct = default)
        => await db.Funis.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, ct);

    public async Task<Funil> CriarAsync(Delta<Funil> delta, CancellationToken ct = default)
    {
        var alterados = delta.GetChangedPropertyNames().ToHashSet();
        var funil = new Funil { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(funil);
        funil.EmpresaId = db.EmpresaIdAtual;
        ValidarNomeFunil(funil);
        await ValidarAcessoERemanejamentoAsync(funil, ct);
        await ValidarStatusNegocioAsync(funil, ct);
        await ValidarCamposCardAsync(funil, ct);
        if (!alterados.Contains(nameof(Funil.Ordem)))
            funil.Ordem = ((await db.Funis.MaxAsync(f => (int?)f.Ordem, ct)) ?? -1) + 1;

        db.Funis.Add(funil);
        await db.SaveChangesAsync(ct);
        permissoes.InvalidarEmpresa(db.EmpresaIdAtual); // quem vê o funil entra no contexto do usuário (em cache)

        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = funil.EmpresaId,
            RegistroId = funil.Id,
            EntidadeAlvo = "Funil",
            Gatilho = "Criado",
            DisparadoPor = db.UsuarioAtual
        }, ct);

        return funil;
    }

    public async Task<Funil?> AtualizarAsync(long id, Delta<Funil> delta, CancellationToken ct = default)
    {
        var funil = await db.Funis.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (funil is null) return null;

        var empresaId = funil.EmpresaId;
        delta.Patch(funil);
        funil.EmpresaId = empresaId;
        ValidarNomeFunil(funil);
        await ValidarAcessoERemanejamentoAsync(funil, ct);
        await ValidarStatusNegocioAsync(funil, ct);
        await ValidarCamposCardAsync(funil, ct);
        await db.SaveChangesAsync(ct);
        permissoes.InvalidarEmpresa(db.EmpresaIdAtual);

        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = funil.EmpresaId,
            RegistroId = funil.Id,
            EntidadeAlvo = "Funil",
            Gatilho = "Editado",
            DisparadoPor = db.UsuarioAtual
        }, ct);

        return funil;
    }

    public async Task<bool> RemoverAsync(long id, CancellationToken ct = default)
    {
        var funil = await db.Funis.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (funil is null) return false;

        var abertos = await db.Negocios.CountAsync(n => n.FunilId == id && n.FechadoEm == null, ct);
        if (abertos > 0)
            throw new RegraNegocioException(
                $"Não é possível arquivar o funil \"{funil.Nome}\": há {abertos} negócio(s) aberto(s). Mova, ganhe ou perca esses negócios antes.");

        funil.Ativo = false;
        await db.SaveChangesAsync(ct);

        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = funil.EmpresaId,
            RegistroId = funil.Id,
            EntidadeAlvo = "Funil",
            Gatilho = "Removido",
            DisparadoPor = db.UsuarioAtual
        }, ct);

        return true;
    }

    public IQueryable<EtapaFunil> ObterEtapas(long funilId)
        => db.EtapasFunil.AsNoTracking().Where(e => e.FunilId == funilId);

    public async Task<EtapaFunil> CriarEtapaAsync(long funilId, Delta<EtapaFunil> delta, CancellationToken ct = default)
    {
        var funilExiste = await db.Funis.AnyAsync(f => f.Id == funilId, ct);
        if (!funilExiste) throw new KeyNotFoundException($"Funil {funilId} não encontrado.");

        var alterados = delta.GetChangedPropertyNames().ToHashSet();
        var etapa = new EtapaFunil();
        delta.Patch(etapa);
        etapa.FunilId = funilId;
        etapa.EmpresaId = db.EmpresaIdAtual;
        ValidarEtapa(etapa);
        if (!alterados.Contains(nameof(EtapaFunil.Ordem)))
            etapa.Ordem = ((await db.EtapasFunil.Where(e => e.FunilId == funilId).MaxAsync(e => (int?)e.Ordem, ct)) ?? -1) + 1;

        db.EtapasFunil.Add(etapa);
        await db.SaveChangesAsync(ct);

        return etapa;
    }

    public async Task<EtapaFunil?> AtualizarEtapaAsync(long funilId, long etapaId, Delta<EtapaFunil> delta, CancellationToken ct = default)
    {
        var etapa = await db.EtapasFunil.FirstOrDefaultAsync(e => e.Id == etapaId && e.FunilId == funilId, ct);
        if (etapa is null) return null;

        var empresaId = etapa.EmpresaId;
        delta.Patch(etapa);
        etapa.FunilId = funilId; // a etapa não troca de funil
        etapa.EmpresaId = empresaId;
        ValidarEtapa(etapa);

        await db.SaveChangesAsync(ct);
        return etapa;
    }

    public async Task<bool> RemoverEtapaAsync(long funilId, long etapaId, CancellationToken ct = default)
    {
        var etapa = await db.EtapasFunil.FirstOrDefaultAsync(e => e.Id == etapaId && e.FunilId == funilId, ct);
        if (etapa is null) return false;

        var abertos = await db.Negocios.CountAsync(n => n.EtapaId == etapaId && n.FechadoEm == null, ct);
        if (abertos > 0)
            throw new RegraNegocioException(
                $"Não é possível remover a etapa \"{etapa.Nome}\": há {abertos} negócio(s) aberto(s) nela. Mova esses negócios para outra etapa antes.");

        etapa.Ativo = false; // inativa (os negócios fechados mantêm o vínculo)
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task ReordenarEtapasAsync(long funilId, IReadOnlyList<long> ids, CancellationToken ct = default)
    {
        if (!await db.Funis.AnyAsync(f => f.Id == funilId, ct))
            throw new KeyNotFoundException($"Funil {funilId} não encontrado.");
        if (ids.Distinct().Count() != ids.Count)
            throw new RegraNegocioException("A lista de etapas para ordenar tem repetidas.");

        var etapas = await db.EtapasFunil.Where(e => e.FunilId == funilId).ToListAsync(ct);
        var porId = etapas.ToDictionary(e => e.Id);
        if (ids.Any(i => !porId.ContainsKey(i)))
            throw new RegraNegocioException("Há etapas que não pertencem a este funil.");

        var ordem = 0;
        foreach (var id in ids) porId[id].Ordem = ordem++;
        foreach (var restante in etapas.Where(e => !ids.Contains(e.Id)).OrderBy(e => e.Ordem).ThenBy(e => e.Id))
            restante.Ordem = ordem++;

        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<StatusFunilDto>?> ObterStatusNegocioAsync(long funilId, CancellationToken ct = default)
    {
        var funil = await ObterTodos().FirstOrDefaultAsync(f => f.Id == funilId, ct);
        if (funil is null) return null;
        var todos = await db.StatusNegocios.AsNoTracking().OrderBy(s => s.Ordem).ThenBy(s => s.Id).ToListAsync(ct);
        var padrao = StatusPorFunil.PadraoConfigurado(funil);
        IEnumerable<StatusNegocio> andamento = todos.Where(s => s.TipoBase == TipoStatusNegocio.Aberto);
        if (StatusPorFunil.TemConfiguracao(funil))
            andamento = funil.StatusNegocioIds.Select(id => todos.FirstOrDefault(s => s.Id == id && s.TipoBase == TipoStatusNegocio.Aberto)).OfType<StatusNegocio>();
        var lista = andamento.ToList();
        var resultado = new List<StatusFunilDto>();
        foreach (var s in lista)
            resultado.Add(new StatusFunilDto(s.Id, s.Nome, s.Cor, s.TipoBase.ToString(), resultado.Count, padrao is null ? s.Padrao : s.Id == padrao));
        foreach (var s in todos.Where(s => s.TipoBase != TipoStatusNegocio.Aberto))
            resultado.Add(new StatusFunilDto(s.Id, s.Nome, s.Cor, s.TipoBase.ToString(), resultado.Count, false));
        return resultado;
    }

    /// <summary>
    /// Listas de acesso e de funis de destino: sem repetidos, só com registros ativos da empresa.
    /// Remanejar "para alguns funis" exige ao menos um destino.
    /// </summary>
    private async Task ValidarAcessoERemanejamentoAsync(Funil funil, CancellationToken ct)
    {
        funil.UsuariosPermitidos = [.. funil.UsuariosPermitidos.Distinct()];
        funil.EquipesPermitidas = [.. funil.EquipesPermitidas.Distinct()];
        funil.PerfisPermitidos = [.. funil.PerfisPermitidos.Distinct()];
        funil.FunisDestino = [.. funil.FunisDestino.Where(id => id != funil.Id).Distinct()];

        var usuarios = funil.UsuariosPermitidos;
        if (usuarios.Count > 0 && await db.Usuarios.CountAsync(u => usuarios.Contains(u.Id), ct) != usuarios.Count)
            throw new RegraNegocioException("Algum usuário informado em \"quem pode ver\" não existe ou está inativo.");
        var equipes = funil.EquipesPermitidas;
        if (equipes.Count > 0 && await db.Equipes.CountAsync(e => equipes.Contains(e.Id), ct) != equipes.Count)
            throw new RegraNegocioException("Alguma equipe informada em \"quem pode ver\" não existe.");
        var perfis = funil.PerfisPermitidos;
        if (perfis.Count > 0 && await db.PerfisAcesso.CountAsync(p => perfis.Contains(p.Id), ct) != perfis.Count)
            throw new RegraNegocioException("Algum perfil informado em \"quem pode ver\" não existe.");

        foreach (var (formId, rotulo) in new[] { (funil.FormularioId, "do negócio"), (funil.FormularioRapidoId, "rápido") })
            if (formId is { } f && !await db.Formularios.AnyAsync(x => x.Id == f && x.EntidadeAlvo == EntidadeAlvo.Negocio, ct))
                throw new RegraNegocioException($"O formulário {rotulo} escolhido não existe ou não é de negócio.");

        if (funil.Remanejamento != ModoRemanejamento.Lista) { funil.FunisDestino = []; return; }
        var destinos = funil.FunisDestino;
        if (destinos.Count == 0)
            throw new RegraNegocioException("Escolha ao menos um funil de destino para o remanejamento.");
        if (await db.Funis.CountAsync(f => destinos.Contains(f.Id), ct) != destinos.Count)
            throw new RegraNegocioException("Algum funil de destino informado não existe.");
    }

    /// <summary>
    /// Status de andamento do funil: só os do tipo Aberto, sem repetidos e existentes. Lista vazia = sem configuração
    /// (aceita todos). O padrão precisa estar na lista; sem padrão informado, vale o primeiro da lista.
    /// </summary>
    private async Task ValidarStatusNegocioAsync(Funil funil, CancellationToken ct)
    {
        funil.StatusNegocioIds = [.. funil.StatusNegocioIds.Distinct()];
        var ids = funil.StatusNegocioIds;
        if (ids.Count == 0) { funil.StatusNegocioPadraoId = null; return; }
        var abertos = await db.StatusNegocios.CountAsync(s => ids.Contains(s.Id) && s.TipoBase == TipoStatusNegocio.Aberto, ct);
        if (abertos != ids.Count)
            throw new RegraNegocioException("Escolha apenas status de andamento existentes. Ganho e Perdido valem em todos os funis.");
        if (funil.StatusNegocioPadraoId is null) funil.StatusNegocioPadraoId = ids[0];
        else if (!ids.Contains(funil.StatusNegocioPadraoId.Value))
            throw new RegraNegocioException("O status padrão do funil precisa estar entre os status escolhidos.");
    }

    /// <summary>
    /// Campos do card do kanban: sem repetidos nem em branco, até <see cref="CamposCardFunil.Maximo"/>, cada um do sistema
    /// ou "campo:{id}" de um campo personalizado (não nativo) de negócio. Lista vazia = card padrão.
    /// </summary>
    private async Task ValidarCamposCardAsync(Funil funil, CancellationToken ct)
    {
        var chaves = (funil.CamposCard ?? []).Select(c => (c ?? "").Trim()).Where(c => c.Length > 0).Distinct().ToList();
        funil.CamposCard = chaves;
        if (chaves.Count > CamposCardFunil.Maximo)
            throw new RegraNegocioException($"O card do kanban aceita até {CamposCardFunil.Maximo} campos.");
        var ids = new List<long>();
        foreach (var chave in chaves)
        {
            if (CamposCardFunil.DoSistema.Contains(chave)) continue;
            if (CamposCardFunil.IdDoCampo(chave) is { } id) { ids.Add(id); continue; }
            throw new RegraNegocioException($"Campo do card desconhecido: \"{chave}\".");
        }
        if (ids.Count > 0 && await db.Campos.CountAsync(c => ids.Contains(c.Id) && c.EntidadeAlvo == EntidadeAlvo.Negocio && !c.Nativo, ct) != ids.Count)
            throw new RegraNegocioException("Algum campo escolhido para o card não existe ou não é um campo personalizado de negócio.");
    }
    private static void ValidarNomeFunil(Funil funil)
    {
        if (!funil.PermiteKanban && !funil.PermiteTabela)
            throw new RegraNegocioException("Marque ao menos uma visualização do funil (Kanban ou Tabela).");
        funil.Nome = (funil.Nome ?? string.Empty).Trim();
        if (funil.Nome.Length == 0) throw new RegraNegocioException("Informe o nome do funil.");
        if (funil.Nome.Length > 200) throw new RegraNegocioException("O nome do funil pode ter até 200 caracteres.");
        AparenciaFunil.Validar(funil);
    }

    private static void ValidarEtapa(EtapaFunil etapa)
    {
        etapa.Nome = (etapa.Nome ?? string.Empty).Trim();
        if (etapa.Nome.Length == 0) throw new RegraNegocioException("Informe o nome da etapa.");
        if (etapa.Nome.Length > 200) throw new RegraNegocioException("O nome da etapa pode ter até 200 caracteres.");
        if (etapa.DiasParaExpirar is < 0) throw new RegraNegocioException("Os dias para expirar não podem ser negativos.");
    }
}
