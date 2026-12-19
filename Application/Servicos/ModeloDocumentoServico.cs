using System.Text.RegularExpressions;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public class ModeloDocumentoServico(AppDbContext db) : IModeloDocumentoServico
{
    public IQueryable<ModeloDocumento> ObterTodos() => db.ModelosDocumento.AsNoTracking();

    public async Task<ModeloDocumento?> ObterPorIdAsync(long id, CancellationToken ct = default)
        => await db.ModelosDocumento.AsNoTracking()
            .Include(m => m.Secoes.OrderBy(s => s.Ordem))
            .FirstOrDefaultAsync(m => m.Id == id, ct);

    public async Task<ModeloDocumento> CriarAsync(Delta<ModeloDocumento> delta, CancellationToken ct = default)
    {
        var entidade = new ModeloDocumento { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        db.ModelosDocumento.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<ModeloDocumento?> AtualizarAsync(long id, Delta<ModeloDocumento> delta, CancellationToken ct = default)
    {
        var entidade = await db.ModelosDocumento.FirstOrDefaultAsync(m => m.Id == id, ct);
        if (entidade is null) return null;
        delta.Patch(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.ModelosDocumento.FirstOrDefaultAsync(m => m.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public IQueryable<SecaoModelo> ObterSecoes() => db.SecoesModelo.AsNoTracking();

    public async Task<SecaoModelo> CriarSecaoAsync(Delta<SecaoModelo> delta, CancellationToken ct = default)
    {
        var entidade = new SecaoModelo { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        db.SecoesModelo.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<SecaoModelo?> AtualizarSecaoAsync(long id, Delta<SecaoModelo> delta, CancellationToken ct = default)
    {
        var entidade = await db.SecoesModelo.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (entidade is null) return null;
        delta.Patch(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverSecaoAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.SecoesModelo.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Página do documento da proposta com este modelo (pré-visualização; não grava nada).</summary>
    public async Task<string> RenderizarAsync(long modeloId, long registroId, CancellationToken ct = default)
        => (await Documentos.GeradorDocumento.MontarAsync(db, modeloId, registroId, ct))?.Pagina ?? string.Empty;
}