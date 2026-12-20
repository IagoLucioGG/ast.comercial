using System.Text.Json;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Automacoes;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Único caminho para aplicar e retirar etiquetas de um registro (tela, automação, importação, formulários, mesclagem).
/// Confere o "Vale para" da etiqueta e emite os eventos "Etiqueta adicionada" e "Etiqueta removida", com a etiqueta
/// no evento (campos EtiquetaId e EtiquetaNome) para a automação filtrar por ela. Quando roda dentro de uma automação,
/// o publicador marca a origem e a profundidade do evento (impedir cascata e limite de encadeamento).
/// </summary>
public sealed class EtiquetasDoRegistro(AppDbContext db, IFilaAutomacaoPublicador publicador)
{
    /// <summary>Etiquetas realmente adicionadas e retiradas por uma operação (as que já estavam como pedido não entram).</summary>
    public sealed record Mudanca(IReadOnlyList<long> Adicionadas, IReadOnlyList<long> Removidas);

    /// <summary>
    /// Confere que as etiquetas existem na empresa e valem para a entidade. Recusa com <see cref="RegraNegocioException"/>.
    /// Devolve as etiquetas lidas.
    /// </summary>
    public async Task<List<Etiqueta>> ValidarAsync(IReadOnlyCollection<long> etiquetaIds, EntidadeAlvo entidade, CancellationToken ct)
    {
        var ids = etiquetaIds.Distinct().ToList();
        var etiquetas = await db.Etiquetas.Where(e => ids.Contains(e.Id)).ToListAsync(ct);
        if (etiquetas.Count != ids.Count) throw new RegraNegocioException("Alguma etiqueta informada não existe.");
        foreach (var e in etiquetas)
            if (!e.ValeParaEntidade(entidade))
                throw new RegraNegocioException($"A etiqueta \"{e.Nome}\" não vale para {NomeDe(entidade)}.");
        return etiquetas;
    }

    /// <summary>Mensagem de recusa para a etiqueta que não vale para a entidade (ou null se vale).</summary>
    public static string? MotivoDeRecusa(Etiqueta etiqueta, EntidadeAlvo entidade)
        => etiqueta.ValeParaEntidade(entidade) ? null : $"A etiqueta \"{etiqueta.Nome}\" não vale para {NomeDe(entidade)}.";

    private static string NomeDe(EntidadeAlvo e) => CatalogoAutomacao.NomesEntidade.GetValueOrDefault(e, e.ToString());

    /// <summary>
    /// Substitui o conjunto de etiquetas do registro. Só as etiquetas novas passam pela conferência do "Vale para":
    /// as que já estavam aplicadas continuam, mesmo que o cadastro tenha sido restringido depois.
    /// Salva e publica os eventos. O chamador pode ter outras alterações pendentes no contexto: elas saem na mesma gravação.
    /// </summary>
    public async Task<Mudanca> DefinirAsync(EntidadeAlvo entidade, long registroId, IReadOnlyCollection<long> desejadas, CancellationToken ct)
    {
        var ids = desejadas.Distinct().ToList();
        var atuais = await db.EtiquetasRegistro
            .Where(r => r.EntidadeAlvo == entidade && r.RegistroId == registroId)
            .ToListAsync(ct);
        var novas = ids.Where(id => atuais.All(r => r.EtiquetaId != id)).ToList();
        var existentes = await db.Etiquetas.Where(e => ids.Contains(e.Id)).ToListAsync(ct);
        if (existentes.Count != ids.Count) throw new RegraNegocioException("Alguma etiqueta informada não existe.");
        foreach (var e in existentes.Where(e => novas.Contains(e.Id)))
            if (MotivoDeRecusa(e, entidade) is { } motivo) throw new RegraNegocioException(motivo);

        var retiradas = atuais.Where(r => !ids.Contains(r.EtiquetaId)).ToList();
        foreach (var r in retiradas) r.Ativo = false;
        foreach (var id in novas)
            db.EtiquetasRegistro.Add(new EtiquetaRegistro { EmpresaId = db.EmpresaIdAtual, EtiquetaId = id, RegistroId = registroId, EntidadeAlvo = entidade });
        await db.SaveChangesAsync(ct);

        var mudanca = new Mudanca(novas, retiradas.Select(r => r.EtiquetaId).Distinct().ToList());
        await PublicarAsync(entidade, registroId, mudanca, ct);
        return mudanca;
    }

    /// <summary>Aplica uma etiqueta ao registro. Devolve false se ele já a tinha. Salva e publica o evento.</summary>
    public async Task<bool> AdicionarAsync(EntidadeAlvo entidade, long registroId, long etiquetaId, CancellationToken ct)
    {
        await ValidarAsync([etiquetaId], entidade, ct);
        var jaTem = await db.EtiquetasRegistro.AnyAsync(e => e.EtiquetaId == etiquetaId && e.RegistroId == registroId && e.EntidadeAlvo == entidade, ct);
        if (jaTem) return false;
        db.EtiquetasRegistro.Add(new EtiquetaRegistro { EmpresaId = db.EmpresaIdAtual, EtiquetaId = etiquetaId, RegistroId = registroId, EntidadeAlvo = entidade });
        await db.SaveChangesAsync(ct);
        await PublicarAsync(entidade, registroId, new Mudanca([etiquetaId], []), ct);
        return true;
    }

    /// <summary>Retira uma etiqueta do registro. Devolve false se ele não a tinha. Salva e publica o evento.</summary>
    public async Task<bool> RemoverAsync(EntidadeAlvo entidade, long registroId, long etiquetaId, CancellationToken ct)
    {
        // O filtro global restringe à empresa e aos vínculos ativos.
        var vinculos = await db.EtiquetasRegistro
            .Where(e => e.EtiquetaId == etiquetaId && e.RegistroId == registroId && e.EntidadeAlvo == entidade)
            .ToListAsync(ct);
        if (vinculos.Count == 0) return false;
        foreach (var v in vinculos) v.Ativo = false;
        await db.SaveChangesAsync(ct);
        await PublicarAsync(entidade, registroId, new Mudanca([], [etiquetaId]), ct);
        return true;
    }

    /// <summary>Publica os eventos de uma mudança já gravada (para quem grava os vínculos por conta própria).</summary>
    public async Task PublicarAsync(EntidadeAlvo entidade, long registroId, Mudanca mudanca, CancellationToken ct)
    {
        var ids = mudanca.Adicionadas.Concat(mudanca.Removidas).Distinct().ToList();
        if (ids.Count == 0) return;
        // Etiqueta removida do cadastro depois também fica legível (IgnoreQueryFilters), só para o nome do evento.
        var nomes = await db.Etiquetas.IgnoreQueryFilters().Where(e => e.EmpresaId == db.EmpresaIdAtual && ids.Contains(e.Id))
            .ToDictionaryAsync(e => e.Id, e => e.Nome, ct);
        foreach (var (gatilho, lista) in new[] { ("EtiquetaAdicionada", mudanca.Adicionadas), ("EtiquetaRemovida", mudanca.Removidas) })
            foreach (var id in lista)
                await publicador.PublicarEventoAsync(new EventoAutomacao
                {
                    EmpresaId = db.EmpresaIdAtual,
                    RegistroId = registroId,
                    EntidadeAlvo = entidade.ToString(),
                    Gatilho = gatilho,
                    DadosEvento = JsonSerializer.Serialize(new Dictionary<string, object?> { ["EtiquetaId"] = id, ["EtiquetaNome"] = nomes.GetValueOrDefault(id) }),
                    DisparadoPor = db.UsuarioAtual,
                }, ct);
    }
}
