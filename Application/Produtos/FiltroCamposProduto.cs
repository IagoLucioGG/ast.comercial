using System.Globalization;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;

namespace AST.Comercial.Application.Produtos;

/// <summary>
/// Filtros de produto por campos personalizados marcados "Usar como filtro de produto". Cada filtro vem como
/// <c>campoId:valor</c> (parâmetro repetido <c>campo</c> na consulta de produtos) e todos precisam valer.
/// O valor é comparado na coluna que o tipo do campo usa: lista e referência pelo id, lista múltipla por
/// contém, sim/não, número e texto (contém, sem diferenciar maiúsculas).
/// </summary>
public static class FiltroCamposProduto
{
    public const int Maximo = 10;

    public static IQueryable<Produto> Aplicar(AppDbContext db, IQueryable<Produto> produtos, IReadOnlyCollection<string> filtros)
    {
        if (filtros.Count > Maximo) throw new RegraNegocioException($"Use até {Maximo} filtros de campo por vez.");
        foreach (var bruto in filtros)
        {
            var corte = bruto.IndexOf(':');
            if (corte <= 0 || !long.TryParse(bruto[..corte], NumberStyles.None, CultureInfo.InvariantCulture, out var campoId))
                throw new RegraNegocioException("Filtro de campo inválido. Use o formato campo:valor.");
            var valor = bruto[(corte + 1)..].Trim();
            if (valor.Length == 0) continue;
            long? id = long.TryParse(valor, NumberStyles.None, CultureInfo.InvariantCulture, out var l) ? l : null;
            bool? sim = bool.TryParse(valor, out var b) ? b : null;
            int? inteiro = int.TryParse(valor, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var n) ? n : null;
            decimal? decimalValor = decimal.TryParse(valor.Replace(',', '.'), NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var d) ? d : null;
            var texto = valor.ToLowerInvariant();
            // Cada coluna só tem valor no tipo de campo que a usa, então a mesma condição serve a todos os tipos.
            produtos = produtos.Where(p => db.ValoresCampo.Any(v =>
                v.EntidadeAlvo == EntidadeAlvo.Produto && v.RegistroId == p.Id && v.CampoId == campoId && v.Ativo && v.Campo.UsarComoFiltroProduto
                && ((id != null && (v.OpcaoValorId == id || v.ReferenciaValorId == id || v.OpcoesValorIds.Contains(id.Value)))
                    || (sim != null && v.ValorBooleano == sim)
                    || (inteiro != null && v.ValorInteiro == inteiro)
                    || (decimalValor != null && v.ValorDecimal == decimalValor)
                    || (v.ValorTexto != null && v.ValorTexto.ToLower().Contains(texto)))));
        }
        return produtos;
    }
}
