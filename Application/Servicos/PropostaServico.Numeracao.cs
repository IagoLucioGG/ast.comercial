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
    /// Negócio e cliente batem (sem cliente, vem o do negócio); destinatário é contato do cliente; modelo é do mesmo tipo (proposta ou documento).
    /// </summary>
    private async Task ValidarVinculosAsync(Proposta p, CancellationToken ct, long? modeloAntes = null, bool validarFunil = true)
    {
        if (!Enum.IsDefined(p.Tipo)) throw new RegraNegocioException("Tipo inválido: use Proposta ou Documento.");
        if (p.NegocioId is { } negocioId)
        {
            var clienteDoNegocio = await db.Negocios.AsNoTracking().Where(n => n.Id == negocioId).Select(n => (long?)n.ClienteId).FirstOrDefaultAsync(ct)
                ?? throw new RegraNegocioException("O negócio informado não existe.");
            if (validarFunil)
            {
                var funil = await db.Negocios.AsNoTracking().Where(n => n.Id == negocioId).Select(n => new { n.Funil.Nome, n.Funil.PodeGerarPropostas }).FirstAsync(ct);
                if (!funil.PodeGerarPropostas)
                    throw new RegraNegocioException($"O funil \"{funil.Nome}\" não permite gerar propostas.");
            }
            if (p.ClienteId is null) p.ClienteId = clienteDoNegocio;
            else if (p.ClienteId != clienteDoNegocio) throw new RegraNegocioException("O negócio escolhido é de outro cliente.");
        }
        if (p.PessoaContatoId is { } contatoId
            && !await db.PessoasContato.AnyAsync(c => c.Id == contatoId && c.ClienteId == p.ClienteId, ct))
            throw new RegraNegocioException("O destinatário precisa ser um contato do cliente da proposta.");
        // Modelo novo na proposta: precisa estar disponível ao usuário (equipes) e no funil do negócio.
        if (p.ModeloDocumentoId is { } modeloId && modeloId != modeloAntes)
            await Documentos.DisponibilidadeModelos.ExigirAsync(db, modeloId, await Documentos.DisponibilidadeModelos.FunilDoNegocioAsync(db, p.NegocioId, ct), p.Tipo, ct);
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

}
