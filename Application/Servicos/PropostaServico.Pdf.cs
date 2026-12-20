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
            pagina = PaginaSalva(p, await FusoDaPropostaAsync(p, ct));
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

    /// <summary>PDF de teste: a proposta montada com o modelo escolhido, sem gravar (pré-visualização do editor).</summary>
    public async Task<ArquivoPdf?> PdfComModeloAsync(long id, long modeloId, CancellationToken ct = default)
    {
        var p = await db.Propostas.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (p is null) return null;
        var modelo = await GeradorDocumento.ModeloParaAsync(db, p, modeloId, ct)
            ?? throw new RegraNegocioException("O modelo de documento escolhido não existe.");
        var d = await GeradorDocumento.MontarAsync(db, modelo, id, ct)
            ?? throw new RegraNegocioException("O modelo de documento escolhido não existe.");
        return new ArquivoPdf(await pdf.GerarAsync(new PaginaPdf(d.Pagina, d.Cabecalho, d.Rodape, d.Layout), ct), NomeArquivo(p));
    }

    /// <summary>PDF do documento pelo link público (só o documento salvo/compartilhado); null se não houver.</summary>
    public async Task<ArquivoPdf?> PdfPublicoAsync(string chave, CancellationToken ct = default)
    {
        var p = await ResolverPorChaveAsync(chave, ct);
        if (p is null) return null;
        PaginaPdf pagina;
        if (p.DocumentoGeradoEm is not null && !string.IsNullOrWhiteSpace(p.CodigoFontePreview))
            pagina = PaginaSalva(p, await FusoDaPropostaAsync(p, ct));
        else if (MontarDocumento(p) is { } antigo)
            // Documento anterior ao gerador (importado): só o corpo, com o layout padrão.
            pagina = new PaginaPdf(ComComprovante(ComposicaoDocumento.Montar(null, antigo, null, GeradorDocumento.LayoutDe(p), CodigoProposta.De(p)), p, await FusoDaPropostaAsync(p, ct)), null, null, GeradorDocumento.LayoutDe(p));
        else
            return null;
        return new ArquivoPdf(await pdf.GerarAsync(pagina, ct), NomeArquivo(p));
    }

    private static PaginaPdf PaginaSalva(Proposta p, TimeZoneInfo fuso)
        => new(ComComprovante(SanitizarHtml(p.CodigoFontePreview!), p, fuso),
            string.IsNullOrWhiteSpace(p.CodigoFonteHeader) ? null : SanitizarHtml(p.CodigoFonteHeader),
            string.IsNullOrWhiteSpace(p.CodigoFonteFooter) ? null : SanitizarHtml(p.CodigoFonteFooter),
            GeradorDocumento.LayoutDe(p));

    /// <summary>
    /// Proposta aceita: página final com o comprovante (quem, quando, de onde, o hash do documento aceito e a assinatura).
    /// </summary>
    public static string ComComprovante(string html, Proposta p, TimeZoneInfo fuso)
    {
        if (p.StatusResposta != StatusRespostaProposta.Aceita) return html;
        string E(string? s) => System.Net.WebUtility.HtmlEncode(s ?? "—");
        var quando = p.RespondidaEm is { } em ? TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(em, DateTimeKind.Utc), fuso).ToString("dd/MM/yyyy HH:mm:ss") + $" ({Infrastructure.Fusos.FusoHorarioEmpresa.Descricao(fuso)})" : null;
        var assinatura = p.AssinaturaAceite is { } a && AssinaturaValida(a)
            ? $"<p style=\"margin:16px 0 4px\">Assinatura:</p><img src=\"{a}\" alt=\"Assinatura de {E(p.RespondidaPorNome)}\" style=\"max-width:320px;max-height:140px;border-bottom:1px solid #9ca3af\">"
            : "";
        var linha = (string rotulo, string valor) => $"<tr><td style=\"padding:6px 12px 6px 0;color:#6b7280;white-space:nowrap\">{rotulo}</td><td style=\"padding:6px 0\">{valor}</td></tr>";
        var secao = $"<section class=\"{ComposicaoDocumento.ClasseSecao} doc-aceite\" data-secao=\"Comprovante de aceite\" style=\"break-before:page;page-break-before:always\">"
            + $"<h2 style=\"margin:0 0 12px\">Comprovante de aceite</h2>"
            + $"<p>A proposta {E(CodigoProposta.De(p))} foi aceita eletronicamente pelo link enviado ao cliente.</p>"
            + "<table style=\"border-collapse:collapse;font-size:13px\">"
            + linha("Aceita por", E(p.RespondidaPorNome)) + linha("E-mail", E(p.RespondidaPorEmail)) + linha("Data e hora", E(quando))
            + linha("Origem (IP)", E(p.RespondidaIp)) + linha("Navegador", E(p.AceiteNavegador))
            + linha("Documento aceito (SHA-256)", $"<code style=\"font-size:11px;word-break:break-all\">{E(p.AceiteDocumentoHash)}</code>")
            + "</table>" + assinatura + "</section>";
        var i = html.LastIndexOf("</main>", StringComparison.OrdinalIgnoreCase);
        if (i < 0) i = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        return i < 0 ? html + secao : html.Insert(i, secao);
    }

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
