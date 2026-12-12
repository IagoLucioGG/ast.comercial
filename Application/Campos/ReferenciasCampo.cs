using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Campos;

/// <summary>
/// Registros apontados por campos do tipo Referencia: nome para exibir e conferência de existência.
/// Usa só o filtro da empresa (não o escopo do usuário): quem vê o registro dono vê o nome do apontado,
/// como na Ploomes, mesmo que o apontado seja de outro vendedor.
/// </summary>
public static class ReferenciasCampo
{
    private sealed class Item { public long Id { get; set; } public string Nome { get; set; } = ""; }

    private static IQueryable<Item> Fonte(AppDbContext db, EntidadeAlvo alvo)
    {
        var empresa = db.EmpresaIdAtual;
        return alvo switch
        {
            EntidadeAlvo.Cliente => db.Clientes.IgnoreQueryFilters().Where(x => x.EmpresaId == empresa && x.Ativo).Select(x => new Item { Id = x.Id, Nome = x.Nome }),
            EntidadeAlvo.PessoaContato => db.PessoasContato.IgnoreQueryFilters().Where(x => x.EmpresaId == empresa && x.Ativo).Select(x => new Item { Id = x.Id, Nome = x.Nome }),
            EntidadeAlvo.Negocio => db.Negocios.IgnoreQueryFilters().Where(x => x.EmpresaId == empresa && x.Ativo).Select(x => new Item { Id = x.Id, Nome = x.Titulo }),
            EntidadeAlvo.Produto => db.Produtos.IgnoreQueryFilters().Where(x => x.EmpresaId == empresa && x.Ativo).Select(x => new Item { Id = x.Id, Nome = x.Nome }),
            EntidadeAlvo.Usuario => db.Usuarios.IgnoreQueryFilters().Where(x => x.EmpresaId == empresa && x.Ativo && x.Tipo == TipoUsuario.Normal).Select(x => new Item { Id = x.Id, Nome = x.Nome }),
            _ => throw new RegraNegocioException("Cadastro de referência não suportado."),
        };
    }

    public static Task<bool> ExisteAsync(AppDbContext db, EntidadeAlvo alvo, long id, CancellationToken ct)
        => Fonte(db, alvo).AnyAsync(x => x.Id == id, ct);

    /// <summary>Nomes por id (ids inexistentes ou excluídos ficam de fora).</summary>
    public static async Task<Dictionary<long, string>> NomesAsync(AppDbContext db, EntidadeAlvo alvo, IReadOnlyCollection<long> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        return await Fonte(db, alvo).Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Nome, ct);
    }
}
