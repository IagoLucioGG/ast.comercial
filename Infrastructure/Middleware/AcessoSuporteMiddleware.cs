using System.Text.RegularExpressions;
using AST.Comercial.Application.Servicos;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Infrastructure.Middleware;

/// <summary>
/// Sessão do suporte da plataforma (claim "suporte_liberacao"). A cada requisição confere no banco se a liberação continua
/// vigente (revogar ou expirar vale na hora), aplica o modo somente leitura no servidor, barra as áreas que o suporte nunca
/// altera (liberações, MFA, troca de senha) e registra a requisição na trilha do suporte.
/// Roda depois do TenantMiddleware (empresa e usuário já definidos) e antes da autorização por perfil.
/// </summary>
public partial class AcessoSuporteMiddleware(RequestDelegate next)
{
    public const string ClaimLiberacao = "suporte_liberacao";

    [GeneratedRegex(@"^/(api/suporte/(liberacoes|politica)|api/mfa|odata/Usuarios\(\d+\)/AlterarSenha)(/|$)", RegexOptions.IgnoreCase)]
    private static partial Regex AreaRestrita();

    public async Task InvokeAsync(HttpContext context, AppDbContext db, SuporteServico suporte, IServiceScopeFactory escopos)
    {
        var claim = context.User.Identity?.IsAuthenticated == true ? context.User.FindFirst(ClaimLiberacao)?.Value : null;
        if (claim is null)
        {
            await next(context);
            return;
        }
        var autor = context.User.FindFirst("nome")?.Value ?? "Suporte";
        var empresaId = db.EmpresaIdAtual;
        var metodo = context.Request.Method;
        var caminho = context.Request.Path.Value ?? "";
        var resumo = $"{metodo} {caminho}";
        if (!long.TryParse(claim, out var liberacaoId) || empresaId <= 0 || await suporte.VigenteAsync(liberacaoId, empresaId, context.RequestAborted) is not { } liberacao)
        {
            if (long.TryParse(claim, out var id)) await RegistrarAsync(escopos, empresaId, id, "Bloqueada", autor, $"{resumo}: liberação encerrada.");
            await Recusar(context, 401, "O acesso do suporte foi encerrado.", "suporte_encerrado");
            return;
        }
        var leitura = HttpMethods.IsGet(metodo) || HttpMethods.IsHead(metodo) || HttpMethods.IsOptions(metodo);
        if (AreaRestrita().IsMatch(caminho))
        {
            await RegistrarAsync(escopos, empresaId, liberacaoId, "Bloqueada", autor, $"{resumo}: área restrita.");
            await Recusar(context, 403, "O acesso do suporte não alcança esta área.", "suporte_area_restrita");
            return;
        }
        if (liberacao.Modo == ModoAcessoSuporte.SomenteLeitura && !leitura)
        {
            await RegistrarAsync(escopos, empresaId, liberacaoId, "Bloqueada", autor, $"{resumo}: acesso somente leitura.");
            await Recusar(context, 403, "O acesso do suporte está em modo somente leitura.", "suporte_somente_leitura");
            return;
        }
        try
        {
            await next(context);
        }
        finally
        {
            await RegistrarAsync(escopos, empresaId, liberacaoId, "Requisicao", autor, $"{resumo} → {context.Response.StatusCode}", atualizaUltimoAcesso: true);
        }
    }

    private static Task Recusar(HttpContext context, int status, string mensagem, string codigo)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new { erro = mensagem, status, codigo });
    }

    /// <summary>Grava no banco por um contexto próprio: o da requisição pode estar com alterações pendentes ou inválidas.</summary>
    private static async Task RegistrarAsync(IServiceScopeFactory escopos, long empresaId, long liberacaoId, string tipo, string autor, string detalhe, bool atualizaUltimoAcesso = false)
    {
        try
        {
            using var escopo = escopos.CreateScope();
            var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            db.EmpresaIdAtual = empresaId;
            db.EventosSuporte.Add(new EventoSuporte
            {
                EmpresaId = empresaId, LiberacaoSuporteId = liberacaoId, Tipo = tipo,
                Autor = autor.Length > 190 ? autor[..190] : autor, Detalhe = detalhe.Length > 500 ? detalhe[..500] : detalhe,
            });
            if (atualizaUltimoAcesso)
                await db.LiberacoesSuporte.Where(l => l.Id == liberacaoId).ExecuteUpdateAsync(s => s.SetProperty(l => l.UltimoAcessoEm, DateTime.UtcNow));
            await db.SaveChangesAsync();
        }
        catch (Exception e)
        {
            using var escopoLog = escopos.CreateScope();
            escopoLog.ServiceProvider.GetService<ILogger<AcessoSuporteMiddleware>>()?.LogWarning(e, "Falha ao registrar o acesso do suporte.");
        }
    }
}
