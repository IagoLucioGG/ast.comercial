using AST.Comercial.Domain.Autorizacao;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Infrastructure.Data;

/// <summary>
/// Perfis padrão (um por <see cref="PerfilUsuario"/>) e a matriz padrão de cada perfil × entidade.
/// Idempotente: só cria o que falta (perfis padrão, pares perfil × entidade, vínculo dos usuários),
/// nunca altera o que o administrador já ajustou.
/// </summary>
public static class SeedPermissoes
{
    private static readonly (PerfilUsuario Tipo, string Nome, string Descricao)[] Padroes =
    [
        (PerfilUsuario.Administrador, "Administrador", "Acesso total, inclusive às configurações."),
        (PerfilUsuario.Gerente, "Gestor comercial", "Vê e gerencia todos os registros comerciais; consulta as configurações."),
        (PerfilUsuario.Vendedor, "Vendedor", "Trabalha os próprios negócios e atividades; consulta clientes e produtos."),
        (PerfilUsuario.Visualizador, "Visualizador", "Somente leitura dos registros comerciais."),
    ];

    public static async Task SeedAsync(AppDbContext db, long empresaId)
    {
        var perfis = await db.PerfisAcesso.IgnoreQueryFilters()
            .Where(p => p.EmpresaId == empresaId && p.Padrao)
            .ToListAsync();

        var ordem = 0;
        foreach (var (tipo, nome, descricao) in Padroes)
        {
            ordem++;
            if (perfis.Any(p => p.Base == tipo)) continue;
            var novo = new PerfilAcesso
            {
                EmpresaId = empresaId, Nome = nome, Descricao = descricao, Ordem = ordem,
                Base = tipo, Padrao = true, Administrador = tipo == PerfilUsuario.Administrador,
            };
            db.PerfisAcesso.Add(novo);
            perfis.Add(novo);
        }
        await db.SaveChangesAsync();

        // Linhas antigas (sem perfil de acesso) passam a apontar para o perfil padrão do mesmo tipo.
        var orfas = await db.PermissoesPerfil.IgnoreQueryFilters()
            .Where(p => p.EmpresaId == empresaId && p.PerfilAcessoId == null)
            .ToListAsync();
        foreach (var l in orfas)
            l.PerfilAcessoId = perfis.FirstOrDefault(p => p.Base == l.Perfil)?.Id;

        // Usuários sem perfil de acesso recebem o padrão do tipo deles.
        var usuarios = await db.Usuarios.IgnoreQueryFilters()
            .Where(u => u.EmpresaId == empresaId && u.PerfilAcessoId == null)
            .ToListAsync();
        foreach (var u in usuarios)
            u.PerfilAcessoId = perfis.FirstOrDefault(p => p.Base == u.Perfil)?.Id;

        var existentes = await db.PermissoesPerfil.IgnoreQueryFilters()
            .Where(p => p.EmpresaId == empresaId && p.PerfilAcessoId != null)
            .Select(p => new { p.PerfilAcessoId, p.Entidade })
            .ToListAsync();
        var jaTem = existentes.Select(e => (e.PerfilAcessoId!.Value, e.Entidade)).ToHashSet();
        foreach (var l in orfas.Where(o => o.PerfilAcessoId != null)) jaTem.Add((l.PerfilAcessoId!.Value, l.Entidade));

        foreach (var perfil in perfis)
        {
            foreach (var entidade in CatalogoEntidades.Todas)
            {
                if (jaTem.Contains((perfil.Id, entidade.Chave))) continue;
                db.PermissoesPerfil.Add(Nova(empresaId, perfil, entidade));
            }
        }

        await db.SaveChangesAsync();
    }

    /// <summary>Linha da matriz padrão de um perfil (também usada ao criar perfil sem modelo).</summary>
    public static PermissaoPerfil Nova(long empresaId, PerfilAcesso perfil, EntidadePermissionavel entidade)
    {
        var (ver, criar, editar, excluir, escopo) = Padrao(perfil.Administrador ? PerfilUsuario.Administrador : perfil.Base, entidade);
        var ehNegocio = entidade.Chave == CatalogoEntidades.Negocio;
        return new PermissaoPerfil
        {
            EmpresaId = empresaId,
            Perfil = perfil.Base,
            PerfilAcessoId = perfil.Id,
            Entidade = entidade.Chave,
            PodeVer = ver,
            PodeCriar = criar,
            PodeEditar = editar,
            PodeExcluir = excluir,
            Escopo = escopo,
            EscopoEditar = escopo,
            EscopoExcluir = escopo,
            PodeGanharPerder = !ehNegocio || editar,
            PodeReabrir = !ehNegocio || perfil.Base is PerfilUsuario.Administrador or PerfilUsuario.Gerente,
            PodeRemanejar = !ehNegocio || editar,
            // Mesclar elimina um dos registros: por padrão vale o mesmo que excluir.
            PodeMesclar = excluir && CatalogoEntidades.PodeMesclar(entidade.Chave),
        };
    }

    private static (bool Ver, bool Criar, bool Editar, bool Excluir, EscopoVisibilidade Escopo) Padrao(
        PerfilUsuario perfil, EntidadePermissionavel e)
    {
        var chave = e.Chave;
        var comercial = e.Grupo == CatalogoEntidades.GrupoComercial;

        switch (perfil)
        {
            case PerfilUsuario.Administrador:
                return (true, true, true, true, EscopoVisibilidade.Todos);

            case PerfilUsuario.Gerente:
                if (comercial) return (true, true, true, true, EscopoVisibilidade.Todos);
                return (true, false, false, false, EscopoVisibilidade.Todos);

            case PerfilUsuario.Vendedor:
                switch (chave)
                {
                    case CatalogoEntidades.Cliente:
                    case CatalogoEntidades.PessoaContato:
                    case CatalogoEntidades.Proposta:
                    case CatalogoEntidades.Pedido:
                        return (true, true, true, false, EscopoVisibilidade.Todos);
                    case CatalogoEntidades.Negocio:
                    case CatalogoEntidades.Atividade:
                        return (true, true, true, false, EscopoVisibilidade.Proprios);
                    case CatalogoEntidades.Produto:
                    case CatalogoEntidades.ListaPreco:
                    case CatalogoEntidades.Etiqueta:
                        return (true, false, false, false, EscopoVisibilidade.Todos);
                    case CatalogoEntidades.Meta:
                    case CatalogoEntidades.PainelRelatorio:
                        return (true, false, false, false, EscopoVisibilidade.Proprios);
                    default:
                        return (false, false, false, false, EscopoVisibilidade.Todos);
                }

            default: // Visualizador
                if (comercial && chave != CatalogoEntidades.Importacao)
                    return (true, false, false, false, EscopoVisibilidade.Todos);
                return (false, false, false, false, EscopoVisibilidade.Todos);
        }
    }
}
