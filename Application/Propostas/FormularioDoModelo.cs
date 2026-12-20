using AST.Comercial.Application.Campos;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
namespace AST.Comercial.Application.Propostas;

/// <summary>
/// Formulário do modelo: o modelo de documento pode escolher um formulário de proposta. Com ele, a proposta usa os campos,
/// as seções e os obrigatórios desse formulário em vez dos do formulário padrão. Aqui o servidor aplica os obrigatórios:
/// <list type="bullet">
/// <item>campos do sistema (ex.: Observações): exigidos ao criar; na edição, quando o modelo muda ou quando o campo é apagado
/// (proposta antiga sem o valor continua editável);</item>
/// <item>campos personalizados: valem na gravação dos valores (não dá para apagar nem deixar de enviar o campo).</item>
/// </list>
/// Campos bloqueados no formulário (somente leitura) e campos fora da visão do usuário não são exigidos.
/// Gravações sem usuário (automações, serviços de fundo) e de integração não passam por aqui.
/// </summary>
public static class FormularioDoModelo
{
    private static bool Aplica(AppDbContext db) => db.PerfilAtual is not null && !db.IntegracaoAtual;

    /// <summary>Campos obrigatórios (visíveis e editáveis) do formulário do modelo; vazio se o modelo não tem formulário.</summary>
    private static async Task<List<(string? NomeCampoFixo, long? CampoId, string? Rotulo)>> ObrigatoriosAsync(AppDbContext db, long? modeloId, CancellationToken ct)
    {
        if (modeloId is not { } id) return [];
        var formularioId = await db.ModelosDocumento.AsNoTracking().Where(m => m.Id == id).Select(m => m.FormularioId).FirstOrDefaultAsync(ct);
        if (formularioId is not { } formId) return [];
        // Formulário excluído (Ativo = false) não vale mais.
        if (!await db.Formularios.AsNoTracking().AnyAsync(f => f.Id == formId && f.EntidadeAlvo == EntidadeAlvo.Proposta, ct)) return [];
        var secoesOcultas = await VisibilidadeSecoes.SecoesOcultasAsync(db, db.QuemAcessaAtual, ct);
        var campos = await db.CamposFormulario.AsNoTracking()
            .Where(c => c.FormularioId == formId && c.Visivel && c.Obrigatorio && !c.SomenteLeitura)
            .Select(c => new { c.NomeCampoFixo, c.CampoId, c.Rotulo, c.SecaoFormularioId })
            .ToListAsync(ct);
        return campos.Where(c => c.SecaoFormularioId is not { } s || !secoesOcultas.Contains(s))
            .Select(c => (c.NomeCampoFixo, c.CampoId, c.Rotulo)).ToList();
    }

    /// <summary>
    /// Exige os campos do sistema que o formulário do modelo da proposta marca como obrigatórios (422).
    /// <paramref name="todos"/>: confere todos (criação ou troca de modelo); senão, só os que a edição apagou.
    /// </summary>
    public static async Task ExigirFixosAsync(AppDbContext db, Proposta p, bool todos, CancellationToken ct)
    {
        if (!Aplica(db)) return;
        var exigidos = (await ObrigatoriosAsync(db, p.ModeloDocumentoId, ct)).Where(c => c.NomeCampoFixo is not null).ToList();
        if (exigidos.Count == 0) return;
        var entrada = db.Entry(p);
        foreach (var (nome, _, rotulo) in exigidos)
        {
            var propriedade = typeof(Proposta).GetProperty(nome!);
            if (propriedade is null || entrada.Metadata.FindProperty(nome!) is null) continue;
            if (!Vazio(propriedade.GetValue(p))) continue;
            if (!todos)
            {
                var campo = entrada.Property(nome!);
                if (Equals(campo.OriginalValue, campo.CurrentValue)) continue;
            }
            throw new RegraNegocioException($"Preencha o campo \"{(string.IsNullOrWhiteSpace(rotulo) ? nome : rotulo)}\".");
        }
    }

    /// <summary>Campos personalizados que o formulário do modelo da proposta marca como obrigatórios (id do campo e rótulo).</summary>
    public static async Task<Dictionary<long, string?>> ObrigatoriosPersonalizadosAsync(AppDbContext db, long propostaId, CancellationToken ct)
    {
        if (!Aplica(db)) return [];
        var modeloId = await db.Propostas.AsNoTracking().Where(p => p.Id == propostaId).Select(p => p.ModeloDocumentoId).FirstOrDefaultAsync(ct);
        var ids = (await ObrigatoriosAsync(db, modeloId, ct)).Where(c => c.CampoId is not null).GroupBy(c => c.CampoId!.Value).ToDictionary(g => g.Key, g => g.First().Rotulo);
        if (ids.Count == 0) return ids;
        // Calculado, anexo e campo do sistema têm regras próprias.
        var chaves = ids.Keys.ToList();
        var validos = await db.Campos.AsNoTracking()
            .Where(c => chaves.Contains(c.Id) && !c.Nativo && c.Formula == null && c.Tipo != TipoCampo.Anexo)
            .Select(c => c.Id).ToListAsync(ct);
        return ids.Where(kv => validos.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
    }

    private static bool Vazio(object? v) => v is null || v is string s && s.Trim().Length == 0;
}
