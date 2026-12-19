using AST.Comercial.Application.Documentos;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Pdf;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>PDF do documento da proposta (equipe e link público).</summary>
public partial class PropostaServico
{
    /// <summary>
    /// PDF do documento salvo (o que o cliente recebe). Sem documento salvo, gera com o modelo da proposta (ou o padrão)
    /// sem gravar.
    /// </summary>
    public async Task<ArquivoPdf?> PdfAsync(long id, CancellationToken ct = default)
    {
        var p = await db.Propostas.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return null;
        PaginaPdf pagina;
        if (p.DocumentoGeradoEm is not null && !string.IsNullOrWhiteSpace(p.CodigoFontePreview))
            pagina = PaginaSalva(p);
        else
        {
            var modelo = await GeradorDocumento.ModeloParaAsync(db, p, null, ct)
                ?? throw new RegraNegocioException("Esta proposta não tem documento: crie um modelo em Configurações > Modelos de documento.");
            var d = await GeradorDocumento.MontarAsync(db, modelo, id, ct)
                ?? throw new RegraNegocioException("O modelo de documento não existe.");
            pagina = new PaginaPdf(d.Pagina, d.Cabecalho, d.Rodape, d.Layout);
        }
        return new ArquivoPdf(await pdf.GerarAsync(pagina, ct), NomeArquivo(p));
    }

    /// <summary>PDF do documento pelo link público (só o documento salvo/compartilhado); null se não houver.</summary>
    public async Task<ArquivoPdf?> PdfPublicoAsync(string chave, CancellationToken ct = default)
    {
        var p = await ResolverPorChaveAsync(chave, ct);
        if (p is null) return null;
        PaginaPdf pagina;
        if (p.DocumentoGeradoEm is not null && !string.IsNullOrWhiteSpace(p.CodigoFontePreview))
            pagina = PaginaSalva(p);
        else if (MontarDocumento(p) is { } antigo)
            // Documento anterior ao gerador (importado): só o corpo, com o layout padrão.
            pagina = new PaginaPdf(ComposicaoDocumento.Montar(null, antigo, null, GeradorDocumento.LayoutDe(p), CodigoProposta.De(p)), null, null, GeradorDocumento.LayoutDe(p));
        else
            return null;
        return new ArquivoPdf(await pdf.GerarAsync(pagina, ct), NomeArquivo(p));
    }

    private static PaginaPdf PaginaSalva(Proposta p)
        => new(SanitizarHtml(p.CodigoFontePreview!),
            string.IsNullOrWhiteSpace(p.CodigoFonteHeader) ? null : SanitizarHtml(p.CodigoFonteHeader),
            string.IsNullOrWhiteSpace(p.CodigoFonteFooter) ? null : SanitizarHtml(p.CodigoFonteFooter),
            GeradorDocumento.LayoutDe(p));

    /// <summary>"PRO-252-1 - Implantação ERP.pdf", sem caracteres que o sistema de arquivos recusa.</summary>
    public static string NomeArquivo(Proposta p)
    {
        var nome = $"{CodigoProposta.De(p)} - {p.Titulo}".Trim(' ', '-');
        var invalidos = Path.GetInvalidFileNameChars().Concat(['"', '<', '>', '|', ':', '*', '?', '\\', '/']).ToHashSet();
        nome = new string(nome.Select(c => invalidos.Contains(c) || char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        if (nome.Length > 120) nome = nome[..120].TrimEnd();
        return $"{(nome.Length == 0 ? "proposta" : nome)}.pdf";
    }
}
