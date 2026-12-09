using System.Text.Json;
using AST.Comercial.Application.Campos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public class ValorCampoRegistroServico(AppDbContext db) : IValorCampoRegistroServico
{
    public async Task<Dictionary<long, object?>> ObterAsync(EntidadeAlvo entidade, long registroId, CancellationToken ct = default)
    {
        await ExigirRegistroAsync(entidade, registroId, ct);
        var valores = await db.ValoresCampo.AsNoTracking()
            .Include(v => v.Campo)
            .Where(v => v.EntidadeAlvo == entidade && v.RegistroId == registroId)
            .ToListAsync(ct);
        return valores.ToDictionary(v => v.CampoId, v => ConversorValorCampo.Ler(v, v.Campo.Tipo));
    }

    public async Task SalvarAsync(EntidadeAlvo entidade, long registroId, IReadOnlyDictionary<long, JsonElement> valores, CancellationToken ct = default)
    {
        await ExigirRegistroAsync(entidade, registroId, ct);
        if (valores.Count == 0) return;

        var ids = valores.Keys.ToList();
        var campos = await db.Campos.Include(c => c.Opcoes).Where(c => ids.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var existentes = await db.ValoresCampo.IgnoreQueryFilters()
            .Where(v => v.EmpresaId == db.EmpresaIdAtual && v.EntidadeAlvo == entidade && v.RegistroId == registroId && ids.Contains(v.CampoId))
            .ToDictionaryAsync(v => v.CampoId, ct);

        foreach (var (campoId, valor) in valores)
        {
            if (!campos.TryGetValue(campoId, out var campo))
                throw new RegraNegocioException($"Campo {campoId} não encontrado.");
            if (campo.EntidadeAlvo != entidade)
                throw new RegraNegocioException($"O campo \"{campo.Nome}\" não pertence a esta entidade.");
            if (campo.Nativo)
                throw new RegraNegocioException($"O campo \"{campo.Nome}\" é nativo e é gravado junto com o cadastro.");
            // Campo calculado: o valor vem da fórmula (recalculada ao salvar); o que veio da tela é ignorado.
            if (!string.IsNullOrWhiteSpace(campo.Formula) && Infrastructure.Formulas.RecalculadorFormulas.TipoAceitaFormula(campo.Tipo))
                continue;

            existentes.TryGetValue(campoId, out var vc);
            if (ConversorValorCampo.EhVazio(valor))
            {
                if (campo.Obrigatorio) throw new RegraNegocioException($"Preencha o campo \"{campo.Nome}\".");
                if (vc is not null) { ConversorValorCampo.Limpar(vc); vc.Ativo = false; vc.AtualizadoEm = DateTime.UtcNow; }
                continue;
            }

            if (vc is null)
            {
                vc = new ValorCampo { EmpresaId = db.EmpresaIdAtual, CampoId = campoId, CampoChave = campo.Chave, RegistroId = registroId, EntidadeAlvo = entidade };
                db.ValoresCampo.Add(vc);
            }
            ConversorValorCampo.Aplicar(vc, campo, valor, campo.Opcoes);
            vc.Ativo = true;
            vc.AtualizadoEm = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>O registro precisa existir na empresa atual (os filtros globais do EF já isolam o tenant).</summary>
    private async Task ExigirRegistroAsync(EntidadeAlvo entidade, long id, CancellationToken ct)
    {
        var existe = entidade switch
        {
            EntidadeAlvo.Cliente => await db.Clientes.AnyAsync(x => x.Id == id, ct),
            EntidadeAlvo.Negocio => await db.Negocios.AnyAsync(x => x.Id == id, ct),
            EntidadeAlvo.PessoaContato => await db.PessoasContato.AnyAsync(x => x.Id == id, ct),
            EntidadeAlvo.Produto => await db.Produtos.AnyAsync(x => x.Id == id, ct),
            EntidadeAlvo.Proposta => await db.Propostas.AnyAsync(x => x.Id == id, ct),
            EntidadeAlvo.Atividade => await db.Atividades.AnyAsync(x => x.Id == id, ct),
            _ => throw new RegraNegocioException("Campos personalizados não estão disponíveis para esta entidade.")
        };
        if (!existe) throw new KeyNotFoundException($"{entidade} {id} não encontrado.");
    }
}
