using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public class FormularioServico(AppDbContext db) : IFormularioServico
{
    public IQueryable<Formulario> ObterTodos() => db.Formularios.AsNoTracking();

    public async Task<Formulario?> ObterPorIdAsync(long id, CancellationToken ct = default)
        => await db.Formularios.AsNoTracking().FirstOrDefaultAsync(f => f.Id == id, ct);

    public async Task<Formulario> CriarAsync(Delta<Formulario> delta, CancellationToken ct = default)
    {
        var entidade = new Formulario { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        await NormalizarAsync(entidade, 0, ct);
        db.Formularios.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<Formulario?> AtualizarAsync(long id, Delta<Formulario> delta, CancellationToken ct = default)
    {
        var entidade = await db.Formularios.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (entidade is null) return null;
        var alvoAntes = entidade.EntidadeAlvo;
        delta.Patch(entidade);
        if (entidade.EntidadeAlvo != alvoAntes)
        {
            if (await EmUsoEmFunilAsync(id, ct) is { } funil)
                throw new RegraNegocioException($"Este formulário está em uso no funil \"{funil}\" e precisa continuar sendo de negócio.");
        }
        await NormalizarAsync(entidade, id, ct);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    /// <summary>Nome obrigatório; só um formulário padrão ("usado nas telas") por entidade: marcar um desmarca os outros.</summary>
    private async Task NormalizarAsync(Formulario f, long id, CancellationToken ct)
    {
        f.Nome = (f.Nome ?? "").Trim();
        if (f.Nome.Length == 0) throw new RegraNegocioException("Informe o nome do formulário.");
        if (f.Nome.Length > 200) throw new RegraNegocioException("O nome do formulário pode ter até 200 caracteres.");
        if (await db.Formularios.AnyAsync(x => x.Id != id && x.EntidadeAlvo == f.EntidadeAlvo && x.Nome == f.Nome, ct))
            throw new ConflitoNegocioException("Já existe um formulário com este nome para esta entidade.");
        if (!f.Padrao) return;
        foreach (var outro in await db.Formularios.Where(x => x.Id != id && x.EntidadeAlvo == f.EntidadeAlvo && x.Padrao).ToListAsync(ct))
            outro.Padrao = false;
    }

    private Task<string?> EmUsoEmFunilAsync(long formularioId, CancellationToken ct)
        => db.Funis.Where(f => f.FormularioId == formularioId || f.FormularioRapidoId == formularioId).Select(f => f.Nome).FirstOrDefaultAsync(ct);

    public async Task<bool> RemoverAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.Formularios.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (entidade is null) return false;
        if (await EmUsoEmFunilAsync(id, ct) is { } funil)
            throw new RegraNegocioException($"Este formulário está em uso no funil \"{funil}\". Troque o formulário do funil antes de excluir.");
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public IQueryable<SecaoFormulario> ObterSecoes() => db.SecoesFormulario.AsNoTracking();

    public async Task<SecaoFormulario> CriarSecaoAsync(Delta<SecaoFormulario> delta, CancellationToken ct = default)
    {
        var entidade = new SecaoFormulario { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        db.SecoesFormulario.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<SecaoFormulario?> AtualizarSecaoAsync(long id, Delta<SecaoFormulario> delta, CancellationToken ct = default)
    {
        var entidade = await db.SecoesFormulario.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (entidade is null) return null;
        delta.Patch(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverSecaoAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.SecoesFormulario.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public IQueryable<CampoFormulario> ObterCampos() => db.CamposFormulario.AsNoTracking();

    public async Task<CampoFormulario> CriarCampoAsync(Delta<CampoFormulario> delta, CancellationToken ct = default)
    {
        var entidade = new CampoFormulario { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        db.CamposFormulario.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<CampoFormulario?> AtualizarCampoAsync(long id, Delta<CampoFormulario> delta, CancellationToken ct = default)
    {
        var entidade = await db.CamposFormulario.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (entidade is null) return null;
        delta.Patch(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverCampoAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.CamposFormulario.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }
}
