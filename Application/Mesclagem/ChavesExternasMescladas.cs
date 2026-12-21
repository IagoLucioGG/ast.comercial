using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Mesclagem;

/// <summary>
/// Chave externa de um registro que saiu numa mesclagem: aponta para o registro que ficou, para que
/// webhooks e polling de integração atualizem esse registro em vez de recriar o que foi mesclado.
/// </summary>
public static class ChavesExternasMescladas
{
    /// <summary>Id do registro ativo que responde pela chave (nulo se a chave não foi mesclada ou o registro que ficou foi excluído).</summary>
    public static async Task<long?> ResolverAsync(AppDbContext db, EntidadeAlvo entidade, string chave, long empresaId, CancellationToken ct)
    {
        var mantidoId = await db.ChavesExternasMescladas.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.EmpresaId == empresaId && c.EntidadeAlvo == entidade && c.ChaveOrigem == chave)
            .OrderByDescending(c => c.Id).Select(c => (long?)c.RegistroMantidoId).FirstOrDefaultAsync(ct);
        if (mantidoId is not { } id) return null;

        var ativo = entidade switch
        {
            EntidadeAlvo.Cliente => await db.Clientes.IgnoreQueryFilters().AnyAsync(c => c.Id == id && c.EmpresaId == empresaId && c.Ativo, ct),
            EntidadeAlvo.Negocio => await db.Negocios.IgnoreQueryFilters().AnyAsync(n => n.Id == id && n.EmpresaId == empresaId && n.Ativo, ct),
            EntidadeAlvo.PessoaContato => await db.PessoasContato.IgnoreQueryFilters().AnyAsync(p => p.Id == id && p.EmpresaId == empresaId && p.Ativo, ct),
            _ => false,
        };
        return ativo ? id : null;
    }
}
