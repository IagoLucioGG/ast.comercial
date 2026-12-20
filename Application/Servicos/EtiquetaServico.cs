using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public class EtiquetaServico(AppDbContext db) : IEtiquetaServico
{
    public IQueryable<Etiqueta> ObterTodos()
        => db.Etiquetas.AsNoTracking();

    public async Task<Etiqueta?> ObterPorIdAsync(long id, CancellationToken ct = default)
        => await db.Etiquetas.AsNoTracking().FirstOrDefaultAsync(e => e.Id == id, ct);

    public async Task<Etiqueta> CriarAsync(Delta<Etiqueta> delta, CancellationToken ct = default)
    {
        var entidade = new Etiqueta { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        Normalizar(entidade);
        db.Etiquetas.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<Etiqueta?> AtualizarAsync(long id, Delta<Etiqueta> delta, CancellationToken ct = default)
    {
        var entidade = await db.Etiquetas.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entidade is null) return null;
        delta.Patch(entidade);
        Normalizar(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.Etiquetas.FirstOrDefaultAsync(e => e.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Descrição aparada (até 300) e "Vale para" só com entidades que aceitam etiqueta, sem repetição. Recusa valor inválido.</summary>
    private static void Normalizar(Etiqueta e)
    {
        e.Descricao = string.IsNullOrWhiteSpace(e.Descricao) ? null : e.Descricao.Trim();
        if (e.Descricao is { Length: > 300 }) throw new RegraNegocioException("A descrição da etiqueta deve ter no máximo 300 caracteres.");

        var validas = new List<string>();
        foreach (var bruto in e.ValePara ?? [])
        {
            if (!Enum.TryParse<EntidadeAlvo>(bruto?.Trim(), true, out var alvo) || !Etiqueta.EntidadesPermitidas.Contains(alvo))
                throw new RegraNegocioException($"\"Vale para\" aceita só {string.Join(", ", Etiqueta.EntidadesPermitidas)}; recebido: {bruto}.");
            if (!validas.Contains(alvo.ToString())) validas.Add(alvo.ToString());
        }
        e.ValePara = validas;
    }
}
