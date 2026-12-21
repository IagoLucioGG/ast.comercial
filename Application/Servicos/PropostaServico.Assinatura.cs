using AST.Comercial.Application.Propostas;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Application.Dtos;
using Microsoft.EntityFrameworkCore;
namespace AST.Comercial.Application.Servicos;

/// <summary>Apoio da assinatura eletrônica: o PDF atual para assinar e o registro do aceite ou da recusa vindos do provedor.</summary>
public partial class PropostaServico
{
    /// <summary>
    /// Bloqueio por aprovação: só compartilha (envia) proposta que não aguarda nem foi rejeitada na aprovação.
    /// Rejeitada por recusa do cliente no link público não conta como bloqueio.
    /// </summary>
    private static void ExigirLiberadaParaEnvio(Proposta proposta)
    {
        if (proposta.StatusAprovacao == StatusAprovacaoProposta.Pendente)
            throw new RegraNegocioException("Esta proposta está aguardando aprovação e só pode ser compartilhada depois de aprovada.");
        if (proposta.StatusAprovacao == StatusAprovacaoProposta.Rejeitada && proposta.StatusResposta != StatusRespostaProposta.Recusada)
            throw new RegraNegocioException("Esta proposta foi rejeitada na aprovação e não pode ser compartilhada. Ajuste-a e solicite uma nova aprovação.");
    }

    /// <summary>O cliente vê o documento atual: gera de novo enquanto ele não respondeu (depois, fica o que ele respondeu).</summary>
    private async Task AtualizarDocumentoParaEnvioAsync(Proposta proposta, CancellationToken ct)
    {
        if (proposta.StatusResposta == StatusRespostaProposta.Aguardando
            && await Documentos.GeradorDocumento.ModeloParaAsync(db, proposta, null, ct) is { } modeloId
            && await Documentos.GeradorDocumento.MontarAsync(db, modeloId, proposta.Id, ct) is { } documento)
            Documentos.GeradorDocumento.Gravar(proposta, documento);
    }

    /// <summary>
    /// PDF atual para mandar assinar: vale a mesma regra do envio (revisão atual, sem aprovação pendente ou rejeitada),
    /// o documento é gerado de novo e gravado. Não abre o link público. Null se a proposta não existe.
    /// </summary>
    public async Task<ArquivoPdf?> PdfParaAssinaturaAsync(long id, CancellationToken ct = default)
    {
        var proposta = await db.Propostas.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (proposta is null) return null;
        if (proposta.IsTemplate) throw new RegraNegocioException("Modelos de proposta não vão para assinatura.");
        await RevisoesProposta.ExigirUltimaAsync(db, proposta, ct);
        if (proposta.StatusResposta != StatusRespostaProposta.Aguardando) throw new RegraNegocioException("Esta proposta já foi respondida.");
        ExigirLiberadaParaEnvio(proposta);
        await AtualizarDocumentoParaEnvioAsync(proposta, ct);
        await db.SaveChangesAsync(ct);
        return await PdfAsync(id, ct);
    }

    /// <summary>
    /// Aceite ou recusa que não veio do link público (assinatura eletrônica), pelo mesmo caminho do aceite do link:
    /// prova do aceite, aprovação e evento. Devolve false (sem mexer em nada) se a proposta já foi respondida ou não existe.
    /// Não confere validade nem revisão: o documento já foi assinado.
    /// </summary>
    public async Task<bool> RegistrarRespostaExternaAsync(long propostaId, bool aceitar, string? nome, string? email, string? motivo,
        string origem, string? hashDocumento, CancellationToken ct = default)
    {
        var p = await db.Propostas.FirstOrDefaultAsync(x => x.Id == propostaId, ct);
        if (p is null || p.StatusResposta != StatusRespostaProposta.Aguardando) return false;
        await AplicarRespostaAsync(p, aceitar, Truncar(Limpar(nome), 200), Truncar(Limpar(email), 254), Truncar(Limpar(motivo), 1000), origem, null, null, hashDocumento, ct);
        return true;
    }
}
