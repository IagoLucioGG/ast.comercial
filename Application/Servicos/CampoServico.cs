using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public class CampoServico(AppDbContext db) : ICampoServico
{
    public IQueryable<Campo> ObterTodos()
        => db.Campos.AsNoTracking();

    public async Task<Campo?> ObterPorIdAsync(long id, CancellationToken ct = default)
        => await db.Campos.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<Campo> CriarAsync(Delta<Campo> delta, CancellationToken ct = default)
    {
        var entidade = new Campo { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        entidade.Nome = (entidade.Nome ?? "").Trim();
        if (entidade.Nome.Length == 0) throw new RegraNegocioException("Informe o nome do campo.");
        NormalizarFormulas(entidade);

        // Chave legível (Negocio_Comissao): é o nome do campo nas fórmulas ($campos.Comissao) e não muda ao renomear.
        var chaves = (await db.Campos.IgnoreQueryFilters().Where(c => c.EmpresaId == db.EmpresaIdAtual).Select(c => c.Chave).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        entidade.GerarChaveLegivel(chaves);

        db.Campos.Add(entidade);
        await db.SaveChangesAsync(ct);
        if (!string.IsNullOrWhiteSpace(entidade.Formula)) await RecalcularTodosAsync(entidade.EntidadeAlvo, ct);
        return entidade;
    }

    public async Task<Campo?> AtualizarAsync(long id, Delta<Campo> delta, CancellationToken ct = default)
    {
        var entidade = await db.Campos.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (entidade is null) return null;
        var (chave, entidadeAlvo, nativo, formulaAntes, tipoAntes) = (entidade.Chave, entidade.EntidadeAlvo, entidade.Nativo, entidade.Formula, entidade.Tipo);
        delta.Patch(entidade);
        // A chave identifica o campo nas fórmulas e nos valores gravados: não muda por PATCH.
        (entidade.Chave, entidade.EntidadeAlvo, entidade.Nativo) = (chave, entidadeAlvo, nativo);
        entidade.Nome = (entidade.Nome ?? "").Trim();
        if (entidade.Nome.Length == 0) throw new RegraNegocioException("Informe o nome do campo.");
        if (entidade.Tipo != tipoAntes)
        {
            if (nativo) throw new RegraNegocioException("O tipo de um campo do sistema não pode ser alterado.");
            // Os valores ficam na coluna do tipo antigo: trocar o tipo apagaria o que já foi preenchido.
            if (await db.ValoresCampo.AnyAsync(v => v.CampoId == id && v.Ativo, ct) && string.IsNullOrWhiteSpace(entidade.Formula))
                throw new RegraNegocioException("Este campo já tem valores preenchidos e não pode mudar de tipo. Crie um campo novo com o tipo desejado.");
        }
        NormalizarFormulas(entidade);
        await db.SaveChangesAsync(ct);
        if (entidade.Formula != formulaAntes || (entidade.Formula is not null && entidade.Tipo != tipoAntes))
            await RecalcularTodosAsync(entidade.EntidadeAlvo, ct);
        return entidade;
    }

    /// <summary>
    /// Fórmula vazia vira null (o PATCH com "" remove a fórmula); confere a sintaxe de todas as fórmulas
    /// e as regras do cálculo: campo calculado não pode ser nativo nem lista, e é sempre somente leitura.
    /// </summary>
    private static void NormalizarFormulas(Campo c)
    {
        static string? Limpa(string? f) => string.IsNullOrWhiteSpace(f) ? null : f.Trim();
        c.Formula = Limpa(c.Formula);
        c.FormulaVisibilidade = Limpa(c.FormulaVisibilidade);
        c.FormulaObrigatoriedade = Limpa(c.FormulaObrigatoriedade);
        c.FormulaSomenteLeitura = Limpa(c.FormulaSomenteLeitura);

        foreach (var (rotulo, formula) in new[]
                 {
                     ("cálculo", c.Formula), ("visibilidade", c.FormulaVisibilidade),
                     ("obrigatoriedade", c.FormulaObrigatoriedade), ("bloqueio", c.FormulaSomenteLeitura),
                 })
        {
            if (formula is { Length: > 4000 }) throw new RegraNegocioException($"A fórmula de {rotulo} pode ter até 4.000 caracteres.");
            if (Infrastructure.Formulas.AvaliadorFormula.ValidarSintaxe(formula) is { } erro)
                throw new RegraNegocioException($"Fórmula de {rotulo}: {erro}");
        }

        if (c.Formula is null) return;
        if (c.Nativo) throw new RegraNegocioException("Campos nativos não aceitam fórmula de cálculo.");
        if (!Infrastructure.Formulas.RecalculadorFormulas.TipoAceitaFormula(c.Tipo))
            throw new RegraNegocioException("Este tipo de campo não aceita fórmula de cálculo (listas e imagens são escolhidas pelo usuário).");
        c.SomenteLeitura = true;
        c.Obrigatorio = false; // o valor vem da fórmula; exigir preenchimento travaria o cadastro
    }

    /// <summary>Recalcula os campos com fórmula de todos os registros da entidade (ao criar ou mudar uma fórmula).</summary>
    private async Task RecalcularTodosAsync(EntidadeAlvo alvo, CancellationToken ct)
    {
        if (!Infrastructure.Formulas.RecalculadorFormulas.Entidades.Contains(alvo)) return;
        var empresa = db.EmpresaIdAtual;
        IQueryable<EntidadeBase> registros = alvo switch
        {
            EntidadeAlvo.Cliente => db.Clientes.IgnoreQueryFilters(),
            EntidadeAlvo.Negocio => db.Negocios.IgnoreQueryFilters(),
            EntidadeAlvo.PessoaContato => db.PessoasContato.IgnoreQueryFilters(),
            EntidadeAlvo.Produto => db.Produtos.IgnoreQueryFilters(),
            EntidadeAlvo.Proposta => db.Propostas.IgnoreQueryFilters(),
            _ => db.Atividades.IgnoreQueryFilters(),
        };
        var ids = await registros.Where(r => r.EmpresaId == empresa && r.Ativo).Select(r => r.Id).ToListAsync(ct);
        await new Infrastructure.Formulas.RecalculadorFormulas(db).RecalcularAsync(alvo, empresa, ids, ct);
    }

    public async Task<bool> RemoverAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.Campos.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (entidade is null) return false;
        if (entidade.Nativo) throw new RegraNegocioException("Campos do sistema não podem ser excluídos. Para escondê-lo, desligue \"Visível\".");
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public IQueryable<OpcaoCampo> ObterOpcoes()
        => db.OpcoesCampo.AsNoTracking();

    public async Task<OpcaoCampo> CriarOpcaoAsync(Delta<OpcaoCampo> delta, CancellationToken ct = default)
    {
        var entidade = new OpcaoCampo { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        entidade.Rotulo = (entidade.Rotulo ?? "").Trim();
        if (entidade.Rotulo.Length == 0) throw new RegraNegocioException("Informe o nome da opção.");
        if (string.IsNullOrWhiteSpace(entidade.Valor)) entidade.Valor = entidade.Rotulo;
        if (!await db.Campos.AnyAsync(c => c.Id == entidade.CampoId && (c.Tipo == TipoCampo.Lista || c.Tipo == TipoCampo.MultiLista), ct))
            throw new RegraNegocioException("Opções só existem em campos do tipo lista.");
        db.OpcoesCampo.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<OpcaoCampo?> AtualizarOpcaoAsync(long id, Delta<OpcaoCampo> delta, CancellationToken ct = default)
    {
        var entidade = await db.OpcoesCampo.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return null;
        var (rotuloAntes, campoId) = (entidade.Rotulo, entidade.CampoId);
        delta.Patch(entidade);
        entidade.CampoId = campoId;
        entidade.Rotulo = (entidade.Rotulo ?? "").Trim();
        if (entidade.Rotulo.Length == 0) throw new RegraNegocioException("Informe o nome da opção.");
        await db.SaveChangesAsync(ct);
        // Os valores guardam o nome da opção (usado em fórmulas e exportações): acompanha a renomeação.
        if (entidade.Rotulo != rotuloAntes)
            await db.ValoresCampo.Where(v => v.OpcaoValorId == id).ExecuteUpdateAsync(s => s.SetProperty(v => v.OpcaoValorNome, entidade.Rotulo), ct);
        return entidade;
    }

    public async Task<bool> RemoverOpcaoAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.OpcoesCampo.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public IQueryable<RegraCampo> ObterRegras()
        => db.RegrasCampo.AsNoTracking();

    public async Task<RegraCampo> CriarRegraAsync(Delta<RegraCampo> delta, CancellationToken ct = default)
    {
        var entidade = new RegraCampo { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        db.RegrasCampo.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<RegraCampo?> AtualizarRegraAsync(long id, Delta<RegraCampo> delta, CancellationToken ct = default)
    {
        var entidade = await db.RegrasCampo.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return null;
        delta.Patch(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverRegraAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.RegrasCampo.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public IQueryable<ConfiguracaoCampo> ObterConfiguracoes()
        => db.ConfiguracoesCampo.AsNoTracking();

    public async Task<ConfiguracaoCampo> CriarConfiguracaoAsync(Delta<ConfiguracaoCampo> delta, CancellationToken ct = default)
    {
        var entidade = new ConfiguracaoCampo { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        db.ConfiguracoesCampo.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<ConfiguracaoCampo?> AtualizarConfiguracaoAsync(long id, Delta<ConfiguracaoCampo> delta, CancellationToken ct = default)
    {
        var entidade = await db.ConfiguracoesCampo.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return null;
        delta.Patch(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverConfiguracaoAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.ConfiguracoesCampo.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public IQueryable<ValorCampo> ObterValores()
        => db.ValoresCampo.AsNoTracking();

    public async Task<ValorCampo> CriarValorAsync(Delta<ValorCampo> delta, CancellationToken ct = default)
    {
        var entidade = new ValorCampo { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        db.ValoresCampo.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<ValorCampo?> AtualizarValorAsync(long id, Delta<ValorCampo> delta, CancellationToken ct = default)
    {
        var entidade = await db.ValoresCampo.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return null;
        delta.Patch(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverValorAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.ValoresCampo.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }
}
