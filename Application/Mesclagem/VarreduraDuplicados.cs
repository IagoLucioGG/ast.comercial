using System.Linq.Expressions;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Mesclagem;

/// <summary>
/// Varredura de possíveis duplicados. O agrupamento e a paginação acontecem no banco (GROUP BY sobre a chave
/// normalizada); só os registros dos grupos da página são lidos. Respeita os filtros globais (empresa, ativo e visibilidade).
/// </summary>
public sealed class VarreduraDuplicados(AppDbContext db)
{
    public static readonly string[] CriteriosCliente = ["documento", "nome", "email", "telefone"];
    public static readonly string[] CriteriosContato = ["email", "nome"];

    private sealed class Linha
    {
        public string Chave { get; set; } = "";
        public long Id { get; set; }
        public string? Titulo { get; set; }
        public string? Detalhe { get; set; }
    }

    // Normalizações escritas como lambdas de string: são embutidas na consulta e viram SQL (replace/lower/trim).
    private static readonly Expression<Func<string?, string?>> NormDocumento =
        s => s!.Replace(".", "").Replace("-", "").Replace("/", "").Replace(" ", "");

    private static readonly Expression<Func<string?, string?>> NormTelefone =
        s => s!.Replace(".", "").Replace("-", "").Replace(" ", "").Replace("(", "").Replace(")", "").Replace("+", "");

    private static readonly Expression<Func<string?, string?>> NormEmail = s => s!.Trim().ToLower();

    private static readonly Expression<Func<string?, string?>> NormNome =
        s => s!.Trim().ToLower()
            .Replace("á", "a").Replace("à", "a").Replace("â", "a").Replace("ã", "a")
            .Replace("é", "e").Replace("ê", "e").Replace("í", "i")
            .Replace("ó", "o").Replace("ô", "o").Replace("õ", "o")
            .Replace("ú", "u").Replace("ü", "u").Replace("ç", "c")
            .Replace(".", "").Replace(",", "");

    public async Task<PaginaDuplicadosDto> ListarAsync(EntidadeAlvo tipo, string? criterio, int pagina, int tamanho, CancellationToken ct)
    {
        pagina = Math.Max(1, pagina);
        tamanho = Math.Clamp(tamanho, 1, 100);

        if (tipo == EntidadeAlvo.Cliente)
        {
            criterio = Escolher(criterio, CriteriosCliente);
            var origem = db.Clientes.AsNoTracking();
            Expression<Func<Cliente, string?>> titulo = c => c.Nome;
            Expression<Func<Cliente, string?>> detalhe = c => c.Documento ?? c.Email ?? c.Telefone;
            return criterio switch
            {
                "documento" => await ExecutarAsync(criterio, origem.Where(c => c.Documento != null),
                    Compor<Cliente>(c => c.Documento, NormDocumento), titulo, detalhe, 1, pagina, tamanho, ct),
                "email" => await ExecutarAsync(criterio, origem.Where(c => c.Email != null),
                    Compor<Cliente>(c => c.Email, NormEmail), titulo, detalhe, 1, pagina, tamanho, ct),
                "telefone" => await ExecutarAsync(criterio, origem.Where(c => c.Telefone != null),
                    Compor<Cliente>(c => c.Telefone, NormTelefone), titulo, detalhe, 8, pagina, tamanho, ct),
                _ => await ExecutarAsync(criterio, origem,
                    Compor<Cliente>(c => c.Nome, NormNome), titulo, detalhe, 1, pagina, tamanho, ct),
            };
        }

        if (tipo == EntidadeAlvo.PessoaContato)
        {
            criterio = Escolher(criterio, CriteriosContato);
            var origem = db.PessoasContato.AsNoTracking();
            Expression<Func<PessoaContato, string?>> titulo = p => p.Nome;
            Expression<Func<PessoaContato, string?>> detalhe = p => p.Cliente.Nome + " · " + (p.Email ?? p.Telefone ?? "");
            // Contatos só se mesclam dentro do mesmo cliente: o cliente faz parte da chave do grupo.
            return criterio == "email"
                ? await ExecutarAsync(criterio, origem.Where(p => p.Email != null && p.Email.Trim() != ""),
                    PorCliente(Compor<PessoaContato>(p => p.Email, NormEmail)), titulo, detalhe, 1, pagina, tamanho, ct)
                : await ExecutarAsync(criterio, origem,
                    PorCliente(Compor<PessoaContato>(p => p.Nome, NormNome)), titulo, detalhe, 1, pagina, tamanho, ct);
        }

        throw new RegraNegocioException("A varredura de duplicados existe para clientes e contatos.");
    }

    private static string Escolher(string? criterio, string[] validos)
    {
        var c = (criterio ?? "").Trim().ToLowerInvariant();
        if (c.Length == 0) return validos[0];
        if (!validos.Contains(c)) throw new RegraNegocioException($"Critério inválido. Use: {string.Join(", ", validos)}.");
        return c;
    }

    private async Task<PaginaDuplicadosDto> ExecutarAsync<T>(
        string criterio, IQueryable<T> origem, Expression<Func<T, string?>> chave,
        Expression<Func<T, string?>> titulo, Expression<Func<T, string?>> detalhe,
        int tamanhoMinimoChave, int pagina, int tamanho, CancellationToken ct) where T : EntidadeBase
    {
        var px = Expression.Parameter(typeof(T), "x");
        Expression Sub(LambdaExpression l) => new TrocaParametro(l.Parameters[0], px).Visit(l.Body)!;
        var proj = Expression.Lambda<Func<T, Linha>>(
            Expression.MemberInit(Expression.New(typeof(Linha)),
                Expression.Bind(typeof(Linha).GetProperty(nameof(Linha.Chave))!, Sub(chave)),
                Expression.Bind(typeof(Linha).GetProperty(nameof(Linha.Id))!, Expression.Property(px, nameof(EntidadeBase.Id))),
                Expression.Bind(typeof(Linha).GetProperty(nameof(Linha.Titulo))!, Sub(titulo)),
                Expression.Bind(typeof(Linha).GetProperty(nameof(Linha.Detalhe))!, Sub(detalhe))),
            px);

        var linhas = origem.Select(proj).Where(l => l.Chave.Length >= tamanhoMinimoChave);
        var agrupado = linhas.GroupBy(l => l.Chave).Where(g => g.Count() > 1);

        var total = await agrupado.CountAsync(ct);
        var paginaGrupos = await agrupado
            .Select(g => new { Chave = g.Key, Qtd = g.Count(), Menor = g.Min(l => l.Id) })
            .OrderByDescending(g => g.Qtd).ThenBy(g => g.Menor)
            .Skip((pagina - 1) * tamanho).Take(tamanho)
            .ToListAsync(ct);

        var chaves = paginaGrupos.Select(g => g.Chave).ToList();
        var membros = chaves.Count == 0
            ? []
            : await linhas.Where(l => chaves.Contains(l.Chave)).OrderBy(l => l.Id).ToListAsync(ct);

        var porChave = membros.ToLookup(m => m.Chave);
        var grupos = paginaGrupos.Select(g => new GrupoDuplicadoDto(
            criterio, ChaveParaExibir(g.Chave),
            porChave[g.Chave].Select(m => new RegistroMesclagemDto(m.Id, m.Titulo ?? $"#{m.Id}", m.Detalhe)).ToList())).ToList();
        return new PaginaDuplicadosDto(criterio, total, pagina, tamanho, grupos);
    }

    /// <summary>A chave de contatos começa com o id do cliente ("12|maria@x.com"); a tela mostra só o valor.</summary>
    private static string ChaveParaExibir(string chave)
    {
        var i = chave.IndexOf('|');
        return i >= 0 ? chave[(i + 1)..] : chave;
    }

    /// <summary>Chave = id do cliente + "|" + valor normalizado (só entra contato com valor, o chamador filtra).</summary>
    private static Expression<Func<PessoaContato, string?>> PorCliente(Expression<Func<PessoaContato, string?>> valor)
    {
        var p = valor.Parameters[0];
        var clienteId = Expression.Call(Expression.Property(p, nameof(PessoaContato.ClienteId)), typeof(long).GetMethod(nameof(long.ToString), Type.EmptyTypes)!);
        var concat = Expression.Call(typeof(string).GetMethod(nameof(string.Concat), [typeof(string), typeof(string), typeof(string)])!,
            clienteId, Expression.Constant("|"), valor.Body);
        return Expression.Lambda<Func<PessoaContato, string?>>(concat, p);
    }

    /// <summary>Embute a normalização (lambda de string) sobre o campo escolhido.</summary>
    private static Expression<Func<T, string?>> Compor<T>(Expression<Func<T, string?>> campo, Expression<Func<string?, string?>> norm)
    {
        var corpo = new TrocaParametro(norm.Parameters[0], campo.Body).Visit(norm.Body)!;
        return Expression.Lambda<Func<T, string?>>(corpo, campo.Parameters);
    }

    private sealed class TrocaParametro(ParameterExpression de, Expression para) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == de ? para : base.VisitParameter(node);
    }
}
