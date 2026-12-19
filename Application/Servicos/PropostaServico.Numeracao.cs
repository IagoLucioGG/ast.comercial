using System.Text.RegularExpressions;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Código (prefixo + número por empresa e tipo + revisão), vínculos da proposta (negócio, cliente, destinatário, modelo)
/// e duplicação.
/// </summary>
public partial class PropostaServico
{
    private sealed record NumeroGerado(int UltimoNumero, string Prefixo);

    [GeneratedRegex("^[A-Z0-9]{1,10}$")]
    private static partial Regex PrefixoValido();

    /// <summary>
    /// Próximo número do tipo, atômico (UPDATE ... RETURNING): duas propostas criadas ao mesmo tempo nunca pegam o mesmo.
    /// A sequência nasce do maior número já usado (propostas antigas continuam valendo).
    /// </summary>
    private async Task<(int Numero, string Prefixo)> AlocarNumeroAsync(TipoProposta tipo, CancellationToken ct)
    {
        var empresa = db.EmpresaIdAtual;
        var nomeTipo = tipo.ToString();
        for (var tentativa = 0; tentativa < 3; tentativa++)
        {
            var r = await db.Database.SqlQuery<NumeroGerado>($"""
                UPDATE "NumeracaoProposta" SET "UltimoNumero" = "UltimoNumero" + 1, "AtualizadoEm" = now()
                WHERE "EmpresaId" = {empresa} AND "Tipo" = {nomeTipo} AND "Ativo"
                RETURNING "UltimoNumero", "Prefixo"
                """).ToListAsync(ct);
            if (r.Count > 0) return (r[0].UltimoNumero, r[0].Prefixo);
            await CriarNumeracaoAsync(tipo, ct);
        }
        throw new InvalidOperationException("Não foi possível gerar o número da proposta.");
    }

    private async Task<NumeracaoProposta> CriarNumeracaoAsync(TipoProposta tipo, CancellationToken ct)
    {
        var maior = await MaiorNumeroAsync(tipo, ct);
        var nova = new NumeracaoProposta
        {
            EmpresaId = db.EmpresaIdAtual, Tipo = tipo, Prefixo = CodigoProposta.PrefixoPadrao(tipo), UltimoNumero = maior,
        };
        db.NumeracoesProposta.Add(nova);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException)
        {
            // Outra requisição criou a sequência ao mesmo tempo: segue com a dela.
            db.Entry(nova).State = EntityState.Detached;
        }
        return nova;
    }

    private async Task<int> MaiorNumeroAsync(TipoProposta tipo, CancellationToken ct)
        => await db.Propostas.IgnoreQueryFilters()
            .Where(p => p.EmpresaId == db.EmpresaIdAtual && p.Tipo == tipo && !p.IsTemplate && p.Numero != null)
            .MaxAsync(p => p.Numero, ct) ?? 0;

    /// <summary>Número trocado à mão: único no tipo; se passar da sequência, a sequência acompanha (o próximo não colide).</summary>
    private async Task ValidarNumeroAsync(Proposta p, CancellationToken ct)
    {
        if (p.Numero is null or < 1) throw new RegraNegocioException("Informe um número de proposta maior que zero.");
        var repetido = await db.Propostas.IgnoreQueryFilters().AnyAsync(x => x.EmpresaId == p.EmpresaId && x.Id != p.Id
            && x.Tipo == p.Tipo && !x.IsTemplate && x.Numero == p.Numero && x.Revisao == p.Revisao, ct);
        if (repetido)
            throw new ConflitoNegocioException($"Já existe {CodigoProposta.Montar(p.Prefixo, p.Tipo, p.Numero.Value, p.Revisao)}.");

        var seq = await db.NumeracoesProposta.FirstOrDefaultAsync(n => n.Tipo == p.Tipo, ct) ?? await CriarNumeracaoAsync(p.Tipo, ct);
        if (seq.UltimoNumero < p.Numero) seq.UltimoNumero = p.Numero.Value;
    }

    /// <summary>
    /// Negócio e cliente batem (sem cliente, vem o do negócio); destinatário é contato do cliente; modelo é de proposta.
    /// </summary>
    private async Task ValidarVinculosAsync(Proposta p, CancellationToken ct)
    {
        if (!Enum.IsDefined(p.Tipo)) throw new RegraNegocioException("Tipo inválido: use Proposta ou Documento.");
        if (p.NegocioId is { } negocioId)
        {
            var clienteDoNegocio = await db.Negocios.AsNoTracking().Where(n => n.Id == negocioId).Select(n => (long?)n.ClienteId).FirstOrDefaultAsync(ct)
                ?? throw new RegraNegocioException("O negócio informado não existe.");
            if (p.ClienteId is null) p.ClienteId = clienteDoNegocio;
            else if (p.ClienteId != clienteDoNegocio) throw new RegraNegocioException("O negócio escolhido é de outro cliente.");
        }
        if (p.PessoaContatoId is { } contatoId
            && !await db.PessoasContato.AnyAsync(c => c.Id == contatoId && c.ClienteId == p.ClienteId, ct))
            throw new RegraNegocioException("O destinatário precisa ser um contato do cliente da proposta.");
        if (p.ModeloDocumentoId is { } modeloId
            && !await db.ModelosDocumento.AnyAsync(m => m.Id == modeloId && m.EntidadeAlvo == EntidadeAlvo.Proposta, ct))
            throw new RegraNegocioException("O modelo de documento informado não existe.");
    }

    // ---------------- Numeração (Configurações) ----------------

    public async Task<List<NumeracaoPropostaDto>> ListarNumeracaoAsync(CancellationToken ct = default)
    {
        var lista = new List<NumeracaoPropostaDto>();
        foreach (var tipo in Enum.GetValues<TipoProposta>())
        {
            var seq = await db.NumeracoesProposta.AsNoTracking().FirstOrDefaultAsync(n => n.Tipo == tipo, ct);
            var ultimo = seq?.UltimoNumero ?? await MaiorNumeroAsync(tipo, ct);
            lista.Add(new NumeracaoPropostaDto(tipo.ToString(), seq?.Prefixo ?? CodigoProposta.PrefixoPadrao(tipo), ultimo + 1));
        }
        return lista;
    }

    public async Task<NumeracaoPropostaDto> DefinirNumeracaoAsync(NumeracaoPropostaDto entrada, CancellationToken ct = default)
    {
        if (!Enum.TryParse<TipoProposta>(entrada.Tipo, true, out var tipo) || !Enum.IsDefined(tipo))
            throw new RegraNegocioException("Tipo inválido: use Proposta ou Documento.");
        var prefixo = (entrada.Prefixo ?? "").Trim().ToUpperInvariant();
        if (!PrefixoValido().IsMatch(prefixo))
            throw new RegraNegocioException("O prefixo deve ter de 1 a 10 letras ou números (ex.: PRO).");
        var maior = await MaiorNumeroAsync(tipo, ct);
        if (entrada.ProximoNumero <= maior)
            throw new RegraNegocioException($"O próximo número precisa ser maior que {maior}, o último já usado.");
        if (entrada.ProximoNumero > 999_999_999) throw new RegraNegocioException("Número grande demais.");

        var seq = await db.NumeracoesProposta.FirstOrDefaultAsync(n => n.Tipo == tipo, ct) ?? await CriarNumeracaoAsync(tipo, ct);
        seq.Prefixo = prefixo;
        seq.UltimoNumero = entrada.ProximoNumero - 1;
        await db.SaveChangesAsync(ct);
        return new NumeracaoPropostaDto(tipo.ToString(), prefixo, entrada.ProximoNumero);
    }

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

        var copia = new Proposta
        {
            EmpresaId = db.EmpresaIdAtual, Tipo = origem.Tipo,
            Titulo = Truncar($"Cópia de {origem.Titulo}".Trim(), 300), Descricao = origem.Descricao, Observacoes = origem.Observacoes,
            Data = DateTime.UtcNow, DataExpiracao = origem.DataExpiracao > DateTime.UtcNow ? origem.DataExpiracao : null,
            Valor = origem.Valor, Desconto = origem.Desconto, CustoFrete = origem.CustoFrete, ModalFrete = origem.ModalFrete,
            NumeroParcelas = origem.NumeroParcelas, PrazoEntrega = origem.PrazoEntrega, FormaPagamento = origem.FormaPagamento,
            MoedaId = origem.MoedaId, ClienteId = origem.ClienteId, NegocioId = origem.NegocioId, PessoaContatoId = origem.PessoaContatoId,
            ModeloDocumentoId = origem.ModeloDocumentoId, ResponsavelId = db.UsuarioIdAtual ?? origem.ResponsavelId,
            CodigoFonteHeader = origem.CodigoFonteHeader, AlturaHeader = origem.AlturaHeader, CodigoFonteFooter = origem.CodigoFonteFooter,
            AlturaFooter = origem.AlturaFooter, CodigoFonteBody = origem.CodigoFonteBody, CodigoFontePreview = origem.CodigoFontePreview,
            CodigoFonteCapa = origem.CodigoFonteCapa, TemCapa = origem.TemCapa, TemPaginacao = origem.TemPaginacao,
            MargemSuperior = origem.MargemSuperior, MargemInferior = origem.MargemInferior, MargemLateral = origem.MargemLateral,
            Revisao = 1, UltimaRevisao = true,
        };
        if (negocioId is { } outro && outro != origem.NegocioId)
        {
            var cliente = await db.Negocios.AsNoTracking().Where(n => n.Id == outro).Select(n => (long?)n.ClienteId).FirstOrDefaultAsync(ct)
                ?? throw new RegraNegocioException("O negócio de destino não existe.");
            copia.NegocioId = outro;
            if (cliente != copia.ClienteId) { copia.ClienteId = cliente; copia.PessoaContatoId = null; }
        }
        await ValidarVinculosAsync(copia, ct);
        (copia.Numero, copia.Prefixo) = await AlocarNumeroAsync(copia.Tipo, ct);

        await using var transacao = await db.Database.BeginTransactionAsync(ct);
        db.Propostas.Add(copia);
        await db.SaveChangesAsync(ct);

        var secoes = await db.SecoesProposta.AsNoTracking().Where(s => s.PropostaId == id).OrderBy(s => s.Ordem).ToListAsync(ct);
        var novaSecao = new Dictionary<long, SecaoProposta>();
        foreach (var s in secoes)
        {
            var ns = new SecaoProposta { EmpresaId = copia.EmpresaId, PropostaId = copia.Id, Nome = s.Nome, Ordem = s.Ordem, SubTotal = s.SubTotal };
            db.SecoesProposta.Add(ns);
            novaSecao[s.Id] = ns;
        }
        await db.SaveChangesAsync(ct);

        var itens = await db.ItensProposta.AsNoTracking().Where(i => i.PropostaId == id).OrderBy(i => i.Ordem).ToListAsync(ct);
        var novoItem = new Dictionary<long, ItemProposta>();
        foreach (var i in itens)
        {
            var ni = new ItemProposta
            {
                EmpresaId = copia.EmpresaId, PropostaId = copia.Id, SecaoId = i.SecaoId is { } sid && novaSecao.TryGetValue(sid, out var s) ? s.Id : null,
                ProdutoId = i.ProdutoId, ProdutoNome = i.ProdutoNome, ProdutoCodigo = i.ProdutoCodigo, Quantidade = i.Quantidade,
                PrecoUnitario = i.PrecoUnitario, Desconto = i.Desconto, Total = i.Total, Ordem = i.Ordem, MoedaId = i.MoedaId,
            };
            db.ItensProposta.Add(ni);
            novoItem[i.Id] = ni;
        }
        foreach (var pa in await db.ParcelasProposta.AsNoTracking().Where(x => x.PropostaId == id).ToListAsync(ct))
            db.ParcelasProposta.Add(new ParcelaProposta
            {
                EmpresaId = copia.EmpresaId, PropostaId = copia.Id, Numero = pa.Numero, DataVencimento = pa.DataVencimento,
                Valor = pa.Valor, Percentual = pa.Percentual, Descricao = pa.Descricao,
            });
        await db.SaveChangesAsync(ct);

        // Campos personalizados da proposta e dos itens.
        var mapa = new Dictionary<(EntidadeAlvo, long), long> { [(EntidadeAlvo.Proposta, id)] = copia.Id };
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
        await transacao.CommitAsync(ct);

        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = copia.EmpresaId, RegistroId = copia.Id, EntidadeAlvo = "Proposta", Gatilho = "PropostaCriada", DisparadoPor = db.UsuarioAtual,
        }, ct);
        await fluxos.AvaliarPropostaAsync(copia.Id, ct);
        return copia;
    }

}
