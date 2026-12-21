using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Infrastructure.Automacoes;

/// <summary>
/// Publica eventos na fila de automações.
/// 1. Busca automações ativas que batem com o gatilho
/// 2. Insere na tabela FilaAutomacao
/// 3. Envia pg_notify para o processador reagir imediatamente
/// </summary>
public class FilaAutomacaoPublicador(AppDbContext db, ContextoExecucaoAutomacao contexto, Integracoes.EnfileiradorHooks hooks) : IFilaAutomacaoPublicador
{
    public async Task PublicarEventoAsync(EventoAutomacao evento, CancellationToken cancellationToken = default)
    {
        var gatilho = Enum.Parse<TipoGatilho>(evento.Gatilho);
        var entidadeAlvo = Enum.Parse<EntidadeAlvo>(evento.EntidadeAlvo);
        // REST hooks (Zapier, Make, n8n): o mesmo evento das automações vira entrega para quem assinou.
        await hooks.EnfileirarAsync(evento, cancellationToken);

        // Evento gerado por uma ação de automação: marca a origem e corta a cadeia no limite (evita laço).
        var origemId = evento.AutomacaoOrigemId ?? contexto.AutomacaoId;
        var profundidade = contexto.AutomacaoId is null ? 0 : contexto.Profundidade + 1;
        if (profundidade > ContextoExecucaoAutomacao.ProfundidadeMaxima) return;

        var automacoes = await db.Automacoes
            .IgnoreQueryFilters()
            .Where(a => a.EmpresaId == evento.EmpresaId
                && a.EntidadeAlvo == entidadeAlvo
                && a.Gatilho == gatilho
                && a.Ativo)
            .Select(a => new { a.Id, a.ImpedirCascata })
            .AsNoTracking()
            .ToListAsync(cancellationToken);

        if (automacoes.Count == 0) return;

        var itens = new List<FilaAutomacao>();
        foreach (var automacao in automacoes)
        {
            if (automacao.ImpedirCascata && origemId is not null)
                continue;
            // A automação não dispara a si mesma (ex.: "ao editar, editar o campo").
            if (automacao.Id == origemId)
                continue;

            itens.Add(new FilaAutomacao
            {
                EmpresaId = evento.EmpresaId,
                AutomacaoId = automacao.Id,
                RegistroId = evento.RegistroId,
                EntidadeAlvo = entidadeAlvo,
                Gatilho = gatilho,
                DadosEvento = evento.DadosEvento,
                DisparadoPor = evento.DisparadoPor,
                AutomacaoOrigemId = origemId,
                Profundidade = profundidade
            });
        }

        if (itens.Count == 0) return;

        db.FilaAutomacao.AddRange(itens);
        await db.SaveChangesAsync(cancellationToken);

        // pg_notify para processamento imediato
        await db.Database.ExecuteSqlRawAsync(
            "SELECT pg_notify('fila_automacao', @p0)",
            [itens.Count.ToString()],
            cancellationToken);
    }
}
