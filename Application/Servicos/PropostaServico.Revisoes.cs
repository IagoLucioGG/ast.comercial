using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Propostas;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Duplicar (número novo) e revisar (mesmo número, revisão seguinte). As duas copiam o conteúdo inteiro da proposta.
/// </summary>
public partial class PropostaServico
{
    // ---------------- Duplicar ----------------

    /// <summary>
    /// Cópia com número novo (revisão 1): condições, itens, seções, parcelas, documento e campos personalizados.
    /// Não copia aprovação, compartilhamento nem resposta do cliente. Com <paramref name="negocioId"/>, vai para outro negócio.
    /// </summary>
    public async Task<Proposta> DuplicarAsync(long id, long? negocioId, CancellationToken ct = default)
    {
        var origem = await db.Propostas.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException($"Proposta {id} não encontrada.");
        if (origem.IsTemplate) throw new RegraNegocioException("Modelos não são duplicados por aqui.");

        var copia = CopiarCabecalho(origem);
        copia.Titulo = Truncar($"Cópia de {origem.Titulo}".Trim(), 300);
        copia.ResponsavelId = db.UsuarioIdAtual ?? origem.ResponsavelId;
        copia.Revisao = 1;
        if (negocioId is { } outro && outro != origem.NegocioId)
        {
            var cliente = await db.Negocios.AsNoTracking().Where(n => n.Id == outro).Select(n => (long?)n.ClienteId).FirstOrDefaultAsync(ct)
                ?? throw new RegraNegocioException("O negócio de destino não existe.");
            copia.NegocioId = outro;
            if (cliente != copia.ClienteId) { copia.ClienteId = cliente; copia.PessoaContatoId = null; }
        }
        await ValidarVinculosAsync(copia, ct, origem.ModeloDocumentoId);
        (copia.Numero, copia.Prefixo) = await AlocarNumeroAsync(copia.Tipo, ct);

        await using (var transacao = await db.Database.BeginTransactionAsync(ct))
        {
            db.Propostas.Add(copia);
            await db.SaveChangesAsync(ct);
            await CopiarConteudoAsync(id, copia, ct);
            await transacao.CommitAsync(ct);
        }

        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = copia.EmpresaId, RegistroId = copia.Id, EntidadeAlvo = "Proposta", Gatilho = "PropostaCriada", DisparadoPor = db.UsuarioAtual,
        }, ct);
        await fluxos.AvaliarPropostaAsync(copia.Id, ct);
        return copia;
    }

    // ---------------- Revisões ----------------

    /// <summary>
    /// Nova revisão (PRO-252-1 → PRO-252-2) a partir da revisão atual, com todo o conteúdo dela. A nova passa a valer:
    /// as anteriores ficam só para consulta, a aprovação em andamento da anterior é cancelada e o link dela deixa de
    /// aceitar resposta. A nova nasce sem aprovação, sem link e aguardando resposta.
    /// </summary>
    public async Task<Proposta> RevisarAsync(long id, CancellationToken ct = default)
    {
        var origem = await db.Propostas.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException($"Proposta {id} não encontrada.");
        if (origem.IsTemplate || origem.Numero is null) throw new RegraNegocioException("Modelos de proposta não têm revisões.");
        await RevisoesProposta.ExigirUltimaAsync(db, origem, ct);

        Proposta nova;
        await using (var transacao = await db.Database.BeginTransactionAsync(ct))
        {
            // Trava por número de proposta: duas revisões ao mesmo tempo passam a ser feitas uma depois da outra.
            // Depois da trava, confere de novo se a origem ainda é a revisão atual (a primeira acabou de criar a nova).
            var chaveTrava = $"revisao-proposta:{origem.EmpresaId}:{origem.Tipo}:{origem.Numero}";
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({chaveTrava}, 0))", ct);
            origem = await db.Propostas.AsNoTracking().FirstAsync(p => p.Id == id, ct);
            await RevisoesProposta.ExigirUltimaAsync(db, origem, ct);

            // Inclui as revisões excluídas: o índice único (número + revisão) vale para elas também.
            var maior = await MesmoNumero(origem).MaxAsync(p => p.Revisao, ct) ?? 1;
            nova = CopiarCabecalho(origem);
            (nova.Titulo, nova.ResponsavelId, nova.Numero, nova.Prefixo, nova.Revisao) =
                (origem.Titulo, origem.ResponsavelId, origem.Numero, origem.Prefixo, maior + 1);

            db.Propostas.Add(nova);
            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException)
            {
                // Duas revisões ao mesmo tempo: o índice único barra a segunda.
                db.Entry(nova).State = EntityState.Detached;
                throw new ConflitoNegocioException("Outra revisão desta proposta acabou de ser criada. Atualize a página.");
            }
            await CopiarConteudoAsync(id, nova, ct);

            foreach (var anterior in await MesmoNumero(origem).Where(p => p.Id != nova.Id).ToListAsync(ct))
                (anterior.UltimaRevisao, anterior.UltimaRevisaoId) = (false, nova.Id);
            await db.SaveChangesAsync(ct);
            await fluxos.CancelarAprovacaoPorRevisaoAsync(id, CodigoProposta.De(nova), ct);
            await transacao.CommitAsync(ct);
        }

        await fluxos.AvaliarPropostaAsync(nova.Id, ct);
        return nova;
    }

    /// <summary>Todas as revisões do mesmo número (a mais nova primeiro), com a que vale marcada.</summary>
    public async Task<List<RevisaoPropostaDto>?> ListarRevisoesAsync(long id, CancellationToken ct = default)
    {
        var p = await db.Propostas.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return null;
        var q = p.IsTemplate || p.Numero is null
            ? db.Propostas.AsNoTracking().Where(x => x.Id == id)
            : db.Propostas.AsNoTracking().Where(x => x.Tipo == p.Tipo && x.Numero == p.Numero && !x.IsTemplate);
        var lista = await q.OrderByDescending(x => x.Revisao).ThenByDescending(x => x.Id)
            .Select(x => new
            {
                x.Id, x.Revisao, x.Prefixo, x.Tipo, x.Numero, x.Titulo, x.Valor, x.MoedaId, x.StatusAprovacao, x.StatusResposta,
                x.Compartilhada, x.CriadoEm, x.UltimaRevisao,
                Responsavel = db.Usuarios.Where(u => u.Id == x.ResponsavelId).Select(u => u.Nome).FirstOrDefault(),
            }).ToListAsync(ct);
        return lista.Select(x => new RevisaoPropostaDto(
            x.Id, x.Revisao ?? 1, CodigoProposta.Montar(x.Prefixo, x.Tipo, x.Numero ?? x.Id, x.Revisao), x.Titulo, x.Valor, x.MoedaId,
            x.StatusAprovacao?.ToString(), x.StatusResposta.ToString(), x.Compartilhada, x.CriadoEm, x.Responsavel, x.UltimaRevisao)).ToList();
    }

    /// <summary>Revisões do mesmo número na empresa, inclusive excluídas (rastreadas).</summary>
    private IQueryable<Proposta> MesmoNumero(Proposta p)
        => db.Propostas.IgnoreQueryFilters()
            .Where(x => x.EmpresaId == p.EmpresaId && x.Tipo == p.Tipo && x.Numero == p.Numero && !x.IsTemplate);

    private async Task<bool> TemOutrasRevisoesAsync(Proposta p, int? numero, CancellationToken ct)
        => (p.Revisao ?? 1) > 1 || await db.Propostas.IgnoreQueryFilters().AnyAsync(x => x.EmpresaId == p.EmpresaId && x.Id != p.Id
            && x.Tipo == p.Tipo && x.Numero == numero && !x.IsTemplate, ct);

    /// <summary>
    /// Excluir a revisão atual devolve a vez à anterior (que volta a valer). Revisão antiga não é excluída:
    /// ela é o histórico do que foi enviado.
    /// </summary>
    private async Task DevolverParaRevisaoAnteriorAsync(Proposta excluida, CancellationToken ct)
    {
        if (excluida.IsTemplate || excluida.Numero is null) return;
        var grupo = await MesmoNumero(excluida).Where(x => x.Id != excluida.Id).ToListAsync(ct);
        var anterior = grupo.Where(x => x.Ativo).OrderByDescending(x => x.Revisao).ThenByDescending(x => x.Id).FirstOrDefault();
        if (anterior is null) return;
        (anterior.UltimaRevisao, anterior.UltimaRevisaoId) = (true, null);
        foreach (var x in grupo.Where(x => x.Id != anterior.Id)) (x.UltimaRevisao, x.UltimaRevisaoId) = (false, anterior.Id);
        (excluida.UltimaRevisao, excluida.UltimaRevisaoId) = (false, anterior.Id);
    }

    // ---------------- Cópia do conteúdo ----------------

    /// <summary>Cabeçalho, condições e documento; sem número, aprovação, link nem resposta (cada cópia nasce limpa).</summary>
    private Proposta CopiarCabecalho(Proposta origem) => new()
    {
        EmpresaId = db.EmpresaIdAtual, Tipo = origem.Tipo, Titulo = origem.Titulo, Descricao = origem.Descricao, Observacoes = origem.Observacoes,
        Data = DateTime.UtcNow, DataExpiracao = origem.DataExpiracao > DateTime.UtcNow ? origem.DataExpiracao : null,
        Valor = origem.Valor, Desconto = origem.Desconto, CustoFrete = origem.CustoFrete, ModalFrete = origem.ModalFrete,
        NumeroParcelas = origem.NumeroParcelas, PrazoEntrega = origem.PrazoEntrega, FormaPagamento = origem.FormaPagamento,
        MoedaId = origem.MoedaId, ClienteId = origem.ClienteId, NegocioId = origem.NegocioId, PessoaContatoId = origem.PessoaContatoId,
        ModeloDocumentoId = origem.ModeloDocumentoId, ResponsavelId = origem.ResponsavelId,
        CodigoFonteHeader = origem.CodigoFonteHeader, AlturaHeader = origem.AlturaHeader, CodigoFonteFooter = origem.CodigoFonteFooter,
        AlturaFooter = origem.AlturaFooter, CodigoFonteBody = origem.CodigoFonteBody, CodigoFontePreview = origem.CodigoFontePreview,
        CodigoFonteCapa = origem.CodigoFonteCapa, DocumentoGeradoEm = origem.DocumentoGeradoEm, TemCapa = origem.TemCapa, TemPaginacao = origem.TemPaginacao,
        MargemSuperior = origem.MargemSuperior, MargemInferior = origem.MargemInferior, MargemLateral = origem.MargemLateral,
        UltimaRevisao = true,
    };

    /// <summary>Seções, itens (com a seção remapeada), parcelas e campos personalizados da proposta e dos itens.</summary>
    private async Task CopiarConteudoAsync(long origemId, Proposta destino, CancellationToken ct)
    {
        var secoes = await db.SecoesProposta.AsNoTracking().Where(s => s.PropostaId == origemId).OrderBy(s => s.Ordem).ToListAsync(ct);
        var novaSecao = new Dictionary<long, SecaoProposta>();
        foreach (var s in secoes)
        {
            var ns = new SecaoProposta { EmpresaId = destino.EmpresaId, PropostaId = destino.Id, Nome = s.Nome, Ordem = s.Ordem, SubTotal = s.SubTotal };
            db.SecoesProposta.Add(ns);
            novaSecao[s.Id] = ns;
        }
        await db.SaveChangesAsync(ct);

        var itens = await db.ItensProposta.AsNoTracking().Where(i => i.PropostaId == origemId).OrderBy(i => i.Ordem).ToListAsync(ct);
        var novoItem = new Dictionary<long, ItemProposta>();
        var idsItensOrigem = itens.Select(x => x.Id).ToList();
        var partesDosItens = (await db.PartesItem.AsNoTracking().Where(x => x.ItemPropostaId != null && idsItensOrigem.Contains(x.ItemPropostaId.Value)).ToListAsync(ct))
            .GroupBy(x => x.ItemPropostaId!.Value).ToDictionary(g => g.Key, g => g.ToList());
        foreach (var i in itens)
        {
            var ni = new ItemProposta
            {
                EmpresaId = destino.EmpresaId, PropostaId = destino.Id, SecaoId = i.SecaoId is { } sid && novaSecao.TryGetValue(sid, out var s) ? s.Id : null,
                ProdutoId = i.ProdutoId, ProdutoNome = i.ProdutoNome, ProdutoCodigo = i.ProdutoCodigo, Quantidade = i.Quantidade,
                PrecoUnitario = i.PrecoUnitario, Desconto = i.Desconto, Total = i.Total, Ordem = i.Ordem, MoedaId = i.MoedaId,
            };
            db.ItensProposta.Add(ni);
            novoItem[i.Id] = ni;
        }
        foreach (var pa in await db.ParcelasProposta.AsNoTracking().Where(x => x.PropostaId == origemId).ToListAsync(ct))
            db.ParcelasProposta.Add(new ParcelaProposta
            {
                EmpresaId = destino.EmpresaId, PropostaId = destino.Id, Numero = pa.Numero, DataVencimento = pa.DataVencimento,
                Valor = pa.Valor, Percentual = pa.Percentual, Descricao = pa.Descricao,
            });
        await db.SaveChangesAsync(ct);

        // Partes escolhidas dos kits vão junto, como estavam.
        foreach (var (antigo, novo) in novoItem)
            foreach (var pt in partesDosItens.GetValueOrDefault(antigo) ?? [])
                db.PartesItem.Add(new ParteItem
                {
                    EmpresaId = destino.EmpresaId, ItemPropostaId = novo.Id, ParteKitId = pt.ParteKitId, ProdutoId = pt.ProdutoId, Nome = pt.Nome,
                    Codigo = pt.Codigo, Grupo = pt.Grupo, Quantidade = pt.Quantidade, PrecoUnitario = pt.PrecoUnitario, Ordem = pt.Ordem,
                });
        var mapa = new Dictionary<(EntidadeAlvo, long), long> { [(EntidadeAlvo.Proposta, origemId)] = destino.Id };
        foreach (var (antigo, novo) in novoItem) mapa[(EntidadeAlvo.ItemProposta, antigo)] = novo.Id;
        var registros = mapa.Keys.Select(k => k.Item2).ToList();
        // Rastreados: o Clone dos valores atuais precisa da entrada no ChangeTracker (os originais não são alterados).
        var valores = await db.ValoresCampo
            .Where(v => (v.EntidadeAlvo == EntidadeAlvo.Proposta || v.EntidadeAlvo == EntidadeAlvo.ItemProposta) && registros.Contains(v.RegistroId))
            .ToListAsync(ct);
        foreach (var v in valores)
        {
            if (!mapa.TryGetValue((v.EntidadeAlvo, v.RegistroId), out var novoRegistro)) continue;
            var nv = db.Entry(v).CurrentValues.Clone().ToObject() as ValorCampo ?? throw new InvalidOperationException();
            nv.Id = 0;
            nv.RegistroId = novoRegistro;
            nv.CriadoEm = DateTime.UtcNow;
            nv.AtualizadoEm = null;
            db.ValoresCampo.Add(nv);
        }
        await db.SaveChangesAsync(ct);
    }
}
