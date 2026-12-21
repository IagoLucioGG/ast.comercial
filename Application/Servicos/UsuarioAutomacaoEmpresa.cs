using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Usuário técnico de automação da empresa: assina as alterações das automações dos funis com a opção
/// "Executar automações com o usuário de automação". Tipo Integração, sem senha e sem token (não entra no sistema),
/// fora das listas de usuários. Criado na primeira necessidade, um por empresa.
/// </summary>
public static class UsuarioAutomacaoEmpresa
{
    public const string Nome = "Usuário de automação";

    public static string EmailDa(long empresaId) => $"automacao.{empresaId}@automacao.invalid";

    /// <summary>Id do usuário de automação da empresa; cria se ainda não existe.</summary>
    public static async Task<long> ObterOuCriarAsync(AppDbContext db, long empresaId, CancellationToken ct)
    {
        var existente = await BuscarAsync(db, empresaId, ct);
        if (existente is { } id) return id;
        var usuario = new Usuario
        {
            EmpresaId = empresaId,
            Nome = Nome,
            Email = EmailDa(empresaId),
            Tipo = TipoUsuario.Integracao,
            Perfil = PerfilUsuario.Visualizador,
            UsuarioAutomacao = true,
            DescricaoIntegracao = "Assina as alterações das automações (opção do funil).",
        };
        db.Usuarios.Add(usuario);
        try
        {
            await db.SaveChangesAsync(ct);
            return usuario.Id;
        }
        catch (DbUpdateException)
        {
            // Outra execução criou ao mesmo tempo (e-mail é único): usa a que ficou.
            db.Entry(usuario).State = EntityState.Detached;
            return await BuscarAsync(db, empresaId, ct) ?? throw new InvalidOperationException("Não foi possível criar o usuário de automação.");
        }
    }

    private static Task<long?> BuscarAsync(AppDbContext db, long empresaId, CancellationToken ct)
        => db.Usuarios.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.EmpresaId == empresaId && u.UsuarioAutomacao)
            .Select(u => (long?)u.Id).FirstOrDefaultAsync(ct);
}