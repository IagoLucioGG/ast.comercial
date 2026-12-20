using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Autorizacao;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace AST.Comercial.Infrastructure.Autorizacao;

/// <summary>
/// Leitura da matriz de permissões e do contexto do usuário, com cache em memória.
/// A matriz fica 2 min em cache por (empresa, perfil de acesso); o contexto do usuário, 30 s.
/// Salvar permissões ou perfis descarta o cache da empresa nesta instância (versão por empresa).
/// </summary>
public class PermissaoServico(AppDbContext db, IMemoryCache cache) : IPermissaoServico
{
    private static readonly TimeSpan TtlMatriz = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan TtlUsuario = TimeSpan.FromSeconds(30);

    private sealed record Holder(ContextoUsuario? Valor);

    private int Versao(long empresaId) => cache.TryGetValue($"permver:{empresaId}", out int v) ? v : 0;
    private string ChaveMatriz(long empresaId, long perfilId) => $"perm:{empresaId}:{Versao(empresaId)}:{perfilId}";
    private string ChaveUsuario(long empresaId, long usuarioId) => $"permusr:{empresaId}:{Versao(empresaId)}:{usuarioId}";

    public async Task<IReadOnlyDictionary<string, PermissaoEfetiva>> ObterMatrizAsync(
        long empresaId, long perfilAcessoId, CancellationToken ct = default)
    {
        var chave = ChaveMatriz(empresaId, perfilAcessoId);
        if (cache.TryGetValue(chave, out IReadOnlyDictionary<string, PermissaoEfetiva>? existente) && existente is not null)
            return existente;

        var linhas = await db.PermissoesPerfil
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && p.Ativo && p.PerfilAcessoId == perfilAcessoId)
            .ToListAsync(ct);

        IReadOnlyDictionary<string, PermissaoEfetiva> matriz = linhas
            .GroupBy(p => p.Entidade)
            .ToDictionary(g => g.Key, g => Converter(g.First()));

        cache.Set(chave, matriz, TtlMatriz);
        return matriz;
    }

    public static PermissaoEfetiva Converter(PermissaoPerfil p)
        => new(p.PodeVer, p.PodeCriar, p.PodeEditar, p.PodeExcluir, p.Escopo, p.EscopoEditar, p.EscopoExcluir, p.PodeGanharPerder, p.PodeReabrir, p.PodeRemanejar, p.PodeMesclar);

    public async Task<ContextoUsuario?> ObterContextoUsuarioAsync(long empresaId, long usuarioId, CancellationToken ct = default)
    {
        var chave = ChaveUsuario(empresaId, usuarioId);
        if (cache.TryGetValue(chave, out Holder? existente) && existente is not null)
            return existente.Valor;

        var usuario = await db.Usuarios
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(u => u.Id == usuarioId && u.EmpresaId == empresaId && u.Ativo)
            .Select(u => new { u.Nome, u.Perfil, u.Tipo, u.PerfilAcessoId })
            .FirstOrDefaultAsync(ct);

        ContextoUsuario? contexto = null;
        if (usuario is not null)
        {
            // Perfil de acesso do usuário; sem vínculo (dado antigo), o perfil padrão do tipo base.
            var perfil = await db.PerfisAcesso.IgnoreQueryFilters().AsNoTracking()
                .Where(p => p.EmpresaId == empresaId && p.Ativo
                    && (usuario.PerfilAcessoId != null ? p.Id == usuario.PerfilAcessoId : p.Padrao && p.Base == usuario.Perfil))
                .Select(p => new { p.Id, p.Nome, p.Administrador, p.PodeExportar, p.PodeImportar, p.VerAtividadesDeTodos, p.PodeConfigurarEtiquetas, p.PodeConfigurarGrades, p.ClientesDeNegociosDaEquipe, p.ModulosDesativados })
                .FirstOrDefaultAsync(ct);

            var equipes = await db.MembrosEquipe
                .IgnoreQueryFilters()
                .AsNoTracking()
                .Where(m => m.EmpresaId == empresaId && m.Ativo && m.UsuarioId == usuarioId && m.Equipe.Ativo)
                .Select(m => m.EquipeId)
                .ToListAsync(ct);

            var companheiros = equipes.Count == 0
                ? []
                : await db.MembrosEquipe
                    .IgnoreQueryFilters()
                    .AsNoTracking()
                    .Where(m => m.EmpresaId == empresaId && m.Ativo && equipes.Contains(m.EquipeId) && m.Usuario.Ativo)
                    .Select(m => m.UsuarioId)
                    .Distinct()
                    .ToListAsync(ct);

            // O perfil de acesso decide se é administrador; sem perfil cadastrado, vale o tipo base.
            var tipoBase = perfil is null
                ? usuario.Perfil
                : perfil.Administrador ? PerfilUsuario.Administrador
                : usuario.Perfil == PerfilUsuario.Administrador ? PerfilUsuario.Gerente : usuario.Perfil;

            // Funis com acesso restrito em que o usuário não está (por ele, por equipe ou pelo perfil).
            long[] funisOcultos = [];
            if (tipoBase != PerfilUsuario.Administrador)
            {
                var restritos = await db.Funis.IgnoreQueryFilters().AsNoTracking()
                    .Where(f => f.EmpresaId == empresaId && f.Ativo
                        && (f.UsuariosPermitidos.Count > 0 || f.EquipesPermitidas.Count > 0 || f.PerfisPermitidos.Count > 0))
                    .Select(f => new { f.Id, f.UsuariosPermitidos, f.EquipesPermitidas, f.PerfisPermitidos })
                    .ToListAsync(ct);
                funisOcultos = [.. restritos
                    .Where(f => !f.UsuariosPermitidos.Contains(usuarioId)
                        && !f.EquipesPermitidas.Any(equipes.Contains)
                        && !(perfil is not null && f.PerfisPermitidos.Contains(perfil.Id)))
                    .Select(f => f.Id)];
            }

            contexto = new ContextoUsuario(usuarioId, empresaId, usuario.Nome, tipoBase, usuario.Tipo, [.. companheiros],
                perfil?.Id, perfil?.Nome, funisOcultos, [.. equipes],
                perfil is null || perfil.Administrador
                    ? PermissoesGerais.Todas
                    : new PermissoesGerais(perfil.PodeExportar, perfil.PodeImportar, perfil.VerAtividadesDeTodos,
                        perfil.PodeConfigurarEtiquetas, perfil.PodeConfigurarGrades, perfil.ClientesDeNegociosDaEquipe),
                perfil is null || perfil.Administrador ? [] : ModulosSistema.Ler(perfil.ModulosDesativados));
        }

        cache.Set(chave, new Holder(contexto), TtlUsuario);
        return contexto;
    }

    public void InvalidarEmpresa(long empresaId)
        => cache.Set($"permver:{empresaId}", Versao(empresaId) + 1);
}
