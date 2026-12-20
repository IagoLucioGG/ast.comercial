using System.Security.Claims;

namespace AST.Comercial.Infrastructure.Middleware;

public static class ClaimsUsuario
{
    /// <summary>Id do usuário do token. O JwtBearer mapeia "sub" para NameIdentifier; aceita os dois.</summary>
    public static long? IdUsuario(this ClaimsPrincipal user)
    {
        var sub = user.FindFirst("sub")?.Value ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return long.TryParse(sub, out var id) ? id : null;
    }
}
