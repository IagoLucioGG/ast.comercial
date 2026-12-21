using AST.Comercial.Domain.Autorizacao;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OData.Query;
using Microsoft.AspNetCore.OData.Routing.Controllers;
using Microsoft.EntityFrameworkCore;
namespace AST.Comercial.Controllers;
/// <summary>
/// Auditoria (somente leitura). RegistroAlteracao não é EntidadeBase, então não há filtro global de tenant:
/// o isolamento é feito aqui, por EmpresaId. Linhas antigas sem empresa (EmpresaId nulo) não são exibidas.
/// Quem não é administrador não vê os valores antigos (<c>DadosAntes</c>) dos campos do sistema marcados como dado pessoal (LGPD):
/// o valor sai trocado por "[OCULTO]". Os valores de campos personalizados nunca são guardados em <c>DadosAntes</c>.
/// </summary>
public class RegistrosAlteracaoController(AppDbContext db) : ODataController
{
    public const string Oculto = "[OCULTO]";

    private IQueryable<RegistroAlteracao> DaEmpresa()
        => db.RegistrosAlteracao.AsNoTracking().Where(r => r.EmpresaId == db.EmpresaIdAtual && db.EmpresaIdAtual > 0);

    /// <summary>
    /// A leitura da empresa; para quem não é administrador, com <c>DadosAntes</c> sem os valores dos campos do sistema marcados.
    /// A troca é feita no banco (jsonb), antes de o OData filtrar, ordenar e paginar, então vale para qualquer consulta.
    /// </summary>
    private async Task<IQueryable<RegistroAlteracao>> LeituraAsync(CancellationToken ct)
    {
        if (db.PerfilAtual is null or PerfilUsuario.Administrador || db.EmpresaIdAtual <= 0) return DaEmpresa();
        var marcados = (await db.Campos.IgnoreQueryFilters().AsNoTracking()
                .Where(c => c.EmpresaId == db.EmpresaIdAtual && c.Nativo && c.DadoPessoal).Select(c => new { c.EntidadeAlvo, c.Chave }).ToListAsync(ct))
            .GroupBy(c => c.EntidadeAlvo)
            .ToDictionary(g => g.Key, g => g.Select(c => ContextoFormula.Apelido(c.Chave, g.Key)).Distinct().ToArray());
        if (marcados.Count == 0) return DaEmpresa();

        var parametros = new List<object> { db.EmpresaIdAtual };
        var ramos = new System.Text.StringBuilder();
        foreach (var (entidade, propriedades) in marcados)
        {
            var e = parametros.Count; parametros.Add(entidade.ToString());
            var k = parametros.Count; parametros.Add(propriedades);
            ramos.Append($@" WHEN r.""EntidadeAlvo"" = {{{e}}} THEN (r.""DadosAntes"" - {{{k}}}::text[]) || COALESCE((SELECT jsonb_object_agg(x, to_jsonb('{Oculto}'::text)) FROM jsonb_object_keys(r.""DadosAntes"") AS x WHERE x = ANY({{{k}}}::text[])), jsonb_build_object())");
        }
        var sql = $@"SELECT r.""Id"", r.""Acao"", r.""DadosDepois"", r.""DataHora"", r.""EmpresaId"", r.""EntidadeAlvo"", r.""RegistroId"", r.""NegocioId"", r.""TipoInteracaoId"",
                r.""Titulo"", r.""Usuario"", r.""UsuarioId"", r.""UsuarioNome"",
                CASE WHEN r.""DadosAntes"" IS NULL OR jsonb_typeof(r.""DadosAntes"") <> 'object' THEN r.""DadosAntes""{ramos} ELSE r.""DadosAntes"" END AS ""DadosAntes""
            FROM ""RegistroAlteracao"" AS r WHERE r.""EmpresaId"" = {{0}}";
        return db.RegistrosAlteracao.FromSqlRaw(sql, parametros.ToArray()).AsNoTracking();
    }

    [EnableQuery(MaxTop = 100, PageSize = 100)]
    public async Task<IQueryable<RegistroAlteracao>> Get(CancellationToken ct) => await LeituraAsync(ct);
    [EnableQuery]
    public async Task<ActionResult<RegistroAlteracao>> Get(long key, CancellationToken ct)
    {
        var resultado = await (await LeituraAsync(ct)).FirstOrDefaultAsync(r => r.Id == key, ct);
        return resultado is null ? NotFound() : Ok(resultado);
    }
}
