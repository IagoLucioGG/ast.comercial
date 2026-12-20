using System.Security.Claims;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Autorizacao;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Infrastructure.Middleware;

/// <summary>
/// Resolve o tenant (empresa), o usuário, o perfil e o escopo de visibilidade da requisição.
/// Suporta JWT Bearer (usuários normais) e API Key header (integração).
///
/// Usuário de integração (X-Api-Key): é autenticado aqui (UseAuthentication não conhece a chave, então o
/// ClaimsPrincipal é montado neste ponto, antes do AuthorizeFilter do MVC) e passa a valer como
/// Administrador da própria empresa: acesso total e escopo Todos, como era antes da matriz de permissões.
///
/// Usuário normal: o perfil NÃO vem da claim do JWT (ficaria desatualizado até o token expirar) e sim do banco
/// (cache de 30 s); usuário inativo/removido recebe 401 mesmo com token ainda válido.
/// </summary>
public class TenantMiddleware(RequestDelegate next)
{
    private const string ApiKeyHeader = "X-Api-Key";

    public async Task InvokeAsync(HttpContext context, AppDbContext db, IPermissaoServico permissoes)
    {
        // 1. Tentar via API Key (usuário de integração)
        if (context.Request.Headers.TryGetValue(ApiKeyHeader, out var apiKey) && !string.IsNullOrWhiteSpace(apiKey))
        {
            var chave = apiKey.ToString();
            var usuario = await db.Usuarios
                .IgnoreQueryFilters()
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.TokenIntegracao == chave && u.Ativo && u.Tipo == TipoUsuario.Integracao);

            if (usuario is not null)
            {
                db.EmpresaIdAtual = usuario.EmpresaId;
                db.UsuarioAtual = usuario.Nome;
                db.UsuarioIdAtual = usuario.Id;
                db.UsuarioNomeAtual = usuario.Nome;
                db.PerfilAtual = PerfilUsuario.Administrador;
                db.IntegracaoAtual = true;

                var identidade = new ClaimsIdentity(
                [
                    new Claim("sub", usuario.Id.ToString()),
                    new Claim("empresa_id", usuario.EmpresaId.ToString()),
                    new Claim("nome", usuario.Nome),
                    new Claim("perfil", nameof(PerfilUsuario.Administrador)),
                    new Claim("tipo", nameof(TipoUsuario.Integracao))
                ], "ApiKey");
                context.User = new ClaimsPrincipal(identidade);

                await next(context);
                return;
            }

            // Chave de API da empresa (Integrações prontas: Zapier, Make, n8n). Age como o usuário de integração dela, com o
            // perfil de acesso dele: o principal montado aqui segue para o ramo do JWT, que carrega o perfil e o escopo do banco.
            if (chave.StartsWith(Application.Servicos.ChavesApiServico.Prefixo, StringComparison.Ordinal) && chave.Length <= 200)
            {
                var hash = Application.Servicos.ChavesApiServico.Hash(chave);
                var registro = await db.ChavesApi.IgnoreQueryFilters().AsNoTracking()
                    .FirstOrDefaultAsync(k => k.Hash == hash && k.Ativo && k.RevogadaEm == null);
                var dono = registro is null ? null : await db.Usuarios.IgnoreQueryFilters().AsNoTracking()
                    .Where(u => u.Id == registro.UsuarioId && u.EmpresaId == registro.EmpresaId && u.Ativo && u.Tipo == TipoUsuario.Integracao)
                    .Select(u => new { u.Id, u.EmpresaId, u.Nome }).FirstOrDefaultAsync();
                if (registro is not null && dono is not null)
                {
                    if (registro.UltimoUsoEm is null || DateTime.UtcNow - registro.UltimoUsoEm > TimeSpan.FromMinutes(5))
                    {
                        var agora = DateTime.UtcNow;
                        await db.ChavesApi.IgnoreQueryFilters().Where(k => k.Id == registro.Id).ExecuteUpdateAsync(s => s.SetProperty(k => k.UltimoUsoEm, agora));
                    }
                    db.ChaveApiIdAtual = registro.Id;
                    context.User = new ClaimsPrincipal(new ClaimsIdentity(
                    [
                        new Claim("sub", dono.Id.ToString()),
                        new Claim("empresa_id", dono.EmpresaId.ToString()),
                        new Claim("nome", dono.Nome),
                        new Claim("tipo", nameof(TipoUsuario.Integracao))
                    ], "ApiKey"));
                }
            }
        }

        // 2. Via JWT Bearer (usuário normal)
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var empresaIdClaim = context.User.FindFirst("empresa_id")?.Value;
            var nomeClaim = context.User.FindFirst("nome")?.Value;

            if (long.TryParse(empresaIdClaim, out var empresaId))
            {
                db.EmpresaIdAtual = empresaId;
                db.UsuarioAtual = nomeClaim ?? "Sistema";
                db.UsuarioNomeAtual = nomeClaim;
                var subClaim = context.User.FindFirst("sub")?.Value
                    ?? context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                db.UsuarioIdAtual = long.TryParse(subClaim, out var usuarioId) ? usuarioId : null;

                if (db.UsuarioIdAtual is { } id)
                {
                    var contexto = await permissoes.ObterContextoUsuarioAsync(empresaId, id, context.RequestAborted);
                    if (contexto is null)
                    {
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        await context.Response.WriteAsJsonAsync(new { erro = "Usuário inativo ou inexistente.", status = 401 });
                        return;
                    }

                    db.PerfilAtual = contexto.Perfil;
                    db.PerfilAcessoIdAtual = contexto.PerfilAcessoId;
                    db.FunisOcultosAtual = contexto.FunisOcultos ?? [];
                    db.EquipesAtual = contexto.Equipes ?? [];
                    db.IntegracaoAtual = contexto.Tipo == TipoUsuario.Integracao;
                    db.PermissoesGeraisAtual = contexto.Gerais ?? PermissoesGerais.Todas;
                    db.ModulosDesativadosAtual = contexto.ModulosDesativados ?? [];
                    await PreencherEscopoAsync(db, permissoes, contexto);
                }
            }
        }

        await next(context);
    }

    /// <summary>Entidades com dono (ResponsavelId) cujos escopos de ver, editar e excluir o servidor aplica.</summary>
    public static readonly string[] EntidadesComEscopo =
    [
        CatalogoEntidades.Negocio, CatalogoEntidades.Atividade, CatalogoEntidades.Cliente,
        CatalogoEntidades.PessoaContato, CatalogoEntidades.Proposta,
    ];

    /// <summary>Define, no contexto da requisição, os escopos do perfil (Administrador = Todos).</summary>
    private static async Task PreencherEscopoAsync(AppDbContext db, IPermissaoServico permissoes, ContextoUsuario contexto)
    {
        if (contexto.Perfil == PerfilUsuario.Administrador || contexto.PerfilAcessoId is not { } perfilId) return;

        var matriz = await permissoes.ObterMatrizAsync(contexto.EmpresaId, perfilId);
        db.UsuariosDaEquipeAtual = contexto.CompanheirosDeEquipe;
        EscopoVisibilidade Ver(string chave) => matriz.TryGetValue(chave, out var p) ? p.Escopo : EscopoVisibilidade.Todos;
        db.EscopoNegocio = Ver(CatalogoEntidades.Negocio);
        db.EscopoAtividade = Ver(CatalogoEntidades.Atividade);
        db.EscopoCliente = Ver(CatalogoEntidades.Cliente);
        db.EscopoContato = Ver(CatalogoEntidades.PessoaContato);
        db.EscopoProposta = Ver(CatalogoEntidades.Proposta);
        db.EscoposEscrita = EntidadesComEscopo
            .Where(matriz.ContainsKey)
            .ToDictionary(c => c, c => (matriz[c].EscopoEditar, matriz[c].EscopoExcluir));

        // "Ver atividades de todos" desligada: o escopo de atividades (ver, editar e excluir) nunca passa de Equipe.
        if (contexto.Gerais is { VerAtividadesDeTodos: false })
        {
            db.EscopoAtividade = PermissoesGerais.LimitarEscopoAtividade(db.EscopoAtividade);
            if (db.EscoposEscrita.TryGetValue(CatalogoEntidades.Atividade, out var esc))
                db.EscoposEscrita[CatalogoEntidades.Atividade] =
                    (PermissoesGerais.LimitarEscopoAtividade(esc.Editar), PermissoesGerais.LimitarEscopoAtividade(esc.Excluir));
        }
    }
}
