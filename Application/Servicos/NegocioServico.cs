using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.EntityFrameworkCore;

using AST.Comercial.Application.Negocios;

namespace AST.Comercial.Application.Servicos;

public class NegocioServico(AppDbContext db, IFilaAutomacaoPublicador publicador, IIntegracaoEventoPublicador integracaoPublicador,
    IChecklistServico checklists, IPermissaoServico permissoes, IFluxoAprovacaoServico fluxos) : INegocioServico
{
    /// <summary>O que as regras de aprovação de negócio olham: mudou, a aprovação reabre.</summary>
    private static (decimal?, long, long?, long, long?) AssinaturaAprovacao(Negocio n)
        => (n.Valor, n.ClienteId, n.ResponsavelId, n.FunilId, n.MoedaId);

    public IQueryable<Negocio> ObterTodos()
        => db.Negocios.AsNoTracking();

    public async Task<Negocio?> ObterPorIdAsync(long id, CancellationToken ct = default)
        => await db.Negocios.AsNoTracking().FirstOrDefaultAsync(n => n.Id == id, ct);

    public async Task<Negocio> CriarAsync(Delta<Negocio> delta, CancellationToken ct = default)
    {
        var negocio = new Negocio();
        delta.Patch(negocio);
        negocio.EmpresaId = db.EmpresaIdAtual;
        negocio.StatusAprovacao = null; // só o fluxo de aprovação muda
        (negocio.EtapaDesde, negocio.PrazoEtapaNotificadoEm) = (default, null); // preenchido ao salvar
        negocio.ResponsavelId ??= db.UsuarioIdAtual;
        await ValidarResponsavelAsync(negocio.ResponsavelId, ct);
        await ValidarContatoPrincipalAsync(negocio, ct);

        // A etapa precisa existir e pertencer ao funil informado
        var etapaValida = await db.EtapasFunil.AnyAsync(e => e.Id == negocio.EtapaId && e.FunilId == negocio.FunilId, ct);
        if (!etapaValida)
            throw new RegraNegocioException("A etapa informada não pertence ao funil selecionado.");
        if (db.FunisOcultosAtual.Contains(negocio.FunilId))
            throw new AcessoNegadoException("Você não tem acesso a este funil.");

        // Sem status informado, assume o status padrão do funil (tipo Aberto)
        if (negocio.StatusId is null)
        {
            var funilNovo = await db.Funis.AsNoTracking().FirstOrDefaultAsync(f => f.Id == negocio.FunilId, ct);
            negocio.StatusId = await StatusPorFunil.PadraoAsync(db, funilNovo, ct);
        }
        else
        {
            var statusInformado = await db.StatusNegocios.AsNoTracking().FirstOrDefaultAsync(s => s.Id == negocio.StatusId, ct)
                ?? throw new RegraNegocioException("O status informado não existe.");
            await StatusPorFunil.GarantirAsync(db, negocio.FunilId, statusInformado, ct);
        }

        db.Negocios.Add(negocio);
        await db.SaveChangesAsync(ct);

        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = negocio.EmpresaId,
            RegistroId = negocio.Id,
            EntidadeAlvo = "Negocio",
            Gatilho = "Criado",
            DisparadoPor = db.UsuarioAtual
        }, ct);

        // Retorna a entidade (tipo do EDM) para o Created() do OData conseguir gerar o Location.
        return negocio;
    }

    public async Task<Negocio?> AtualizarAsync(long id, Delta<Negocio> delta, CancellationToken ct = default)
    {
        var negocio = await db.Negocios.FirstOrDefaultAsync(n => n.Id == id, ct);
        if (negocio is null) return null;

        var etapaAnteriorId = negocio.EtapaId;
        var funilAnteriorId = negocio.FunilId;
        var empresaId = negocio.EmpresaId;
        var responsavelAnteriorId = negocio.ResponsavelId;
        var (contatoAnteriorId, clienteAnteriorId) = (negocio.PessoaContatoId, negocio.ClienteId);
        var (statusAnteriorId, fechadoEmAnterior, motivoAnteriorId) = (negocio.StatusId, negocio.FechadoEm, negocio.MotivoPerdaId);
        var situacaoAnterior = RegrasFechamentoNegocio.Situacao(await ObterTipoStatusAsync(statusAnteriorId, ct), fechadoEmAnterior);
        var (assinaturaAntes, aprovacaoAntes) = (AssinaturaAprovacao(negocio), negocio.StatusAprovacao);
        var (etapaDesdeAntes, prazoNotificadoAntes) = (negocio.EtapaDesde, negocio.PrazoEtapaNotificadoEm);

        delta.Patch(negocio);
        negocio.EmpresaId = empresaId; // o tenant nunca muda via PATCH
        negocio.StatusAprovacao = aprovacaoAntes; // só o fluxo de aprovação muda (solicitar, aprovar, rejeitar)
        (negocio.EtapaDesde, negocio.PrazoEtapaNotificadoEm) = (etapaDesdeAntes, prazoNotificadoAntes); // só a troca de etapa e o varredor do prazo mudam

        // Ganhar, perder e reabrir só pelas ações próprias (regras do funil, automações e envio ao ERP).
        try
        {
            var tipoDepois = negocio.StatusId == statusAnteriorId
                ? situacaoAnterior
                : await ObterTipoStatusAsync(negocio.StatusId, ct);
            var bloqueio = RegrasFechamentoNegocio.ValidarEdicao(
                situacaoAnterior, tipoDepois,
                fechadoEmAnterior, negocio.FechadoEm,
                motivoAnteriorId, negocio.MotivoPerdaId,
                negocio.EtapaId != etapaAnteriorId || negocio.FunilId != funilAnteriorId);
            if (bloqueio is not null) throw new RegraNegocioException(bloqueio);

            if (negocio.StatusId != statusAnteriorId || negocio.FunilId != funilAnteriorId)
                await AjustarStatusAoFunilAsync(negocio, statusAnteriorId, funilAnteriorId, ct);

            if (negocio.MotivoPerdaId != motivoAnteriorId && negocio.MotivoPerdaId is not null
                && !await db.MotivosPerda.AnyAsync(m => m.Id == negocio.MotivoPerdaId, ct))
                throw new RegraNegocioException("O motivo de perda informado não existe.");
        }
        catch { await db.Entry(negocio).ReloadAsync(ct); throw; }

        if (negocio.PessoaContatoId != contatoAnteriorId || negocio.ClienteId != clienteAnteriorId)
        {
            try { await ValidarContatoPrincipalAsync(negocio, ct); }
            catch { await db.Entry(negocio).ReloadAsync(ct); throw; }
        }

        if (negocio.ResponsavelId != responsavelAnteriorId)
        {
            try { await ValidarResponsavelAsync(negocio.ResponsavelId, ct); }
            catch { await db.Entry(negocio).ReloadAsync(ct); throw; }
        }

        var etapaMudou = negocio.EtapaId != etapaAnteriorId;
        if (etapaMudou || negocio.FunilId != funilAnteriorId)
        {
            try
            {
                if (negocio.FunilId != funilAnteriorId) await ValidarRemanejamentoAsync(negocio, funilAnteriorId, ct);
                await ValidarMudancaDeEtapaAsync(negocio, etapaAnteriorId, funilAnteriorId, ct);
                await ValidarChecklistAoSairAsync(negocio, etapaAnteriorId, funilAnteriorId, ct);
            }
            catch
            {
                // Descarta a alteração em memória; nada foi persistido
                await db.Entry(negocio).ReloadAsync(ct);
                throw;
            }
        }

        await db.SaveChangesAsync(ct);
        if (AssinaturaAprovacao(negocio) != assinaturaAntes)
            await fluxos.ReabrirAprovacaoNegocioAsync(negocio.Id, ct);

        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = negocio.EmpresaId,
            RegistroId = negocio.Id,
            EntidadeAlvo = "Negocio",
            Gatilho = "Editado",
            DisparadoPor = db.UsuarioAtual
        }, ct);

        if (etapaMudou)
        {
            var nomes = await db.EtapasFunil.AsNoTracking()
                .Where(e => e.Id == etapaAnteriorId || e.Id == negocio.EtapaId)
                .ToDictionaryAsync(e => e.Id, e => e.Nome, ct);
            var dados = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["EtapaAnteriorId"] = etapaAnteriorId,
                ["EtapaAnterior"] = nomes.GetValueOrDefault(etapaAnteriorId),
                ["EtapaId"] = negocio.EtapaId,
                ["Etapa"] = nomes.GetValueOrDefault(negocio.EtapaId),
                ["FunilId"] = negocio.FunilId,
            });
            await publicador.PublicarEventoAsync(new EventoAutomacao
            {
                EmpresaId = negocio.EmpresaId,
                RegistroId = negocio.Id,
                EntidadeAlvo = "Negocio",
                Gatilho = "EtapaMudou",
                DadosEvento = dados,
                DisparadoPor = db.UsuarioAtual
            }, ct);
        }

        return negocio;
    }

    public async Task<bool> RemoverAsync(long id, CancellationToken ct = default)
    {
        var negocio = await db.Negocios.FirstOrDefaultAsync(n => n.Id == id, ct);
        if (negocio is null) return false;

        negocio.Ativo = false;
        await db.SaveChangesAsync(ct);

        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = negocio.EmpresaId,
            RegistroId = negocio.Id,
            EntidadeAlvo = "Negocio",
            Gatilho = "Removido",
            DisparadoPor = db.UsuarioAtual
        }, ct);

        return true;
    }

    public async Task<IReadOnlyList<string>> ObterPendenciasGanhoAsync(long id, CancellationToken ct = default)
    {
        var negocio = await db.Negocios.AsNoTracking().FirstOrDefaultAsync(n => n.Id == id, ct)
            ?? throw new KeyNotFoundException($"Negócio {id} não encontrado.");
        var funil = await db.Funis.AsNoTracking().FirstOrDefaultAsync(f => f.Id == negocio.FunilId, ct);
        var cliente = await db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == negocio.ClienteId, ct);
        if (funil is null || cliente is null) return [];

        var itens = await db.ItensNegocio.CountAsync(i => i.NegocioId == id, ct);
        var pendencias = ValidadorGanharNegocio.Pendencias(funil, cliente, negocio.PessoaContatoId is not null, itens).ToList();

        if (funil.GanharSomenteUltimaEtapa)
        {
            var ultima = await db.EtapasFunil.AsNoTracking().Where(e => e.FunilId == funil.Id)
                .OrderByDescending(e => e.Ordem).ThenByDescending(e => e.Id).FirstOrDefaultAsync(ct);
            if (ultima is not null && ultima.Id != negocio.EtapaId)
                pendencias.Add($"Este funil só permite ganhar na última etapa (\"{ultima.Nome}\").");
        }

        // Itens obrigatórios do checklist da etapa atual também impedem o ganho.
        try { await checklists.ValidarObrigatoriosAsync(id, negocio.EtapaId, ct); }
        catch (RegraNegocioException ex) { pendencias.Add(ex.Message); }

        // Regra de aprovação de negócio: só ganha depois de aprovado.
        if (await fluxos.PendenciaAprovacaoNegocioAsync(id, ct) is { } aprovacao) pendencias.Add(aprovacao.Mensagem);

        return pendencias;
    }

    public async Task GanharAsync(long id, CancellationToken ct = default)
    {
        var negocio = await db.Negocios.FirstOrDefaultAsync(n => n.Id == id, ct)
            ?? throw new KeyNotFoundException($"Negócio {id} não encontrado.");

        var bloqueio = RegrasFechamentoNegocio.ValidarGanhar(await ObterSituacaoAsync(negocio, ct));
        if (bloqueio is not null) throw new RegraNegocioException(bloqueio);
        await ExigirPermissaoDoFunilAsync(negocio.FunilId, ganhar: true, ct);

        var pendencias = await ObterPendenciasGanhoAsync(id, ct);
        if (pendencias.Count > 0)
            throw new RegraNegocioException("Não é possível ganhar este negócio. " + string.Join(" ", pendencias));

        negocio.FechadoEm = DateTime.UtcNow;
        negocio.MotivoPerdaId = null;
        negocio.StatusId = await ObterStatusPorTipoAsync(TipoStatusNegocio.Ganho, negocio.StatusId, ct);
        await db.SaveChangesAsync(ct);

        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = negocio.EmpresaId,
            RegistroId = negocio.Id,
            EntidadeAlvo = "Negocio",
            Gatilho = "StatusMudou",
            DisparadoPor = db.UsuarioAtual
        }, ct);

        await integracaoPublicador.PublicarEventoSaidaAsync("NegocioGanho", Domain.Entidades.EntidadeAlvo.Negocio, negocio.Id, negocio.EmpresaId, ct);
    }

    public async Task PerderAsync(long id, long? motivoPerdaId = null, CancellationToken ct = default)
    {
        var negocio = await db.Negocios.FirstOrDefaultAsync(n => n.Id == id, ct)
            ?? throw new KeyNotFoundException($"Negócio {id} não encontrado.");
        await ExigirPermissaoDoFunilAsync(negocio.FunilId, ganhar: false, ct);
        var exigeMotivo = await db.Funis.AsNoTracking()
            .Where(f => f.Id == negocio.FunilId).Select(f => f.ExigirMotivoAoPerder).FirstOrDefaultAsync(ct);
        var bloqueio = RegrasFechamentoNegocio.ValidarPerder(await ObterSituacaoAsync(negocio, ct), motivoPerdaId, exigeMotivo);
        if (bloqueio is not null) throw new RegraNegocioException(bloqueio);
        if (motivoPerdaId is not null)
        {
            var motivo = await db.MotivosPerda.AsNoTracking().FirstOrDefaultAsync(m => m.Id == motivoPerdaId, ct)
                ?? throw new RegraNegocioException("O motivo de perda informado não existe.");
            if (!motivo.ValeParaFunil(negocio.FunilId))
                throw new RegraNegocioException($"O motivo \"{motivo.Nome}\" não vale para o funil deste negócio.");
        }
        negocio.FechadoEm = DateTime.UtcNow;
        negocio.MotivoPerdaId = motivoPerdaId;
        negocio.StatusId = await ObterStatusPorTipoAsync(TipoStatusNegocio.Perdido, negocio.StatusId, ct);
        await db.SaveChangesAsync(ct);

        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = negocio.EmpresaId,
            RegistroId = negocio.Id,
            EntidadeAlvo = "Negocio",
            Gatilho = "StatusMudou",
            DisparadoPor = db.UsuarioAtual
        }, ct);
    }

    /// <summary>Funil com "pode ganhar" ou "pode perder" desligado recusa a ação (tela, API e automações passam por aqui).</summary>
    private async Task ExigirPermissaoDoFunilAsync(long funilId, bool ganhar, CancellationToken ct)
    {
        var funil = await db.Funis.AsNoTracking().Where(f => f.Id == funilId)
            .Select(f => new { f.Nome, f.PodeGanhar, f.PodePerder }).FirstOrDefaultAsync(ct);
        var bloqueio = RegrasFechamentoNegocio.ValidarPermissaoDoFunil(funil?.Nome, funil?.PodeGanhar ?? true, funil?.PodePerder ?? true, ganhar);
        if (bloqueio is not null) throw new RegraNegocioException(bloqueio);
    }

    public async Task ReabrirAsync(long id, CancellationToken ct = default)
    {
        var negocio = await db.Negocios.FirstOrDefaultAsync(n => n.Id == id, ct)
            ?? throw new KeyNotFoundException($"Negócio {id} não encontrado.");
        var bloqueio = RegrasFechamentoNegocio.ValidarReabrir(await ObterSituacaoAsync(negocio, ct));
        if (bloqueio is not null) throw new RegraNegocioException(bloqueio);
        negocio.FechadoEm = null;
        negocio.MotivoPerdaId = null;
        var funilDoNegocio = await db.Funis.AsNoTracking().FirstOrDefaultAsync(f => f.Id == negocio.FunilId, ct);
        negocio.StatusId = await StatusPorFunil.PadraoAsync(db, funilDoNegocio, ct) ?? negocio.StatusId;
        await db.SaveChangesAsync(ct);

        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = negocio.EmpresaId,
            RegistroId = negocio.Id,
            EntidadeAlvo = "Negocio",
            Gatilho = "StatusMudou",
            DisparadoPor = db.UsuarioAtual
        }, ct);
    }

    /// <summary>
    /// Bloqueia o avanço (ou a troca de funil) quando a etapa ATUAL tem itens obrigatórios de checklist não concluídos.
    /// Voltar para uma etapa anterior (mesmo funil) não é bloqueado. Lança RegraNegocioException (HTTP 422).
    /// </summary>
    private async Task ValidarChecklistAoSairAsync(Negocio negocio, long etapaAnteriorId, long funilAnteriorId, CancellationToken ct)
    {
        if (negocio.EtapaId == etapaAnteriorId && negocio.FunilId == funilAnteriorId) return;
        if (negocio.FunilId == funilAnteriorId)
        {
            var ordens = await db.EtapasFunil.AsNoTracking()
                .Where(e => e.Id == etapaAnteriorId || e.Id == negocio.EtapaId)
                .ToDictionaryAsync(e => e.Id, e => e.Ordem, ct);
            if (ordens.TryGetValue(etapaAnteriorId, out var atual) && ordens.TryGetValue(negocio.EtapaId, out var destino) && destino <= atual)
                return;
        }
        await checklists.ValidarObrigatoriosAsync(negocio.Id, etapaAnteriorId, ct);
    }

    /// <summary>O contato principal precisa existir e pertencer ao cliente do negócio.</summary>
    private async Task ValidarContatoPrincipalAsync(Negocio negocio, CancellationToken ct)
    {
        if (negocio.PessoaContatoId is null) return;
        var pertence = await db.PessoasContato.AnyAsync(p => p.Id == negocio.PessoaContatoId && p.ClienteId == negocio.ClienteId, ct);
        if (!pertence)
            throw new RegraNegocioException("O contato informado não existe ou não pertence ao cliente do negócio.");
    }

    /// <summary>O responsável precisa ser um usuário ativo da mesma empresa (filtro global do EF).</summary>
    private async Task ValidarResponsavelAsync(long? responsavelId, CancellationToken ct)
    {
        if (responsavelId is null) return;
        if (!await db.Usuarios.AnyAsync(u => u.Id == responsavelId, ct))
            throw new RegraNegocioException("O responsável informado não existe.");
    }

    private async Task<TipoStatusNegocio?> ObterTipoStatusAsync(long? statusId, CancellationToken ct)
    {
        if (statusId is null) return null;
        return await db.StatusNegocios.AsNoTracking()
            .Where(s => s.Id == statusId)
            .Select(s => (TipoStatusNegocio?)s.TipoBase).FirstOrDefaultAsync(ct);
    }

    private async Task<TipoStatusNegocio> ObterSituacaoAsync(Negocio negocio, CancellationToken ct)
        => RegrasFechamentoNegocio.Situacao(await ObterTipoStatusAsync(negocio.StatusId, ct), negocio.FechadoEm);

    /// <summary>
    /// Status de andamento do negócio frente ao funil de destino: um status novo precisa ser do funil (422 se não for);
    /// ao remanejar para outro funil, troca para o padrão do novo funil quando o atual não existe lá.
    /// </summary>
    private async Task AjustarStatusAoFunilAsync(Negocio negocio, long? statusAnteriorId, long funilAnteriorId, CancellationToken ct)
    {
        var funil = await db.Funis.AsNoTracking().FirstOrDefaultAsync(f => f.Id == negocio.FunilId, ct);
        if (funil is null || !StatusPorFunil.TemConfiguracao(funil)) return;
        if (negocio.StatusId is null) return;
        var status = await db.StatusNegocios.AsNoTracking().FirstOrDefaultAsync(s => s.Id == negocio.StatusId, ct)
            ?? throw new RegraNegocioException("O status informado não existe.");
        if (StatusPorFunil.Permite(funil, status)) return;
        if (negocio.StatusId == statusAnteriorId && negocio.FunilId != funilAnteriorId)
        {
            negocio.StatusId = await StatusPorFunil.PadraoAsync(db, funil, ct) ?? negocio.StatusId;
            return;
        }
        throw new RegraNegocioException($"O status \"{status.Nome}\" não está disponível no funil \"{funil.Nome}\".");
    }

    /// <summary>Status do tipo pedido (preferindo o padrão); se não existir, mantém o atual.</summary>
    private async Task<long?> ObterStatusPorTipoAsync(TipoStatusNegocio tipo, long? atual, CancellationToken ct)
    {
        var id = await db.StatusNegocios.AsNoTracking()
            .Where(s => s.TipoBase == tipo)
            .OrderByDescending(s => s.Padrao).ThenBy(s => s.Ordem)
            .Select(s => (long?)s.Id).FirstOrDefaultAsync(ct);
        return id ?? atual;
    }

    /// <summary>
    /// Valida a troca de etapa conforme as regras do funil. Lança RegraNegocioException (HTTP 422).
    /// "Etapa já alcançada" = etapa atual do negócio antes da mudança (o modelo não guarda histórico de etapas).
    /// - ProibirRetornoEtapa: destino com Ordem menor que a da etapa atual é proibido.
    /// - ExigirTodasEtapas: só pode avançar para a etapa imediatamente seguinte (menor Ordem maior que a atual).
    /// Mudança de funil só exige que a etapa pertença ao novo funil (as regras valem dentro do mesmo funil).
    /// </summary>
    private async Task ValidarMudancaDeEtapaAsync(Negocio negocio, long etapaAnteriorId, long funilAnteriorId, CancellationToken ct)
    {
        var destino = await db.EtapasFunil.AsNoTracking().FirstOrDefaultAsync(e => e.Id == negocio.EtapaId, ct);
        if (destino is null || destino.FunilId != negocio.FunilId)
            throw new RegraNegocioException("A etapa informada não pertence ao funil selecionado.");

        if (negocio.FunilId != funilAnteriorId || negocio.EtapaId == etapaAnteriorId) return;

        var funil = await db.Funis.AsNoTracking().FirstOrDefaultAsync(f => f.Id == negocio.FunilId, ct);
        if (funil is null || (!funil.ProibirRetornoEtapa && !funil.ExigirTodasEtapas)) return;

        var atual = await db.EtapasFunil.AsNoTracking().FirstOrDefaultAsync(e => e.Id == etapaAnteriorId, ct);
        if (atual is null) return;

        if (funil.ProibirRetornoEtapa && destino.Ordem < atual.Ordem)
            throw new RegraNegocioException(
                $"Este funil não permite retornar o negócio para uma etapa anterior (de \"{atual.Nome}\" para \"{destino.Nome}\").");

        if (funil.ExigirTodasEtapas && destino.Ordem > atual.Ordem)
        {
            var proximaOrdem = await db.EtapasFunil.AsNoTracking()
                .Where(e => e.FunilId == funil.Id && e.Ordem > atual.Ordem)
                .MinAsync(e => (int?)e.Ordem, ct);
            if (destino.Ordem != proximaOrdem)
                throw new RegraNegocioException(
                    $"Este funil exige passar por todas as etapas: não é possível pular de \"{atual.Nome}\" para \"{destino.Nome}\".");
        }
    }

    public IQueryable<StatusNegocio> ObterStatus()
        => db.StatusNegocios.AsNoTracking();

    public async Task<StatusNegocio> CriarStatusAsync(Delta<StatusNegocio> delta, CancellationToken ct = default)
    {
        var entidade = new StatusNegocio { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        db.StatusNegocios.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<StatusNegocio?> AtualizarStatusAsync(long id, Delta<StatusNegocio> delta, CancellationToken ct = default)
    {
        var entidade = await db.StatusNegocios.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return null;
        delta.Patch(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverStatusAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.StatusNegocios.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public IQueryable<MotivoPerda> ObterMotivosPerda()
        => db.MotivosPerda.AsNoTracking();

    public async Task<MotivoPerda> CriarMotivoPerdaAsync(Delta<MotivoPerda> delta, CancellationToken ct = default)
    {
        var entidade = new MotivoPerda { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        db.MotivosPerda.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<MotivoPerda?> AtualizarMotivoPerdaAsync(long id, Delta<MotivoPerda> delta, CancellationToken ct = default)
    {
        var entidade = await db.MotivosPerda.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return null;
        delta.Patch(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverMotivoPerdaAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.MotivosPerda.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Funis do seletor do kanban: os restritos que o usuário não pode ver ficam de fora.</summary>
    public IQueryable<Funil> ObterFunis()
    {
        var ocultos = db.FunisOcultosAtual;
        return db.Funis.AsNoTracking().Where(f => !ocultos.Contains(f.Id));
    }

    /// <summary>
    /// Remanejamento (negócio indo para outro funil): o perfil precisa da permissão "remanejar" (o administrador
    /// sempre pode), o funil de origem precisa permitir o destino e o destino precisa ser visível para o usuário.
    /// </summary>
    private async Task ValidarRemanejamentoAsync(Negocio negocio, long funilAnteriorId, CancellationToken ct)
    {
        if (db.PerfilAtual is { } perfil && perfil != PerfilUsuario.Administrador && db.PerfilAcessoIdAtual is { } perfilId)
        {
            var matriz = await permissoes.ObterMatrizAsync(db.EmpresaIdAtual, perfilId, ct);
            if (!matriz.TryGetValue(Domain.Autorizacao.CatalogoEntidades.Negocio, out var p) || !p.Remanejar)
                throw new AcessoNegadoException("Seu perfil não pode remanejar negócios para outro funil.");
        }
        if (db.FunisOcultosAtual.Contains(negocio.FunilId))
            throw new AcessoNegadoException("Você não tem acesso ao funil de destino.");

        var origem = await db.Funis.AsNoTracking().FirstOrDefaultAsync(f => f.Id == funilAnteriorId, ct);
        if (origem is null) return;
        if (origem.Remanejamento == ModoRemanejamento.Nenhum)
            throw new RegraNegocioException($"O funil \"{origem.Nome}\" não permite remanejar negócios para outro funil.");
        if (origem.Remanejamento == ModoRemanejamento.Lista && !origem.FunisDestino.Contains(negocio.FunilId))
        {
            var destinos = origem.FunisDestino;
            var nomes = await db.Funis.AsNoTracking().Where(f => destinos.Contains(f.Id)).OrderBy(f => f.Ordem).Select(f => f.Nome).ToListAsync(ct);
            throw new RegraNegocioException(
                $"O funil \"{origem.Nome}\" só permite remanejar negócios para: {string.Join(", ", nomes)}.");
        }
    }

    public IQueryable<EtapaFunil> ObterEtapas()
        => db.EtapasFunil.AsNoTracking();
}

