using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Autorizacao;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace AST.Comercial.Infrastructure.Autorizacao;

public class ModulosEmpresaServico(AppDbContext db, IMemoryCache cache) : IModulosEmpresaServico
{
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);

    private static string Chave(long empresaId) => $"modulos-empresa:{empresaId}";

    public async Task<ModulosEmpresa> ObterAsync(long empresaId, CancellationToken ct = default)
    {
        if (cache.TryGetValue(Chave(empresaId), out ModulosEmpresa? emCache) && emCache is not null) return emCache;

        // Empresa não tem filtro global de tenant: restringe pelo Id.
        var modulos = await db.Empresas.AsNoTracking()
            .Where(e => e.Id == empresaId)
            .Select(e => new { e.VendasIntegradasErp, e.NomeErp, e.ModulosDesativados })
            .FirstOrDefaultAsync(ct) is { } linha
                ? new ModulosEmpresa(linha.VendasIntegradasErp, linha.NomeErp, ModulosSistema.Ler(linha.ModulosDesativados))
                : new ModulosEmpresa(false, null);

        cache.Set(Chave(empresaId), modulos, Ttl);
        return modulos;
    }

    public void Invalidar(long empresaId) => cache.Remove(Chave(empresaId));
}
