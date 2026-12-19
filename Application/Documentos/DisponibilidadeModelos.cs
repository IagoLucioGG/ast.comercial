using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Documentos;

/// <summary>Modelo que o usuário pode usar na proposta; <c>Padrao</c> = o que vem escolhido.</summary>
public sealed record ModeloDisponivelDto(long Id, string Nome, string? Descricao, bool Padrao);

/// <summary>
/// Quais modelos de documento cada usuário usa e qual vem escolhido:
/// <list type="bullet">
/// <item>equipes: modelo com equipes só aparece para quem é de uma delas (administrador vê todos);</item>
/// <item>funis: modelo com funis só vale em propostas de negócios desses funis;</item>
/// <item>padrão: o modelo padrão do funil do negócio; sem ele, o padrão da empresa; sem ele, o primeiro.</item>
/// </list>
/// </summary>
public static class DisponibilidadeModelos
{
    /// <summary>Usuário com restrição por equipe (sem usuário, como serviço de fundo ou link público, não restringe).</summary>
    private static bool Restrito(AppDbContext db) => db.PerfilAtual is { } perfil && perfil != PerfilUsuario.Administrador;

    public static async Task<long?> FunilDoNegocioAsync(AppDbContext db, long? negocioId, CancellationToken ct)
        => negocioId is null ? null
            : await db.Negocios.IgnoreQueryFilters().AsNoTracking()
                .Where(n => n.Id == negocioId && n.EmpresaId == db.EmpresaIdAtual).Select(n => (long?)n.FunilId).FirstOrDefaultAsync(ct);

    public static async Task<List<ModeloDisponivelDto>> ListarAsync(AppDbContext db, long? funilId, CancellationToken ct)
    {
        var modelos = await db.ModelosDocumento.AsNoTracking().Where(m => m.EntidadeAlvo == EntidadeAlvo.Proposta)
            .OrderBy(m => m.Ordem).ThenBy(m => m.Nome)
            .Select(m => new { m.Id, m.Nome, m.Descricao, m.Padrao, m.EquipesPermitidas, m.FunisPermitidos, m.FunisPadrao })
            .ToListAsync(ct);
        var restrito = Restrito(db);
        var equipes = db.EquipesAtual;
        var visiveis = modelos.Where(m => (!restrito || m.EquipesPermitidas.Count == 0 || m.EquipesPermitidas.Any(equipes.Contains))
            && (funilId is null || m.FunisPermitidos.Count == 0 || m.FunisPermitidos.Contains(funilId.Value))).ToList();
        var padrao = (funilId is { } f ? visiveis.FirstOrDefault(m => m.FunisPadrao.Contains(f)) : null)
            ?? visiveis.FirstOrDefault(m => m.Padrao) ?? visiveis.FirstOrDefault();
        return visiveis.Select(m => new ModeloDisponivelDto(m.Id, m.Nome, m.Descricao, m.Id == padrao?.Id)).ToList();
    }

    /// <summary>O modelo vem escolhido para esta proposta (ou novo negócio)?</summary>
    public static async Task<long?> PadraoAsync(AppDbContext db, long? funilId, CancellationToken ct)
        => (await ListarAsync(db, funilId, ct)).FirstOrDefault(m => m.Padrao)?.Id;

    /// <summary>Recusa (422) modelo que o usuário não usa ou que não vale no funil do negócio.</summary>
    public static async Task ExigirAsync(AppDbContext db, long modeloId, long? funilId, CancellationToken ct)
    {
        if ((await ListarAsync(db, funilId, ct)).Any(m => m.Id == modeloId)) return;
        var existe = await db.ModelosDocumento.AnyAsync(m => m.Id == modeloId && m.EntidadeAlvo == EntidadeAlvo.Proposta, ct);
        throw new RegraNegocioException(existe
            ? "Este modelo de documento não está disponível para você neste funil."
            : "O modelo de documento escolhido não existe.");
    }
}
