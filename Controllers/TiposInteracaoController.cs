using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.OData.Query;
using Microsoft.AspNetCore.OData.Routing.Controllers;

namespace AST.Comercial.Controllers;

/// <summary>Tipos de registro de interação da empresa (somente leitura; o cadastro é feito em odata/AdminCadastros/tipos-interacao).</summary>
public class TiposInteracaoController(AppDbContext db) : ODataController
{
    [EnableQuery]
    public IQueryable<TipoInteracao> Get() => db.TiposInteracao.AsNoTracking().OrderBy(t => t.Ordem).ThenBy(t => t.Nome);
}
