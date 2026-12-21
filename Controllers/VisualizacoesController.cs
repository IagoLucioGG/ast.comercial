using AST.Comercial.Application;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.AspNetCore.OData.Query;
using Microsoft.AspNetCore.OData.Routing.Controllers;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Controllers;

/// <summary>
/// Abas (visualizações salvas) das grades. Quem vê: o dono, o administrador e, se a aba for compartilhada,
/// os usuários e equipes escolhidos (sem ninguém escolhido, todos da empresa). Quem altera ou exclui: o dono,
/// o administrador e, se a aba não estiver travada ("só o dono edita"), quem a vê. Compartilhamento e trava
/// só o dono e o administrador mudam.
/// </summary>
public class VisualizacoesController(AppDbContext db) : ODataController
{
    private static readonly string[] CamposDeCompartilhamento =
        [nameof(VisualizacaoSalva.UsuariosVisiveis), nameof(VisualizacaoSalva.EquipesVisiveis), nameof(VisualizacaoSalva.SomenteDonoEdita)];

    private bool Administrador => db.PerfilAtual == PerfilUsuario.Administrador;

    [EnableQuery]
    public async Task<IQueryable<VisualizacaoSalva>> Get(CancellationToken ct)
    {
        // Poucas abas por empresa: o compartilhamento (listas de ids em texto) é conferido em memória.
        var todas = await db.VisualizacoesSalvas.AsNoTracking().ToListAsync(ct);
        return todas.Where(Visivel).AsQueryable();
    }

    [EnableQuery]
    public async Task<ActionResult<VisualizacaoSalva>> Get(long key, CancellationToken ct)
    {
        var item = await db.VisualizacoesSalvas.AsNoTracking().FirstOrDefaultAsync(v => v.Id == key, ct);
        return item is null || !Visivel(item) ? NotFound() : Ok(item);
    }

    public async Task<ActionResult> Post([FromBody] Delta<VisualizacaoSalva> delta, CancellationToken ct)
    {
        var entidade = new VisualizacaoSalva();
        delta.Patch(entidade);
        entidade.EmpresaId = db.EmpresaIdAtual;
        entidade.CriadoPorId = db.UsuarioIdAtual;
        await ValidarAsync(entidade, ct);

        db.VisualizacoesSalvas.Add(entidade);
        await db.SaveChangesAsync(ct);
        return Created(entidade);
    }

    public async Task<ActionResult> Patch(long key, [FromBody] Delta<VisualizacaoSalva> delta, CancellationToken ct)
    {
        var entidade = await db.VisualizacoesSalvas.FirstOrDefaultAsync(v => v.Id == key, ct);
        if (entidade is null || !Visivel(entidade)) return NotFound();
        if (!PodeEditar(entidade))
            throw new AcessoNegadoException("Só quem criou esta aba pode alterá-la.");
        var alterados = delta.GetChangedPropertyNames().ToHashSet();
        if (!PodeCompartilhar(entidade) && CamposDeCompartilhamento.Any(alterados.Contains))
            throw new AcessoNegadoException("Só quem criou esta aba pode mudar com quem ela é compartilhada.");

        var (dono, empresa, entidadeAlvo) = (entidade.CriadoPorId, entidade.EmpresaId, entidade.EntidadeAlvo);
        delta.Patch(entidade);
        (entidade.CriadoPorId, entidade.EmpresaId, entidade.EntidadeAlvo) = (dono, empresa, entidadeAlvo);
        await ValidarAsync(entidade, ct);
        entidade.AtualizadoEm = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Ok(entidade);
    }

    public async Task<ActionResult> Delete(long key, CancellationToken ct)
    {
        var entidade = await db.VisualizacoesSalvas.FirstOrDefaultAsync(v => v.Id == key, ct);
        if (entidade is null || !Visivel(entidade)) return NotFound();
        if (!PodeEditar(entidade))
            throw new AcessoNegadoException("Só quem criou esta aba pode excluí-la.");

        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private bool Dono(VisualizacaoSalva v) => v.CriadoPorId is { } id && id == db.UsuarioIdAtual;

    private bool Visivel(VisualizacaoSalva v)
    {
        if (Administrador || Dono(v)) return true;
        var usuarios = Ids(v.UsuariosVisiveis);
        var equipes = Ids(v.EquipesVisiveis);
        if (usuarios.Count == 0 && equipes.Count == 0) return true;
        return (db.UsuarioIdAtual is { } eu && usuarios.Contains(eu)) || db.EquipesAtual.Any(equipes.Contains);
    }

    private bool PodeEditar(VisualizacaoSalva v) => Administrador || Dono(v) || !v.SomenteDonoEdita;

    // Aba antiga sem dono: só o administrador muda o compartilhamento.
    private bool PodeCompartilhar(VisualizacaoSalva v) => Administrador || Dono(v);

    private async Task ValidarAsync(VisualizacaoSalva v, CancellationToken ct)
    {
        v.Nome = (v.Nome ?? "").Trim();
        if (v.Nome.Length == 0) throw new RegraNegocioException("Informe o nome da aba.");
        if (v.Nome.Length > 100) throw new RegraNegocioException("O nome da aba pode ter até 100 caracteres.");
        v.EntidadeAlvo = (v.EntidadeAlvo ?? "").Trim();
        if (v.EntidadeAlvo.Length == 0) throw new RegraNegocioException("Informe a tela da aba.");
        if (v.ItensPorPagina is < 1 or > 200) v.ItensPorPagina = 20;

        var usuarios = Ids(v.UsuariosVisiveis);
        var equipes = Ids(v.EquipesVisiveis);
        if (usuarios.Count + equipes.Count > 500) throw new RegraNegocioException("Compartilhe a aba com no máximo 500 usuários e equipes.");
        if (usuarios.Count > 0 && await db.Usuarios.CountAsync(u => usuarios.Contains(u.Id), ct) != usuarios.Count)
            throw new RegraNegocioException("Algum usuário escolhido para ver a aba não existe ou está inativo.");
        if (equipes.Count > 0 && await db.Equipes.CountAsync(e => equipes.Contains(e.Id), ct) != equipes.Count)
            throw new RegraNegocioException("Alguma equipe escolhida para ver a aba não existe.");
        v.UsuariosVisiveis = usuarios.Count == 0 ? null : string.Join(',', usuarios);
        v.EquipesVisiveis = equipes.Count == 0 ? null : string.Join(',', equipes);
    }

    /// <summary>Ids de uma lista separada por vírgula ("3,7"); ignora o que não for número.</summary>
    private static List<long> Ids(string? lista)
        => string.IsNullOrWhiteSpace(lista) ? []
            : lista.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => long.TryParse(s, out var id) ? id : 0).Where(id => id > 0).Distinct().ToList();
}
