using AST.Comercial.Application.Documentos;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Propostas;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>Documento da proposta: pré-visualização com o modelo, geração (grava na proposta) e o documento salvo.</summary>
public partial class PropostaServico
{
    /// <summary>
    /// Com <paramref name="salvo"/>, devolve o documento gravado (o que o cliente vê). Sem ele, monta com o modelo
    /// (o escolhido, o da proposta ou o padrão) sem gravar, com os avisos de campos e condições.
    /// </summary>
    public async Task<DocumentoPropostaDto?> RenderizarDocumentoAsync(long id, long? modeloId, bool salvo, CancellationToken ct = default)
    {
        var p = await db.Propostas.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return null;
        var desatualizado = await GeradorDocumento.DesatualizadoAsync(db, p, ct);
        if (salvo)
            return new DocumentoPropostaDto(MontarDocumento(p), [], p.ModeloDocumentoId, p.DocumentoGeradoEm, desatualizado);

        var modelo = await GeradorDocumento.ModeloParaAsync(db, p, modeloId, ct);
        if (modelo is null)
            return new DocumentoPropostaDto(null, ["Nenhum modelo de documento cadastrado. Crie um em Configurações > Modelos de documento."],
                null, p.DocumentoGeradoEm, desatualizado);
        var d = await GeradorDocumento.MontarAsync(db, modelo.Value, id, ct);
        return new DocumentoPropostaDto(d?.Pagina, d?.Avisos ?? [], modelo, p.DocumentoGeradoEm, desatualizado);
    }

    /// <summary>Gera o documento com o modelo e grava na proposta (só na revisão atual).</summary>
    public async Task<DocumentoPropostaDto?> GerarDocumentoAsync(long id, long? modeloId, CancellationToken ct = default)
    {
        var p = await db.Propostas.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return null;
        if (p.IsTemplate) throw new RegraNegocioException("Modelos de proposta não geram documento.");
        await RevisoesProposta.ExigirUltimaAsync(db, p, ct);
        if (p.StatusResposta != StatusRespostaProposta.Aguardando)
            throw new RegraNegocioException("O cliente já respondeu a esta proposta: o documento respondido não muda. Revise a proposta para mudar o documento.");
        var modelo = await GeradorDocumento.ModeloParaAsync(db, p, modeloId, ct)
            ?? throw new RegraNegocioException("Nenhum modelo de documento cadastrado. Crie um em Configurações > Modelos de documento.");
        var d = await GeradorDocumento.MontarAsync(db, modelo, id, ct)
            ?? throw new RegraNegocioException("O modelo de documento escolhido não existe.");
        GeradorDocumento.Gravar(p, d);
        await db.SaveChangesAsync(ct);
        return new DocumentoPropostaDto(MontarDocumento(p), d.Avisos, modelo, p.DocumentoGeradoEm, false);
    }
}
