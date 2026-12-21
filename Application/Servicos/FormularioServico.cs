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
        if (entidade.EntidadeAlvo != alvoAntes && await EmUsoEmModeloAsync(id, ct) is { } modeloUsa)
            throw new RegraNegocioException($"Este formulário está em uso no modelo \"{modeloUsa}\" e precisa continuar sendo de proposta.");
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

    /// <summary>Modelo de documento que usa o formulário (formulário por modelo), se houver.</summary>
    private Task<string?> EmUsoEmModeloAsync(long formularioId, CancellationToken ct)
        => db.ModelosDocumento.Where(m => m.FormularioId == formularioId).Select(m => m.Nome).FirstOrDefaultAsync(ct);
    private Task<string?> EmUsoEmFunilAsync(long formularioId, CancellationToken ct)
        => db.Funis.Where(f => f.FormularioId == formularioId || f.FormularioRapidoId == formularioId).Select(f => f.Nome).FirstOrDefaultAsync(ct);

    public async Task<bool> RemoverAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.Formularios.FirstOrDefaultAsync(f => f.Id == id, ct);
        if (entidade is null) return false;
        if (await EmUsoEmFunilAsync(id, ct) is { } funil)
            throw new RegraNegocioException($"Este formulário está em uso no funil \"{funil}\". Troque o formulário do funil antes de excluir.");
        if (await EmUsoEmModeloAsync(id, ct) is { } modelo)
            throw new RegraNegocioException($"Este formulário está em uso no modelo \"{modelo}\". Troque o formulário do modelo antes de excluir.");
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Seções que o usuário vê (as com "visível para" que não o incluem ficam de fora; administrador vê todas).</summary>
    public IQueryable<SecaoFormulario> ObterSecoes()
    {
        var ocultas = SecoesOcultasDoUsuario();
        return ocultas.Length == 0 ? db.SecoesFormulario.AsNoTracking() : db.SecoesFormulario.AsNoTracking().Where(s => !ocultas.Contains(s.Id));
    }

    // Poucas seções têm restrição: a consulta é pequena e roda uma vez por requisição (o serviço é escopado).
    private long[]? ocultasCache;
    private long[] SecoesOcultasDoUsuario()
        => ocultasCache ??= Application.Campos.VisibilidadeSecoes.SecoesOcultasAsync(db, db.QuemAcessaAtual, CancellationToken.None).GetAwaiter().GetResult().ToArray();

    public async Task<SecaoFormulario> CriarSecaoAsync(Delta<SecaoFormulario> delta, CancellationToken ct = default)
    {
        var entidade = new SecaoFormulario { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        await NormalizarSecaoAsync(entidade, ct);
        db.SecoesFormulario.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<SecaoFormulario?> AtualizarSecaoAsync(long id, Delta<SecaoFormulario> delta, CancellationToken ct = default)
    {
        var entidade = await db.SecoesFormulario.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (entidade is null) return null;
        delta.Patch(entidade);
        await NormalizarSecaoAsync(entidade, ct);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    /// <summary>"Visível para" da seção: sem repetidos, até 500 por lista, ids existentes na empresa (vazio = todos).</summary>
    private async Task NormalizarSecaoAsync(SecaoFormulario s, CancellationToken ct)
    {
        foreach (var l in new[] { s.VisivelParaUsuarios, s.VisivelParaEquipes, s.VisivelParaPerfis })
        {
            var unicos = l.Distinct().ToList();
            l.Clear(); l.AddRange(unicos);
            if (l.Count > 500) throw new RegraNegocioException("Cada lista de \"visível para\" da seção aceita no máximo 500 itens.");
        }
        var usuarios = s.VisivelParaUsuarios; var equipes = s.VisivelParaEquipes; var perfis = s.VisivelParaPerfis;
        if (usuarios.Count > 0 && await db.Usuarios.CountAsync(u => usuarios.Contains(u.Id), ct) != usuarios.Count)
            throw new RegraNegocioException("Algum usuário informado em \"visível para\" da seção não existe ou está inativo.");
        if (equipes.Count > 0 && await db.Equipes.CountAsync(e => equipes.Contains(e.Id), ct) != equipes.Count)
            throw new RegraNegocioException("Alguma equipe informada em \"visível para\" da seção não existe.");
        if (perfis.Count > 0 && await db.PerfisAcesso.CountAsync(p => perfis.Contains(p.Id), ct) != perfis.Count)
            throw new RegraNegocioException("Algum perfil informado em \"visível para\" da seção não existe.");
    }

    public async Task<bool> RemoverSecaoAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.SecoesFormulario.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Campos do formulário, sem os que estão em seções que o usuário não vê.</summary>
    public IQueryable<CampoFormulario> ObterCampos()
    {
        var ocultas = SecoesOcultasDoUsuario();
        return ocultas.Length == 0 ? db.CamposFormulario.AsNoTracking()
            : db.CamposFormulario.AsNoTracking().Where(c => c.SecaoFormularioId == null || !ocultas.Contains(c.SecaoFormularioId.Value));
    }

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
