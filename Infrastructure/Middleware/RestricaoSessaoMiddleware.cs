using System.Text.RegularExpressions;

namespace AST.Comercial.Infrastructure.Middleware;

/// <summary>
/// Sessão restrita (claim "restricao" do JWT): senha vencida ou MFA exigido e ainda não configurado.
/// O servidor recusa (403) tudo o que não resolve a pendência, para que o bloqueio não dependa do front.
/// A restrição é reavaliada a cada login e a cada renovação do token (refresh).
/// </summary>
public partial class RestricaoSessaoMiddleware(RequestDelegate next)
{
    public const string SenhaExpirada = "senha_expirada";
    public const string MfaObrigatorio = "mfa_obrigatorio";

    [GeneratedRegex(@"^/odata/Usuarios\((\d+)\)/AlterarSenha/?$", RegexOptions.IgnoreCase)]
    private static partial Regex RotaAlterarSenha();

    public async Task InvokeAsync(HttpContext context)
    {
        var restricao = context.User.Identity?.IsAuthenticated == true ? context.User.FindFirst("restricao")?.Value : null;
        if (restricao is null || Permitida(context, restricao))
        {
            await next(context);
            return;
        }

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        var mensagem = restricao == SenhaExpirada
            ? "Sua senha venceu. Troque a senha para continuar."
            : "Sua empresa exige a verificação em duas etapas. Configure o aplicativo autenticador para continuar.";
        await context.Response.WriteAsJsonAsync(new { erro = mensagem, status = 403, codigo = restricao });
    }

    private static bool Permitida(HttpContext context, string restricao)
    {
        var metodo = context.Request.Method;
        var caminho = context.Request.Path.Value ?? "";
        if (HttpMethods.IsOptions(metodo)) return true;

        // Comum às duas restrições: sair, renovar o token, ver a própria situação e as próprias permissões.
        if (caminho.StartsWith("/api/autenticacao", StringComparison.OrdinalIgnoreCase)) return true;
        if (HttpMethods.IsGet(metodo) && caminho.Equals("/api/permissoes/minhas", StringComparison.OrdinalIgnoreCase)) return true;

        if (restricao == SenhaExpirada)
        {
            var m = RotaAlterarSenha().Match(caminho);
            return HttpMethods.IsPost(metodo) && m.Success && long.TryParse(m.Groups[1].Value, out var alvo) && alvo == context.User.IdUsuario();
        }

        if (restricao == MfaObrigatorio)
        {
            if (HttpMethods.IsGet(metodo) && caminho.Equals("/api/mfa/status", StringComparison.OrdinalIgnoreCase)) return true;
            return HttpMethods.IsPost(metodo)
                   && (caminho.Equals("/api/mfa/configurar", StringComparison.OrdinalIgnoreCase)
                       || caminho.Equals("/api/mfa/ativar", StringComparison.OrdinalIgnoreCase));
        }

        return false; // restrição desconhecida: falha fechada
    }
}
