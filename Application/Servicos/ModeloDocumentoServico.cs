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
        entidade.EmpresaId = db.EmpresaIdAtual;
        await AplicarRegrasAsync(entidade, ct);
        db.ModelosDocumento.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<ModeloDocumento?> AtualizarAsync(long id, Delta<ModeloDocumento> delta, CancellationToken ct = default)
    {
        var entidade = await db.ModelosDocumento.FirstOrDefaultAsync(m => m.Id == id, ct);
        if (entidade is null) return null;
        var empresa = entidade.EmpresaId;
        delta.Patch(entidade);
        entidade.EmpresaId = empresa;
        try { await AplicarRegrasAsync(entidade, ct); }
        catch { await db.Entry(entidade).ReloadAsync(ct); throw; }
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    /// <summary>
    /// Equipes e funis existem; padrão nos funis só entre os funis permitidos. Um padrão da empresa e um padrão por
    /// funil: marcar este tira a marca dos outros modelos.
    /// </summary>
    private async Task AplicarRegrasAsync(ModeloDocumento m, CancellationToken ct)
    {
        if (!Enum.IsDefined(m.Tipo)) throw new RegraNegocioException("Tipo inválido: use Proposta ou Documento.");
        if (m.FormularioId is { } formularioId && !await db.Formularios.AnyAsync(f => f.Id == formularioId && f.EntidadeAlvo == EntidadeAlvo.Proposta, ct))
            throw new RegraNegocioException("O formulário do modelo precisa ser um formulário de proposta.");
        m.EquipesPermitidas = [.. m.EquipesPermitidas.Distinct()];
        m.FunisPermitidos = [.. m.FunisPermitidos.Distinct()];
        m.FunisPadrao = [.. m.FunisPadrao.Distinct()];
        if (m.EquipesPermitidas.Count > 0)
        {
            var equipes = m.EquipesPermitidas;
            if (await db.Equipes.CountAsync(e => equipes.Contains(e.Id), ct) != equipes.Count)
                throw new RegraNegocioException("Há equipe que não existe entre as equipes do modelo.");
        }
        var funis = m.FunisPermitidos.Union(m.FunisPadrao).ToList();
        if (funis.Count > 0 && await db.Funis.CountAsync(f => funis.Contains(f.Id), ct) != funis.Count)
            throw new RegraNegocioException("Há funil que não existe entre os funis do modelo.");
        if (m.FunisPermitidos.Count > 0 && m.FunisPadrao.Except(m.FunisPermitidos).Any())
            throw new RegraNegocioException("O modelo só pode ser padrão em funis em que ele pode ser usado.");

        var outros = await db.ModelosDocumento.Where(x => x.Id != m.Id && x.EntidadeAlvo == m.EntidadeAlvo && x.Tipo == m.Tipo
            && (x.Padrao || x.FunisPadrao.Count > 0)).ToListAsync(ct);
        foreach (var o in outros)
        {
            if (m.Padrao) o.Padrao = false;
            if (o.FunisPadrao.Any(m.FunisPadrao.Contains)) o.FunisPadrao = [.. o.FunisPadrao.Where(f => !m.FunisPadrao.Contains(f))];
        }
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

    public async Task<ModeloDocumento?> DuplicarAsync(long id, CancellationToken ct = default)
    {
        var o = await db.ModelosDocumento.AsNoTracking().Include(m => m.Secoes).FirstOrDefaultAsync(m => m.Id == id, ct);
        if (o is null) return null;
        var nome = $"Cópia de {o.Nome}";
        var copia = new ModeloDocumento
        {
            EmpresaId = db.EmpresaIdAtual, Nome = nome.Length > 300 ? nome[..300] : nome, Descricao = o.Descricao, EntidadeAlvo = o.EntidadeAlvo, Tipo = o.Tipo, FormularioId = o.FormularioId,
            Ordem = o.Ordem, CabecalhoHtml = o.CabecalhoHtml, RodapeHtml = o.RodapeHtml, MargemSuperior = o.MargemSuperior,
            MargemInferior = o.MargemInferior, MargemLateral = o.MargemLateral, QuebraEntreSecoes = o.QuebraEntreSecoes,
            AlturaCabecalho = o.AlturaCabecalho, AlturaRodape = o.AlturaRodape, NumerarPaginas = o.NumerarPaginas,
            EquipesPermitidas = [.. o.EquipesPermitidas], FunisPermitidos = [.. o.FunisPermitidos],
            // A cópia nunca nasce padrão (o original continua sendo).
            Padrao = false, FunisPadrao = [],
            Secoes = o.Secoes.Where(s => s.Ativo).OrderBy(s => s.Ordem)
                .Select(s => new SecaoModelo { EmpresaId = db.EmpresaIdAtual, Nome = s.Nome, Ordem = s.Ordem, ConteudoHtml = s.ConteudoHtml }).ToList(),
        };
        db.ModelosDocumento.Add(copia);
        await db.SaveChangesAsync(ct);
        return copia;
    }

    /// <summary>Página do documento da proposta com este modelo (pré-visualização; não grava nada).</summary>
    public async Task<string> RenderizarAsync(long modeloId, long registroId, CancellationToken ct = default)
        => (await Documentos.GeradorDocumento.MontarAsync(db, modeloId, registroId, ct))?.Pagina ?? string.Empty;
}