using System.Text;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Documentos;

/// <summary>Documento montado: as partes (já com os campos preenchidos) e a página pronta.</summary>
public sealed record DocumentoMontado(
    long ModeloId, string Cabecalho, string Corpo, string Rodape, string Pagina, LayoutDocumento Layout, IReadOnlyList<string> Avisos);

/// <summary>Gera o documento de uma proposta a partir de um modelo e grava o resultado na proposta.</summary>
public static class GeradorDocumento
{
    /// <summary>
    /// Modelo escolhido (precisa estar disponível ao usuário e no funil), o da proposta, ou o padrão do funil/empresa
    /// (<see cref="DisponibilidadeModelos"/>); null se não houver nenhum.
    /// </summary>
    public static async Task<long?> ModeloParaAsync(AppDbContext db, Proposta p, long? escolhido, CancellationToken ct)
    {
        var funil = await DisponibilidadeModelos.FunilDoNegocioAsync(db, p.NegocioId, ct);
        if (escolhido is { } id)
        {
            // Trocar para o modelo que a proposta já usa não depende da disponibilidade atual.
            if (id != p.ModeloDocumentoId) await DisponibilidadeModelos.ExigirAsync(db, id, funil, p.Tipo, ct);
            else if (!await db.ModelosDocumento.AnyAsync(m => m.Id == id, ct)) throw new RegraNegocioException("O modelo de documento escolhido não existe.");
            return id;
        }
        if (p.ModeloDocumentoId is { } daProposta && await db.ModelosDocumento.AnyAsync(m => m.Id == daProposta, ct)) return daProposta;
        return await DisponibilidadeModelos.PadraoAsync(db, funil, p.Tipo, ct);
    }

    public static async Task<DocumentoMontado?> MontarAsync(AppDbContext db, long modeloId, long propostaId, CancellationToken ct)
    {
        var modelo = await db.ModelosDocumento.AsNoTracking().Include(m => m.Secoes)
            .FirstOrDefaultAsync(m => m.Id == modeloId, ct);
        if (modelo is null) return null;
        var dados = await CarregadorDadosDocumento.CarregarAsync(db, propostaId, ct);
        if (dados is null) return null;
        var titulo = dados.Raizes["proposta"].TentarObter("Codigo", out var c) ? c.Valor as string : null;

        var avisos = new SortedSet<string>(StringComparer.Ordinal);
        string Parte(string? html)
        {
            var r = MotorDocumento.Renderizar(html, dados);
            foreach (var a in r.Avisos) avisos.Add(a);
            return r.Html;
        }

        var corpo = new StringBuilder();
        foreach (var s in modelo.Secoes.Where(s => s.Ativo).OrderBy(s => s.Ordem).ThenBy(s => s.Id))
            corpo.Append(ComposicaoDocumento.Secao(s.Nome, Parte(s.ConteudoHtml)));
        var cabecalho = Parte(modelo.CabecalhoHtml);
        var rodape = Parte(modelo.RodapeHtml);
        var layout = new LayoutDocumento(
            LayoutDocumento.Limitar(modelo.MargemSuperior, 15), LayoutDocumento.Limitar(modelo.MargemInferior, 15),
            LayoutDocumento.Limitar(modelo.MargemLateral, 15), modelo.QuebraEntreSecoes,
            LayoutDocumento.Limitar(modelo.AlturaCabecalho, 20), LayoutDocumento.Limitar(modelo.AlturaRodape, 15), modelo.NumerarPaginas);
        var pagina = ComposicaoDocumento.Montar(cabecalho, corpo.ToString(), rodape, layout, titulo);
        return new DocumentoMontado(modelo.Id, cabecalho, corpo.ToString(), rodape, pagina, layout, avisos.ToList());
    }

    /// <summary>Grava o documento montado na proposta (rastreada), com a data de geração.</summary>
    public static void Gravar(Proposta p, DocumentoMontado d)
    {
        p.ModeloDocumentoId = d.ModeloId;
        p.CodigoFonteHeader = d.Cabecalho;
        p.CodigoFonteBody = d.Corpo;
        p.CodigoFonteFooter = d.Rodape;
        p.CodigoFontePreview = d.Pagina;
        p.MargemSuperior = d.Layout.MargemSuperior;
        p.MargemInferior = d.Layout.MargemInferior;
        p.MargemLateral = d.Layout.MargemLateral;
        p.AlturaHeader = d.Layout.AlturaCabecalho;
        p.AlturaFooter = d.Layout.AlturaRodape;
        p.TemPaginacao = d.Layout.NumerarPaginas;
        p.DocumentoGeradoEm = DateTime.UtcNow;
    }

    /// <summary>Layout gravado na proposta junto com o documento.</summary>
    public static LayoutDocumento LayoutDe(Proposta p) => new(
        LayoutDocumento.Limitar(p.MargemSuperior, 15), LayoutDocumento.Limitar(p.MargemInferior, 15), LayoutDocumento.Limitar(p.MargemLateral, 15), true,
        LayoutDocumento.Limitar(p.AlturaHeader, 20), LayoutDocumento.Limitar(p.AlturaFooter, 15), p.DocumentoGeradoEm is null || p.TemPaginacao);

    /// <summary>
    /// O documento salvo é diferente do que o modelo geraria agora? (mudança na proposta, nos itens, nos campos ou no
    /// próprio modelo). Comparar o resultado evita falso alarme por alterações que não aparecem no documento.
    /// </summary>
    public static async Task<bool> DesatualizadoAsync(AppDbContext db, Proposta p, CancellationToken ct)
    {
        if (p.DocumentoGeradoEm is null || p.ModeloDocumentoId is not { } modelo) return false;
        var agora = await MontarAsync(db, modelo, p.Id, ct);
        return agora is not null && agora.Pagina != p.CodigoFontePreview;
    }
}
