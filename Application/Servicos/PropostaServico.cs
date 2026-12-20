using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Propostas;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public partial class PropostaServico(
    AppDbContext db, IFilaAutomacaoPublicador publicador, IFluxoAprovacaoServico fluxos, Infrastructure.Pdf.IGeradorPdf pdf,
    Infrastructure.Email.IEnvioEmail email, Microsoft.Extensions.Configuration.IConfiguration configuracao) : IPropostaServico
{
    public IQueryable<Proposta> ObterTodos()
        => db.Propostas.AsNoTracking();

    public async Task<Proposta?> ObterPorIdAsync(long id, CancellationToken ct = default)
        => await db.Propostas.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);

    public async Task<Proposta> CriarAsync(Delta<Proposta> delta, CancellationToken ct = default)
    {
        var entidade = new Proposta { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        NormalizarDatasUtc(entidade);
        // A chave pública só é gerada por Compartilhar (aleatória); nunca aceita do cliente
        entidade.EmpresaId = db.EmpresaIdAtual;
        entidade.Chave = null;
        entidade.Compartilhada = false;
        entidade.DataCompartilhamento = null;
        // A resposta pública só é gravada pelo link público (aceitar/recusar)
        entidade.StatusResposta = StatusRespostaProposta.Aguardando;
        entidade.RespondidaEm = null;
        entidade.RespondidaIp = null;
        entidade.RespondidaPorNome = null;
        entidade.RespondidaPorEmail = null;
        entidade.MotivoRecusa = null;
        if (!entidade.IsTemplate) entidade.ResponsavelId ??= db.UsuarioIdAtual;
        await ValidarVinculosAsync(entidade, ct);
        // Sem modelo escolhido: o padrão do funil do negócio (ou da empresa) disponível para quem cria.
        if (!entidade.IsTemplate && entidade.ModeloDocumentoId is null)
            entidade.ModeloDocumentoId = await Documentos.DisponibilidadeModelos.PadraoAsync(db,
                await Documentos.DisponibilidadeModelos.FunilDoNegocioAsync(db, entidade.NegocioId, ct), entidade.Tipo, ct);
        // Formulário do modelo: os campos do sistema que ele marca como obrigatórios.
        if (!entidade.IsTemplate) await Propostas.FormularioDoModelo.ExigirFixosAsync(db, entidade, todos: true, ct);
        // Código gerado pelo servidor (sequencial por empresa e tipo); nasce na revisão 1. Modelo não tem número.
        entidade.Revisao = 1;
        entidade.UltimaRevisao = true;
        entidade.UltimaRevisaoId = null;
        if (entidade.IsTemplate) (entidade.Numero, entidade.Prefixo) = (null, null);
        else (entidade.Numero, entidade.Prefixo) = await AlocarNumeroAsync(entidade.Tipo, ct);
        db.Propostas.Add(entidade);
        await db.SaveChangesAsync(ct);

        if (!entidade.IsTemplate)
            await publicador.PublicarEventoAsync(new EventoAutomacao
            {
                EmpresaId = entidade.EmpresaId,
                RegistroId = entidade.Id,
                EntidadeAlvo = "Proposta",
                Gatilho = "PropostaCriada",
                DisparadoPor = db.UsuarioAtual
            }, ct);

        // Fluxos de aprovação ativos: se a proposta se enquadrar, nasce com aprovação Pendente
        if (!entidade.IsTemplate)
            await fluxos.AvaliarPropostaAsync(entidade.Id, ct);

        return entidade;
    }

    /// <summary>Valores que decidem o enquadramento nos fluxos de aprovação.</summary>
    private static (decimal?, decimal?, decimal?, long?, long?, long?, int?) AssinaturaAprovacao(Proposta p)
        => (p.Valor, p.Desconto, p.CustoFrete, p.MoedaId, p.ClienteId, p.ResponsavelId, p.NumeroParcelas);

    public async Task<Proposta?> AtualizarAsync(long id, Delta<Proposta> delta, CancellationToken ct = default)
    {
        var entidade = await db.Propostas.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (entidade is null) return null;
        await RevisoesProposta.ExigirUltimaAsync(db, entidade, ct);
        var chaveOriginal = entidade.Chave;
        var empresaOriginal = entidade.EmpresaId;
        var assinaturaAntes = AssinaturaAprovacao(entidade);
        var (statusAprovOriginal, aprovadorOriginal) = (entidade.StatusAprovacao, entidade.AprovadorId);
        var (respStatus, respEm, respIp, respNome, respEmail, respMotivo) =
            (entidade.StatusResposta, entidade.RespondidaEm, entidade.RespondidaIp, entidade.RespondidaPorNome, entidade.RespondidaPorEmail, entidade.MotivoRecusa);
        var (tipoAntes, prefixoAntes, numeroAntes, revisaoAntes, ultimaAntes, ultimaIdAntes, templateAntes) =
            (entidade.Tipo, entidade.Prefixo, entidade.Numero, entidade.Revisao, entidade.UltimaRevisao, entidade.UltimaRevisaoId, entidade.IsTemplate);
        var (clienteAntes, contatoAntes, modeloAntes) = (entidade.ClienteId, entidade.PessoaContatoId, entidade.ModeloDocumentoId);
        var negocioAntes = entidade.NegocioId;
        var aberturasAntes = entidade.AberturasExternas;
        var aceiteAntes = (entidade.AssinaturaAceite, entidade.AceiteDocumentoHash, entidade.AceiteNavegador);
        var avisosAntes = (entidade.AvisoVencimentoEm, entidade.ExpiracaoNotificadaEm, entidade.DataExpiracao);
        var documentoAntes = (entidade.CodigoFonteHeader, entidade.CodigoFonteBody, entidade.CodigoFonteFooter, entidade.CodigoFontePreview, entidade.DocumentoGeradoEm);
        delta.Patch(entidade);
        // O documento só muda por Gerar documento (ou ao compartilhar), nunca por PATCH.
        (entidade.CodigoFonteHeader, entidade.CodigoFonteBody, entidade.CodigoFonteFooter, entidade.CodigoFontePreview, entidade.DocumentoGeradoEm) = documentoAntes;
        entidade.AberturasExternas = aberturasAntes;
        // Assinatura e prova do aceite só vêm do link público; os avisos de vencimento, do serviço de vencimento.
        (entidade.AssinaturaAceite, entidade.AceiteDocumentoHash, entidade.AceiteNavegador) = aceiteAntes;
        (entidade.AvisoVencimentoEm, entidade.ExpiracaoNotificadaEm) = (avisosAntes.AvisoVencimentoEm, avisosAntes.ExpiracaoNotificadaEm);
        // Tipo, prefixo e revisão não mudam por PATCH (o número pertence à sequência do tipo); o número pode ser editado.
        (entidade.Tipo, entidade.Prefixo, entidade.Revisao, entidade.UltimaRevisao, entidade.UltimaRevisaoId, entidade.IsTemplate) =
            (tipoAntes, prefixoAntes, revisaoAntes, ultimaAntes, ultimaIdAntes, templateAntes);
        // Trocou o cliente sem trocar o destinatário: o contato do cliente antigo sai.
        if (entidade.ClienteId != clienteAntes && entidade.PessoaContatoId == contatoAntes) entidade.PessoaContatoId = null;
        try
        {
            // O funil só barra proposta nova num negócio: editar proposta que já existe no negócio segue valendo.
            await ValidarVinculosAsync(entidade, ct, modeloAntes, validarFunil: entidade.NegocioId != negocioAntes);
            if (!entidade.IsTemplate) await Propostas.FormularioDoModelo.ExigirFixosAsync(db, entidade, todos: entidade.ModeloDocumentoId != modeloAntes, ct);
            if (!entidade.IsTemplate && entidade.Numero != numeroAntes)
            {
                if (await TemOutrasRevisoesAsync(entidade, numeroAntes, ct))
                    throw new RegraNegocioException("O número não muda depois que a proposta tem revisões: todas as revisões compartilham o mesmo número.");
                await ValidarNumeroAsync(entidade, ct);
            }
            else if (entidade.IsTemplate) entidade.Numero = numeroAntes;
        }
        catch { await db.Entry(entidade).ReloadAsync(ct); throw; }
        (entidade.StatusResposta, entidade.RespondidaEm, entidade.RespondidaIp, entidade.RespondidaPorNome, entidade.RespondidaPorEmail, entidade.MotivoRecusa) =
            (respStatus, respEm, respIp, respNome, respEmail, respMotivo);
        NormalizarDatasUtc(entidade);
        // Validade nova: os avisos "vencendo" e "expirada" voltam a valer.
        if (entidade.DataExpiracao != avisosAntes.DataExpiracao) (entidade.AvisoVencimentoEm, entidade.ExpiracaoNotificadaEm) = (null, null);
        // PATCH pode revogar a chave (null) ou descompartilhar, mas não escolher uma chave própria nem trocar de empresa
        if (entidade.Chave is not null && entidade.Chave != chaveOriginal) entidade.Chave = chaveOriginal;
        if (entidade.Compartilhada && string.IsNullOrWhiteSpace(entidade.Chave)) entidade.Compartilhada = false;
        entidade.EmpresaId = empresaOriginal;
        // Com fluxo de aprovação em jogo, o status só muda pelo fluxo (Aprovar/Rejeitar/SolicitarAprovacao), nunca por PATCH
        if ((entidade.StatusAprovacao != statusAprovOriginal || entidade.AprovadorId != aprovadorOriginal)
            && await fluxos.PropostaGovernadaPorFluxoAsync(id, ct))
        {
            entidade.StatusAprovacao = statusAprovOriginal;
            entidade.AprovadorId = aprovadorOriginal;
        }
        await db.SaveChangesAsync(ct);
        // Mudou valor, desconto, frete etc.: reavalia (reabre a aprovação de proposta já aprovada)
        if (!entidade.IsTemplate && AssinaturaAprovacao(entidade) != assinaturaAntes)
            await fluxos.AvaliarPropostaAsync(id, ct);
        return entidade;
    }

    public async Task<bool> RemoverAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.Propostas.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (entidade is null) return false;
        if (!entidade.IsTemplate && !entidade.UltimaRevisao)
            throw new RegraNegocioException("Só a revisão atual pode ser excluída. As anteriores ficam como histórico do que foi enviado.");
        entidade.Ativo = false;
        await DevolverParaRevisaoAnteriorAsync(entidade, ct);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<SolicitacaoAprovacaoDto> SolicitarAprovacaoAsync(long id, string? observacao, CancellationToken ct = default)
    {
        await RevisoesProposta.ExigirUltimaAsync(db, id, ct);
        return await fluxos.SolicitarAprovacaoPropostaAsync(id, observacao, ct);
    }

    public async Task AprovarAsync(long id, string? comentario, CancellationToken ct = default)
    {
        await RevisoesProposta.ExigirUltimaAsync(db, id, ct);
        // Com fluxo aplicável: só o aprovador do nível atual (ou Administrador) decide e a proposta avança de nível.
        if (await fluxos.DecidirPropostaAsync(id, true, comentario, ct)) return;

        // Sem fluxo aplicável: comportamento anterior
        var proposta = await db.Propostas.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException($"Proposta {id} não encontrada.");
        proposta.StatusAprovacao = StatusAprovacaoProposta.Aprovada;
        await db.SaveChangesAsync(ct);

        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = proposta.EmpresaId,
            RegistroId = proposta.Id,
            EntidadeAlvo = "Proposta",
            Gatilho = "PropostaAprovada",
            DisparadoPor = db.UsuarioAtual
        }, ct);
    }

    public async Task RejeitarAsync(long id, string? comentario, CancellationToken ct = default)
    {
        await RevisoesProposta.ExigirUltimaAsync(db, id, ct);
        // Com fluxo aplicável o comentário é obrigatório (validado no motor)
        if (await fluxos.DecidirPropostaAsync(id, false, comentario, ct)) return;

        var proposta = await db.Propostas.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException($"Proposta {id} não encontrada.");
        proposta.StatusAprovacao = StatusAprovacaoProposta.Rejeitada;
        await db.SaveChangesAsync(ct);

        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = proposta.EmpresaId,
            RegistroId = proposta.Id,
            EntidadeAlvo = "Proposta",
            Gatilho = "StatusMudou",
            DisparadoPor = db.UsuarioAtual
        }, ct);
    }

    // ---------------- Compartilhamento e recálculo ----------------

    public async Task<CompartilhamentoPropostaDto?> CompartilharAsync(long id, CancellationToken ct = default)
    {
        var proposta = await db.Propostas.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (proposta is null) return null;
        await RevisoesProposta.ExigirUltimaAsync(db, proposta, ct);

        // Bloqueio por aprovação: só compartilha (envia) proposta que não aguarda nem foi rejeitada na aprovação.
        // Rejeitada por recusa do cliente no link público não conta como bloqueio.
        if (proposta.StatusAprovacao == StatusAprovacaoProposta.Pendente)
            throw new RegraNegocioException("Esta proposta está aguardando aprovação e só pode ser compartilhada depois de aprovada.");
        if (proposta.StatusAprovacao == StatusAprovacaoProposta.Rejeitada && proposta.StatusResposta != StatusRespostaProposta.Recusada)
            throw new RegraNegocioException("Esta proposta foi rejeitada na aprovação e não pode ser compartilhada. Ajuste-a e solicite uma nova aprovação.");

        // O cliente vê o documento atual: gera de novo enquanto ele não respondeu (depois, fica o que ele respondeu).
        if (proposta.StatusResposta == StatusRespostaProposta.Aguardando
            && await Documentos.GeradorDocumento.ModeloParaAsync(db, proposta, null, ct) is { } modeloId
            && await Documentos.GeradorDocumento.MontarAsync(db, modeloId, proposta.Id, ct) is { } documento)
            Documentos.GeradorDocumento.Gravar(proposta, documento);

        var primeiraVez = !proposta.Compartilhada || proposta.DataCompartilhamento is null;
        if (!proposta.Compartilhada) proposta.AceitaExternamente = true;

        if (string.IsNullOrWhiteSpace(proposta.Chave))
            proposta.Chave = GerarChave();
        proposta.Compartilhada = true;
        proposta.DataCompartilhamento ??= DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        if (primeiraVez)
            await publicador.PublicarEventoAsync(new EventoAutomacao
            {
                EmpresaId = proposta.EmpresaId,
                RegistroId = proposta.Id,
                EntidadeAlvo = "Proposta",
                Gatilho = "PropostaEnviada",
                DisparadoPor = db.UsuarioAtual
            }, ct);

        return new CompartilhamentoPropostaDto(proposta.Chave!, $"/p/{proposta.Chave}");
    }

    /// <summary>
    /// Fórmula: total do item = quantidade × preço unitário × (1 − desconto% / 100), arredondado a 2 casas;
    /// Valor da proposta = Σ totais dos itens ativos − Desconto da proposta (valor absoluto) + CustoFrete, mínimo 0.
    /// </summary>
    public async Task<Proposta?> RecalcularAsync(long id, CancellationToken ct = default)
    {
        var proposta = await db.Propostas.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (proposta is null) return null;
        await RevisoesProposta.ExigirUltimaAsync(db, proposta, ct);

        var itens = await db.ItensProposta.Where(i => i.PropostaId == id).ToListAsync(ct);
        decimal subtotal = 0;
        foreach (var item in itens)
        {
            var qtd = (decimal)(item.Quantidade ?? 0);
            var preco = item.PrecoUnitario ?? 0m;
            var fator = 1m - (decimal)(item.Desconto ?? 0) / 100m;
            if (fator < 0m) fator = 0m;
            item.Total = Arredondar(qtd * preco * fator);
            subtotal += item.Total.Value;
        }

        var valorAntes = proposta.Valor;
        var valor = subtotal - (proposta.Desconto ?? 0m) + (proposta.CustoFrete ?? 0m);
        proposta.Valor = Arredondar(valor < 0m ? 0m : valor);
        await db.SaveChangesAsync(ct);
        if (!proposta.IsTemplate && proposta.Valor != valorAntes)
            await fluxos.AvaliarPropostaAsync(id, ct);
        // Recarrega sem rastreamento: a entidade rastreada tem Produtos↔Proposta ligados (ciclo na serialização)
        return await ObterPorIdAsync(id, ct);
    }

    /// <summary>
    /// O OData entrega DateTime com Kind=Local (vindo de DateTimeOffset) e o Npgsql exige UTC em timestamptz:
    /// converte todas as propriedades DateTime da entidade para UTC antes de salvar.
    /// </summary>
    private static void NormalizarDatasUtc(object entidade)
    {
        foreach (var p in entidade.GetType().GetProperties())
        {
            if (!p.CanRead || !p.CanWrite) continue;
            if (p.PropertyType != typeof(DateTime) && p.PropertyType != typeof(DateTime?)) continue;
            if (p.GetValue(entidade) is not DateTime dt || dt.Kind == DateTimeKind.Utc) continue;
            // Unspecified = horário já convertido pelo OData para o fuso local do servidor (padrão do AspNetCore.OData)
            var local = dt.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(dt, DateTimeKind.Local) : dt;
            p.SetValue(entidade, local.ToUniversalTime());
        }
    }

    private static decimal Arredondar(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);

    private static string GerarChave()
        => Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');

    // ---------------- Área pública (anônima) ----------------

    private const string PrefixoResposta = "[Resposta pública]";

    [System.Text.RegularExpressions.GeneratedRegex(@"^[A-Za-z0-9_\-]{20,100}$")]
    private static partial System.Text.RegularExpressions.Regex RegexChave();

    /// <summary>
    /// Resolve a proposta pela chave, ignorando o filtro de tenant (não há usuário). Só vale se a proposta está
    /// ativa e compartilhada (vencida abre, para o cliente ver o aviso, mas não aceita resposta). Depois de achada, o tenant do contexto passa a ser o da proposta,
    /// de modo que todas as consultas seguintes continuam isoladas pelo filtro global.
    /// </summary>
    private async Task<Proposta?> ResolverPorChaveAsync(string chave, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(chave) || !RegexChave().IsMatch(chave)) return null;

        var proposta = await db.Propostas
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.Chave == chave && p.Ativo && p.Compartilhada && !p.IsTemplate, ct);
        if (proposta is null) return null;

        db.EmpresaIdAtual = proposta.EmpresaId;
        db.UsuarioAtual = "Cliente (link público)";
        return proposta;
    }

    /// <summary>"Aceita"/"Recusada" quando já houve resposta pública; null enquanto aguarda.</summary>
    private static string? StatusResposta(Proposta p)
        => p.StatusResposta == StatusRespostaProposta.Aguardando ? null : p.StatusResposta.ToString();
    private static bool Vencida(Proposta p) => p.DataExpiracao is { } d && d <= DateTime.UtcNow;

    public async Task<PropostaPublicaDto?> ObterPublicaAsync(string chave, string? tokenEnvio = null, string? navegador = null, string? ip = null, CancellationToken ct = default)
    {
        var p = await ResolverPorChaveAsync(chave, ct);
        if (p is null) return null;

        await RegistrarAberturaAsync(p, tokenEnvio, navegador, ip, ct);

        var itens = await db.ItensProposta.AsNoTracking().Include(i => i.Produto)
            .Where(i => i.PropostaId == p.Id).OrderBy(i => i.Ordem).ThenBy(i => i.Id).ToListAsync(ct);
        var parcelas = await db.ParcelasProposta.AsNoTracking()
            .Where(x => x.PropostaId == p.Id).OrderBy(x => x.Numero).ToListAsync(ct);
        var idsItens = itens.Select(i => i.Id).ToList();
        var partesPorItem = (await db.PartesItem.AsNoTracking().Where(x => x.ItemPropostaId != null && idsItens.Contains(x.ItemPropostaId.Value))
                .OrderBy(x => x.Ordem).ThenBy(x => x.Id).ToListAsync(ct))
            .GroupBy(x => x.ItemPropostaId!.Value).ToDictionary(g => g.Key, g => g.ToList());
        var empresa = await db.Empresas.AsNoTracking().Where(e => e.Id == p.EmpresaId).Select(e => new { e.Nome, e.LogoUrl }).FirstOrDefaultAsync(ct);
        var responsavelId = p.ResponsavelId ?? p.CriadorId;
        var responsavel = responsavelId is null ? null
            : await db.Usuarios.IgnoreQueryFilters().AsNoTracking().Where(u => u.Id == responsavelId && u.EmpresaId == p.EmpresaId)
                .Select(u => new { u.Nome, u.Email }).FirstOrDefaultAsync(ct);
        var clienteNome = p.ClienteId is null ? null
            : await db.Clientes.AsNoTracking().Where(c => c.Id == p.ClienteId).Select(c => c.Nome).FirstOrDefaultAsync(ct);
        // Moedas são um catálogo global (EmpresaId = 0): o filtro de tenant as esconderia. Sem moeda na proposta, vale a padrão.
        var moeda = await db.Moedas.IgnoreQueryFilters().AsNoTracking()
            .Where(m => p.MoedaId != null ? m.Id == p.MoedaId : m.Padrao).Select(m => m.Codigo).FirstOrDefaultAsync(ct);

        var resposta = StatusResposta(p);
        return new PropostaPublicaDto
        {
            Numero = p.Numero,
            Codigo = CodigoProposta.De(p),
            Tipo = p.Tipo.ToString(),
            Titulo = p.Titulo,
            EmpresaNome = empresa?.Nome,
            EmpresaLogoUrl = Uri.TryCreate(empresa?.LogoUrl, UriKind.Absolute, out var logo) && (logo.Scheme == Uri.UriSchemeHttps || logo.Scheme == Uri.UriSchemeHttp)
                ? empresa!.LogoUrl : null,
            ResponsavelNome = responsavel?.Nome,
            ResponsavelEmail = responsavel?.Email,
            ClienteNome = clienteNome,
            Valor = p.Valor,
            Moeda = moeda,
            ValidadeAte = p.DataExpiracao,
            Status = resposta ?? "Aguardando",
            Itens = itens.Select(i => new ItemPropostaPublicoDto
            {
                Descricao = i.ProdutoNome ?? i.Produto?.Nome,
                Quantidade = i.Quantidade,
                PrecoUnitario = i.PrecoUnitario,
                Desconto = i.Desconto,
                Partes = partesPorItem.TryGetValue(i.Id, out var partesDoItem) ? partesDoItem.Select(x => Produtos.KitsProduto.Resumo([x])).ToList() : [],
                Total = i.Total ?? (i.Quantidade is null || i.PrecoUnitario is null ? null
                    : Arredondar((decimal)i.Quantidade.Value * i.PrecoUnitario.Value * (1m - (decimal)(i.Desconto ?? 0) / 100m)))
            }).ToList(),
            Parcelas = parcelas.Select(x => new ParcelaPropostaPublicaDto { Numero = x.Numero, Vencimento = x.DataVencimento, Valor = x.Valor }).ToList(),
            DocumentoHtml = MontarDocumento(p),
            // Revisão antiga: o cliente ainda vê o que recebeu, mas só a revisão atual aceita resposta.
            PodeResponder = p.AceitaExternamente && resposta is null && p.UltimaRevisao && !Vencida(p),
            Vencida = resposta is null && Vencida(p),
            AceitaPor = p.StatusResposta == StatusRespostaProposta.Aceita ? p.RespondidaPorNome : null,
            AceitaEm = p.StatusResposta == StatusRespostaProposta.Aceita ? p.RespondidaEm : null,
            Assinatura = p.StatusResposta == StatusRespostaProposta.Aceita ? p.AssinaturaAceite : null,
            SubstituidaPor = p.UltimaRevisao ? null : await RevisoesProposta.CodigoAtualAsync(db, p.UltimaRevisaoId, ct) ?? ""
        };
    }

    public Task<RespostaPublicaResultado> AceitarPublicaAsync(string chave, string? nome, string? email, string? ip, CancellationToken ct = default)
        => AceitarPublicaAsync(chave, nome, email, null, ip, null, ct);

    public Task<RespostaPublicaResultado> AceitarPublicaAsync(string chave, string? nome, string? email, string? assinatura, string? ip, string? navegador, CancellationToken ct = default)
    {
        nome = Limpar(nome);
        email = Limpar(email);
        if (string.IsNullOrWhiteSpace(nome) || nome.Length > 200)
            return Task.FromResult(new RespostaPublicaResultado(ResultadoRespostaPublica.Invalida, null, "Informe seu nome (até 200 caracteres)."));
        if (email is { Length: > 0 } && (email.Length > 254 || !EmailValido(email)))
            return Task.FromResult(new RespostaPublicaResultado(ResultadoRespostaPublica.Invalida, null, "E-mail inválido."));
        if (assinatura is not null && !AssinaturaValida(assinatura))
            return Task.FromResult(new RespostaPublicaResultado(ResultadoRespostaPublica.Invalida, null, "Assinatura inválida: desenhe de novo."));

        return ResponderAsync(chave, aceitar: true, nome, email, null, ip, ct, assinatura, navegador);
    }

    public Task<RespostaPublicaResultado> RecusarPublicaAsync(string chave, string? motivo, string? ip, CancellationToken ct = default)
        => RecusarPublicaAsync(chave, motivo, ip, null, ct);

    public Task<RespostaPublicaResultado> RecusarPublicaAsync(string chave, string? motivo, string? ip, string? navegador, CancellationToken ct = default)
    {
        motivo = Limpar(motivo);
        if (motivo is { Length: > 1000 })
            return Task.FromResult(new RespostaPublicaResultado(ResultadoRespostaPublica.Invalida, null, "O motivo excede 1000 caracteres."));
        return ResponderAsync(chave, aceitar: false, null, null, motivo, ip, ct, null, navegador);
    }

    /// <summary>Assinatura desenhada: PNG em data URL, até 300 KB.</summary>
    public static bool AssinaturaValida(string assinatura)
    {
        const string prefixo = "data:image/png;base64,";
        if (!assinatura.StartsWith(prefixo, StringComparison.Ordinal) || assinatura.Length > 420_000) return false;
        try
        {
            var bytes = Convert.FromBase64String(assinatura[prefixo.Length..]);
            return bytes.Length is > 8 and <= 300_000 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47;
        }
        catch (FormatException) { return false; }
    }

    private async Task<RespostaPublicaResultado> ResponderAsync(string chave, bool aceitar, string? nome, string? email, string? motivo, string? ip, CancellationToken ct,
        string? assinatura = null, string? navegador = null)
    {
        var p = await ResolverPorChaveAsync(chave, ct);
        if (p is null) return new RespostaPublicaResultado(ResultadoRespostaPublica.NaoEncontrada);
        if (!p.AceitaExternamente) return new RespostaPublicaResultado(ResultadoRespostaPublica.NaoAceitaResposta, null, "Esta proposta não aceita resposta online.");
        if (StatusResposta(p) is not null) return new RespostaPublicaResultado(ResultadoRespostaPublica.JaRespondida, null, "Esta proposta já foi respondida.");
        if (Vencida(p))
            return new RespostaPublicaResultado(ResultadoRespostaPublica.NaoAceitaResposta, null,
                "O prazo desta proposta terminou. Fale com quem enviou para receber uma proposta atualizada.");
        if (!p.UltimaRevisao)
            return new RespostaPublicaResultado(ResultadoRespostaPublica.NaoAceitaResposta, null,
                "Esta proposta foi substituída por uma revisão mais nova. Peça o link atualizado a quem enviou.");

        var status = aceitar ? "Aceita" : "Recusada";
        p.StatusResposta = aceitar ? StatusRespostaProposta.Aceita : StatusRespostaProposta.Recusada;
        p.RespondidaEm = DateTime.UtcNow;
        p.RespondidaIp = Truncar(Limpar(ip), 64);
        p.RespondidaPorNome = aceitar ? nome : null;
        p.RespondidaPorEmail = aceitar ? email : null;
        p.MotivoRecusa = aceitar ? null : motivo;
        // Prova do aceite: o documento que o cliente viu (hash), a assinatura e o navegador.
        p.AssinaturaAceite = aceitar ? assinatura : null;
        p.AceiteDocumentoHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(MontarDocumento(p) ?? ""))).ToLowerInvariant();
        p.AceiteNavegador = Truncar(Limpar(navegador), 300);
        p.StatusAprovacao = aceitar ? StatusAprovacaoProposta.Aprovada : StatusAprovacaoProposta.Rejeitada;
        await db.SaveChangesAsync(ct);

        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = p.EmpresaId,
            RegistroId = p.Id,
            EntidadeAlvo = "Proposta",
            Gatilho = aceitar ? "PropostaAprovada" : "StatusMudou",
            DisparadoPor = db.UsuarioAtual
        }, ct);

        return new RespostaPublicaResultado(ResultadoRespostaPublica.Ok, status);
    }

    private static string? Truncar(string? s, int max) => s is null || s.Length <= max ? s : s[..max];

    /// <summary>Remove caracteres de controle e quebras de linha.</summary>
    private static string? Limpar(string? s)
    {
        if (s is null) return null;
        var limpo = new string(s.Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        return limpo.Length == 0 ? null : limpo;
    }

    private static bool EmailValido(string email)
    {
        var arroba = email.IndexOf('@');
        return arroba > 0 && arroba == email.LastIndexOf('@') && arroba < email.Length - 3
            && email.IndexOf('.', arroba) > arroba + 1 && !email.Contains(' ');
    }

    private static string? MontarDocumento(Proposta p)
    {
        // Gerado do modelo: página pronta (cabeçalho, seções, rodapé e margens).
        if (p.DocumentoGeradoEm is not null && !string.IsNullOrWhiteSpace(p.CodigoFontePreview)) return SanitizarHtml(p.CodigoFontePreview);
        var partes = new[] { p.CodigoFonteHeader, p.CodigoFonteBody ?? p.CodigoFontePreview, p.CodigoFonteFooter }
            .Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        if (partes.Count == 0) return null;
        return SanitizarHtml(string.Concat(partes));
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"<\s*(script|iframe|object|embed|form|link|meta|base|applet)\b[^>]*>.*?<\s*/\s*\1\s*>",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Singleline)]
    private static partial System.Text.RegularExpressions.Regex RegexBlocosPerigosos();

    [System.Text.RegularExpressions.GeneratedRegex(@"<\s*/?\s*(script|iframe|object|embed|form|link|meta|base|applet)\b[^>]*>",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex RegexTagsPerigosas();

    [System.Text.RegularExpressions.GeneratedRegex(@"[\s/""']on[a-z]+\s*=\s*(""[^""]*""|'[^']*'|[^\s>]+)",
        System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex RegexEventos();

    [System.Text.RegularExpressions.GeneratedRegex(@"(javascript|vbscript)\s*:", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex RegexProtocolos();

    /// <summary>Defesa em profundidade: o front deve exibir o HTML em iframe com sandbox.</summary>
    private static string SanitizarHtml(string html)
    {
        html = RegexBlocosPerigosos().Replace(html, "");
        html = RegexTagsPerigosas().Replace(html, "");
        html = RegexEventos().Replace(html, " ");
        html = RegexProtocolos().Replace(html, "");
        return html;
    }

    public IQueryable<ItemProposta> ObterProdutos()
        => db.ItensProposta.AsNoTracking();

    public async Task<ItemProposta> CriarProdutoAsync(Delta<ItemProposta> delta, CancellationToken ct = default)
    {
        var entidade = new ItemProposta { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        await RevisoesProposta.ExigirUltimaAsync(db, entidade.PropostaId, ct);
        NormalizarDatasUtc(entidade);
        db.ItensProposta.Add(entidade);
        await db.SaveChangesAsync(ct);
        await fluxos.AvaliarPropostaAsync(entidade.PropostaId, ct);
        return entidade;
    }

    public async Task<ItemProposta?> AtualizarProdutoAsync(long id, Delta<ItemProposta> delta, CancellationToken ct = default)
    {
        var entidade = await db.ItensProposta.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return null;
        var antes = (entidade.ProdutoId, entidade.Quantidade, entidade.PrecoUnitario, entidade.Desconto);
        var propostaAntes = entidade.PropostaId;
        await RevisoesProposta.ExigirUltimaAsync(db, propostaAntes, ct);
        var produtoAntes = entidade.ProdutoId;
        delta.Patch(entidade);
        // As partes pertenciam ao kit anterior (item virou texto livre ou outro produto).
        if (entidade.ProdutoId != produtoAntes)
            db.PartesItem.RemoveRange(await db.PartesItem.Where(x => x.ItemPropostaId == id).ToListAsync(ct));
        if (entidade.PropostaId != propostaAntes) await RevisoesProposta.ExigirUltimaAsync(db, entidade.PropostaId, ct);
        NormalizarDatasUtc(entidade);
        await db.SaveChangesAsync(ct);
        if ((entidade.ProdutoId, entidade.Quantidade, entidade.PrecoUnitario, entidade.Desconto) != antes)
            await fluxos.AvaliarPropostaAsync(entidade.PropostaId, ct);
        if (entidade.PropostaId != propostaAntes)
            await fluxos.AvaliarPropostaAsync(propostaAntes, ct);
        return entidade;
    }

    public async Task<bool> RemoverProdutoAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.ItensProposta.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return false;
        await RevisoesProposta.ExigirUltimaAsync(db, entidade.PropostaId, ct);
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        await fluxos.AvaliarPropostaAsync(entidade.PropostaId, ct);
        return true;
    }

    public IQueryable<SecaoProposta> ObterSecoes()
        => db.SecoesProposta.AsNoTracking();

    public async Task<SecaoProposta> CriarSecaoAsync(Delta<SecaoProposta> delta, CancellationToken ct = default)
    {
        var entidade = new SecaoProposta { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        await RevisoesProposta.ExigirUltimaAsync(db, entidade.PropostaId, ct);
        NormalizarDatasUtc(entidade);
        db.SecoesProposta.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<SecaoProposta?> AtualizarSecaoAsync(long id, Delta<SecaoProposta> delta, CancellationToken ct = default)
    {
        var entidade = await db.SecoesProposta.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return null;
        var secaoDe = entidade.PropostaId;
        await RevisoesProposta.ExigirUltimaAsync(db, secaoDe, ct);
        delta.Patch(entidade);
        if (entidade.PropostaId != secaoDe) await RevisoesProposta.ExigirUltimaAsync(db, entidade.PropostaId, ct);
        NormalizarDatasUtc(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverSecaoAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.SecoesProposta.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return false;
        await RevisoesProposta.ExigirUltimaAsync(db, entidade.PropostaId, ct);
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public IQueryable<ParcelaProposta> ObterParcelas()
        => db.ParcelasProposta.AsNoTracking();

    public async Task<ParcelaProposta> CriarParcelaAsync(Delta<ParcelaProposta> delta, CancellationToken ct = default)
    {
        var entidade = new ParcelaProposta { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        await RevisoesProposta.ExigirUltimaAsync(db, entidade.PropostaId, ct);
        NormalizarDatasUtc(entidade);
        db.ParcelasProposta.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<ParcelaProposta?> AtualizarParcelaAsync(long id, Delta<ParcelaProposta> delta, CancellationToken ct = default)
    {
        var entidade = await db.ParcelasProposta.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return null;
        var parcelaDe = entidade.PropostaId;
        await RevisoesProposta.ExigirUltimaAsync(db, parcelaDe, ct);
        delta.Patch(entidade);
        if (entidade.PropostaId != parcelaDe) await RevisoesProposta.ExigirUltimaAsync(db, entidade.PropostaId, ct);
        NormalizarDatasUtc(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverParcelaAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.ParcelasProposta.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return false;
        await RevisoesProposta.ExigirUltimaAsync(db, entidade.PropostaId, ct);
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }
}
