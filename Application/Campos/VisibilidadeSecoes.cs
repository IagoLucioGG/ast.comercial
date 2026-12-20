using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Campos;

/// <summary>
/// Permissão de visualização por seção do formulário ("Visível para" da seção, como no campo).
/// Regra dos valores: um campo personalizado fica escondido de quem não vê a seção quando TODAS as colocações visíveis dele
/// nos formulários da entidade estão em seções que o usuário não vê ("exclusivo da seção"). Se o campo também está numa seção
/// liberada, sem seção, ou em nenhum formulário, o valor continua visível. Administrador e serviços sem usuário veem tudo.
/// Campo do sistema (nativo) não entra: o valor sai junto com o cadastro, então a seção esconde só na tela.
/// </summary>
public static class VisibilidadeSecoes
{
    /// <summary>Ids das seções com "visível para" que o usuário não está na lista.</summary>
    public static async Task<HashSet<long>> SecoesOcultasAsync(AppDbContext db, QuemAcessa? quem, CancellationToken ct)
    {
        if (quem is null || quem.Administrador) return [];
        var restritas = await db.SecoesFormulario.AsNoTracking()
            .Where(s => s.VisivelParaUsuarios.Count > 0 || s.VisivelParaEquipes.Count > 0 || s.VisivelParaPerfis.Count > 0)
            .ToListAsync(ct);
        return restritas.Where(s => !PermissoesCampo.PodeVerSecao(s, quem)).Select(s => s.Id).ToHashSet();
    }

    /// <summary>Campos personalizados da entidade que o usuário não pode ver por estarem só em seções ocultas.</summary>
    public static async Task<HashSet<long>> CamposOcultosAsync(AppDbContext db, EntidadeAlvo entidade, QuemAcessa? quem, CancellationToken ct)
    {
        var ocultas = await SecoesOcultasAsync(db, quem, ct);
        if (ocultas.Count == 0) return [];
        var colocacoes = await db.CamposFormulario.AsNoTracking()
            .Where(c => c.CampoId != null && c.Visivel && c.Formulario.Ativo && c.Campo!.EntidadeAlvo == entidade && !c.Campo.Nativo)
            .Select(c => new { CampoId = c.CampoId!.Value, c.SecaoFormularioId })
            .ToListAsync(ct);
        return colocacoes.GroupBy(c => c.CampoId)
            .Where(g => g.All(c => c.SecaoFormularioId is { } s && ocultas.Contains(s)))
            .Select(g => g.Key).ToHashSet();
    }
}
