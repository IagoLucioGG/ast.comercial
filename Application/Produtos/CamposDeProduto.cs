using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Produtos;

/// <summary>
/// Opções de campo ligadas a produtos: "Vale para os grupos" (campo de Produto), "Grupos de produto" (referência a Produto)
/// e "Usar como filtro de produto".
/// </summary>
public static class CamposDeProduto
{
    /// <summary>Tipos que a busca de produtos sabe filtrar (ver <see cref="FiltroCamposProduto"/>).</summary>
    public static bool TipoServeComoFiltro(TipoCampo tipo)
        => tipo is TipoCampo.Lista or TipoCampo.MultiLista or TipoCampo.Booleano
            or TipoCampo.Texto or TipoCampo.Numero or TipoCampo.Decimal or TipoCampo.Moeda or TipoCampo.Percentagem;

    /// <summary>O campo de produto não vale para este grupo? (campo sem grupos vale para todos; produto sem grupo só tem os campos de todos os grupos)</summary>
    public static bool ForaDoGrupo(Campo campo, long? grupoProdutoId)
        => campo.EntidadeAlvo == EntidadeAlvo.Produto && campo.ValeParaGruposProduto.Count > 0
           && (grupoProdutoId is null || !campo.ValeParaGruposProduto.Contains(grupoProdutoId.Value));

    /// <summary>Confere e limpa as opções de produto do campo antes de gravar.</summary>
    public static async Task NormalizarAsync(AppDbContext db, Campo c, CancellationToken ct)
    {
        c.ValeParaGruposProduto = [.. c.ValeParaGruposProduto.Distinct()];
        c.GruposProdutoReferencia = [.. c.GruposProdutoReferencia.Distinct()];
        if (c.EntidadeAlvo != EntidadeAlvo.Produto) { c.ValeParaGruposProduto = []; c.UsarComoFiltroProduto = false; }
        else if (c.Nativo && c.ValeParaGruposProduto.Count > 0)
            throw new RegraNegocioException("Campos do sistema valem para todos os grupos de produto.");
        if (c.Tipo != TipoCampo.Referencia || c.EntidadeReferencia != EntidadeAlvo.Produto) c.GruposProdutoReferencia = [];
        if (c.UsarComoFiltroProduto)
        {
            if (c.Nativo) throw new RegraNegocioException("Só campos personalizados podem ser filtro de produto.");
            if (!TipoServeComoFiltro(c.Tipo)) throw new RegraNegocioException("Este tipo de campo não pode ser usado como filtro de produto.");
            if (c.PermiteMultiplosValores && c.Tipo != TipoCampo.MultiLista)
                throw new RegraNegocioException("Campo com vários valores não pode ser usado como filtro de produto.");
        }
        var grupos = c.ValeParaGruposProduto.Concat(c.GruposProdutoReferencia).Distinct().ToList();
        if (grupos.Count == 0) return;
        var existem = await db.GruposProduto.AsNoTracking().CountAsync(g => grupos.Contains(g.Id), ct);
        if (existem != grupos.Count) throw new RegraNegocioException("Há grupo de produto escolhido que não existe.");
    }
}
