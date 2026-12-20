using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Autorizacao;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;

namespace AST.Comercial.Infrastructure.Autorizacao;

/// <summary>
/// Autorização global por perfil × entidade × ação para odata/* e api/*, sem editar controllers.
/// Roda depois do TenantMiddleware (que preenche perfil e escopo no AppDbContext).
/// Sem permissão: 403 { "erro": "Sem permissão para &lt;ação&gt; &lt;entidade&gt;.", "status": 403 }.
/// </summary>
public class AutorizacaoMiddleware(RequestDelegate next, ILogger<AutorizacaoMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context, AppDbContext db, IPermissaoServico permissoes, IModulosEmpresaServico modulos)
    {
        var caminho = context.Request.Path;
        var controlado = caminho.StartsWithSegments("/odata", StringComparison.OrdinalIgnoreCase)
                         || caminho.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase);

        // Rotas anônimas ([AllowAnonymous]: login, refresh, proposta pública) e requisições sem usuário
        // (o AuthorizeFilter responde 401) não passam pela matriz.
        if (!controlado
            || context.GetEndpoint()?.Metadata.GetMetadata<IAllowAnonymous>() is not null
            || db.PerfilAtual is null)
        {
            await next(context);
            return;
        }

        // Vendas integradas ao ERP: o módulo Pedidos fica desativado para a empresa toda, inclusive para o Administrador.
        if (MapaPermissaoRotas.EhRotaDePedidos(caminho)
            && (await modulos.ObterAsync(db.EmpresaIdAtual, context.RequestAborted)).VendasIntegradasErp)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await context.Response.WriteAsJsonAsync(new
            {
                erro = "O módulo Pedidos está desativado: as vendas desta empresa são integradas ao ERP.",
                status = 404
            });
            return;
        }

        // Módulos: desligado na empresa vale para todos (inclusive o Administrador); desligado no perfil, para quem o usa.
        // O Administrador não tem módulos desligados no perfil (a lista dele é sempre vazia).
        if (MapaPermissaoRotas.ModuloDaRota(context.Request.Method, caminho) is { } modulo)
        {
            if (!(await modulos.ObterAsync(db.EmpresaIdAtual, context.RequestAborted)).Ativo(modulo))
            {
                await NegarModuloAsync(context, $"O módulo {ModulosSistema.Rotulo(modulo)} está desativado para a empresa.");
                return;
            }
            if (db.ModulosDesativadosAtual.Contains(modulo))
            {
                await NegarModuloAsync(context, $"Seu perfil não tem acesso ao módulo {ModulosSistema.Rotulo(modulo)}.");
                return;
            }
        }

        // Administrador (e usuário de integração, tratado como Administrador da empresa) sempre passa.
        if (db.PerfilAtual == PerfilUsuario.Administrador)
        {
            await next(context);
            return;
        }

        // Exportação: o front marca as buscas que alimentam o CSV com este cabeçalho. Perfil sem "Exportar" é recusado.
        if (context.Request.Headers.ContainsKey(CabecalhoExportacao) && !db.PermissoesGeraisAtual.Exportar)
        {
            await NegarPermissaoGeralAsync(context, PermissaoGeral.Exportar);
            return;
        }

        var regra = MapaPermissaoRotas.Resolver(context.Request.Method, caminho, context.Request.Query, db.UsuarioIdAtual);
        if (regra.Geral is { } geral && !db.PermissoesGeraisAtual.Tem(geral))
        {
            await NegarPermissaoGeralAsync(context, geral);
            return;
        }
        if (regra.Tipo == TipoRegra.Livre)
        {
            await next(context);
            return;
        }

        IReadOnlyDictionary<string, PermissaoEfetiva> matriz = db.PerfilAcessoIdAtual is { } perfilId
            ? await permissoes.ObterMatrizAsync(db.EmpresaIdAtual, perfilId, context.RequestAborted)
            : new Dictionary<string, PermissaoEfetiva>();

        if (Permitido(regra, matriz, out var entidadeNegada, out var acaoNegada))
        {
            await next(context);
            return;
        }

        string mensagem;
        if (regra.Tipo == TipoRegra.NaoMapeada || regra.Tipo == TipoRegra.SomenteAdministrador)
        {
            mensagem = "Sem permissão para acessar este recurso.";
            logger.LogWarning("Rota sem regra de permissão negada para não-administrador: {Metodo} {Caminho}",
                context.Request.Method, caminho.Value);
        }
        else
        {
            var rotulo = CatalogoEntidades.Todas.FirstOrDefault(e => e.Chave == entidadeNegada)?.Rotulo ?? entidadeNegada ?? "recurso";
            mensagem = $"Sem permissão para {NomeDaAcao(acaoNegada)} {rotulo}.";
        }

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new { erro = mensagem, status = 403 });
    }

    /// <summary>Cabeçalho que marca uma busca feita para exportar a grade (CSV).</summary>
    public const string CabecalhoExportacao = "X-Exportacao";

    private static string DescricaoDaPermissaoGeral(PermissaoGeral g) => g switch
    {
        PermissaoGeral.Exportar => "exportar",
        PermissaoGeral.Importar => "importar planilhas",
        PermissaoGeral.VerAtividadesDeTodos => "ver atividades de todos",
        PermissaoGeral.ConfigurarEtiquetas => "configurar marcadores",
        PermissaoGeral.ConfigurarGrades => "criar abas e alterar colunas das grades",
        _ => "executar esta ação",
    };

    private static async Task NegarModuloAsync(HttpContext context, string mensagem)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new { erro = mensagem, status = 403 });
    }

    private static async Task NegarPermissaoGeralAsync(HttpContext context, PermissaoGeral geral)
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(new { erro = $"Seu perfil não tem permissão para {DescricaoDaPermissaoGeral(geral)}.", status = 403 });
    }

    private static bool Permitido(
        RegraRota regra, IReadOnlyDictionary<string, PermissaoEfetiva> matriz,
        out string? entidadeNegada, out AcaoPermissao acaoNegada)
    {
        entidadeNegada = regra.Entidade;
        acaoNegada = regra.Acao;

        switch (regra.Tipo)
        {
            case TipoRegra.Entidade:
                if (regra.Acao == AcaoPermissao.Ver && regra.LeituraAlternativa is { Length: > 0 })
                    return Tem(matriz, regra.Entidade!, AcaoPermissao.Ver)
                           || regra.LeituraAlternativa.Any(e => Tem(matriz, e, AcaoPermissao.Ver));
                return Tem(matriz, regra.Entidade!, regra.Acao);

            case TipoRegra.EdicaoComercial:
                entidadeNegada = "registros";
                return MapaPermissaoRotas.EntidadesDeRegistro.Any(e =>
                    Tem(matriz, e, AcaoPermissao.Editar) || Tem(matriz, e, AcaoPermissao.Criar));

            case TipoRegra.VerComercialQualquer:
                entidadeNegada = "o histórico";
                return CatalogoEntidades.Todas
                    .Where(e => e.Grupo == CatalogoEntidades.GrupoComercial)
                    .Any(e => Tem(matriz, e.Chave, AcaoPermissao.Ver));

            default: // NaoMapeada e SomenteAdministrador (o administrador já saiu antes)
                return false;
        }
    }

    private static bool Tem(IReadOnlyDictionary<string, PermissaoEfetiva> matriz, string entidade, AcaoPermissao acao)
    {
        if (!matriz.TryGetValue(entidade, out var p)) return false;
        return acao switch
        {
            AcaoPermissao.Ver => p.Ver,
            AcaoPermissao.Criar => p.Criar && p.Ver,
            AcaoPermissao.Editar => p.Editar && p.Ver,
            AcaoPermissao.Excluir => p.Excluir && p.Ver,
            AcaoPermissao.GanharPerder => p.GanharPerder && p.Ver,
            AcaoPermissao.Reabrir => p.Reabrir && p.Ver,
            AcaoPermissao.Mesclar => p.Mesclar && p.Editar && p.Ver,
            _ => false
        };
    }

    private static string NomeDaAcao(AcaoPermissao acao) => acao switch
    {
        AcaoPermissao.Ver => "ver",
        AcaoPermissao.Criar => "criar",
        AcaoPermissao.Editar => "editar",
        AcaoPermissao.Excluir => "excluir",
        AcaoPermissao.GanharPerder => "ganhar ou perder",
        AcaoPermissao.Reabrir => "reabrir",
        AcaoPermissao.Mesclar => "mesclar",
        _ => "acessar"
    };
}
