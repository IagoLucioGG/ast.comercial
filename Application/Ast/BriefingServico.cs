using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Ast;

public record ContagensBriefingDto(int NegociosAbertos, decimal ValorAberto, int AtividadesHoje, int AtividadesAtrasadas,
    int PropostasVencendo, int NegociosEmRisco);

/// <summary>Item do radar do dia. Tipo: atividade_atrasada, atividade_hoje, proposta_vencendo, negocio_risco. Nivel: risco, atencao, info.</summary>
/// <remarks>AtividadeId: nas atividades, para concluir ou reagendar direto do radar.</remarks>
public record ItemRadarDto(string Tipo, string Titulo, string? Detalhe, string Rota, string Nivel, DateTime? Quando, long? AtividadeId = null);

public record ClienteDestaqueDto(long ClienteId, string Nome, decimal ValorAberto, int Negocios, int Saude, string Resumo);

public record BriefingDto(DateTime GeradoEm, string Escopo, ContagensBriefingDto Contagens, IReadOnlyList<string> Frases,
    IReadOnlyList<ItemRadarDto> Radar, IReadOnlyList<ClienteDestaqueDto> Clientes);

public interface IBriefingServico
{
    Task<BriefingDto> ObterAsync(string? escopo, CancellationToken ct = default);
}

/// <summary>
/// Briefing do dia montado só com regras sobre os dados (não depende do modelo de IA).
/// Respeita a visibilidade do usuário (filtros globais) e o recorte meus/equipe/todos.
/// </summary>
public class BriefingServico(AppDbContext db, IIndicadoresNegocioServico indicadores, IFusoHorarioServico fusoHorario) : IBriefingServico
{
    private const int LimiteNegocios = 300;

    public async Task<BriefingDto> ObterAsync(string? escopo, CancellationToken ct = default)
    {
        var recorte = escopo?.Trim().ToLowerInvariant() is "equipe" or "todos" ? escopo.Trim().ToLowerInvariant() : "meus";
        var responsaveis = await ContextoAst.ResponsaveisDoEscopoAsync(db, recorte, ct);
        var agora = DateTime.UtcNow;
        var fuso = await fusoHorario.AtualAsync(ct);
        var hojeIni = ContextoAst.InicioDoDiaUtc(fuso);
        var amanhaIni = ContextoAst.InicioDoDiaUtc(fuso, 1);

        var qNeg = db.Negocios.AsNoTracking().Abertos();
        if (responsaveis is not null) qNeg = qNeg.Where(n => n.ResponsavelId != null && responsaveis.Contains(n.ResponsavelId.Value));
        var totalAbertos = await qNeg.CountAsync(ct);
        var valorAberto = await qNeg.SumAsync(n => n.Valor ?? 0m, ct);
        var abertos = await qNeg.OrderByDescending(n => n.Valor).ThenByDescending(n => n.Id).Take(LimiteNegocios)
            .Select(n => new { n.Id, n.Titulo, n.Valor, n.ClienteId, Cliente = n.Cliente.Nome })
            .ToListAsync(ct);
        var ind = (await indicadores.ObterAsync(abertos.Select(a => a.Id).ToList(), ct)).ToDictionary(i => i.Id);

        var qAtiv = db.Atividades.AsNoTracking().Where(a => !a.Concluida && a.DataVencimento != null);
        if (responsaveis is not null) qAtiv = qAtiv.Where(a => a.ResponsavelId != null && responsaveis.Contains(a.ResponsavelId.Value));
        var atrasadas = await qAtiv.Where(a => a.DataVencimento < hojeIni)
            .OrderBy(a => a.DataVencimento).Take(5)
            .Select(a => new { a.Id, a.Titulo, a.DataVencimento, a.NegocioId, Negocio = a.Negocio != null ? a.Negocio.Titulo : null })
            .ToListAsync(ct);
        var qtdAtrasadas = await qAtiv.CountAsync(a => a.DataVencimento < hojeIni, ct);
        var hoje = await qAtiv.Where(a => a.DataVencimento >= hojeIni && a.DataVencimento < amanhaIni)
            .OrderBy(a => a.DataVencimento).Take(5)
            .Select(a => new { a.Id, a.Titulo, a.DataVencimento, a.NegocioId, Negocio = a.Negocio != null ? a.Negocio.Titulo : null })
            .ToListAsync(ct);
        var qtdHoje = await qAtiv.CountAsync(a => a.DataVencimento >= hojeIni && a.DataVencimento < amanhaIni, ct);

        // Propostas: só as de negócios que o usuário enxerga (Proposta não tem filtro de escopo próprio).
        var limiteProposta = agora.AddDays(7);
        var negociosDoRecorte = db.Negocios.AsQueryable();
        if (responsaveis is not null)
            negociosDoRecorte = negociosDoRecorte.Where(n => n.ResponsavelId != null && responsaveis.Contains(n.ResponsavelId.Value));
        var qProp = db.Propostas.AsNoTracking()
            .Where(p => !p.IsTemplate && p.UltimaRevisao && p.StatusResposta == StatusRespostaProposta.Aguardando
                && p.DataExpiracao != null && p.DataExpiracao >= hojeIni && p.DataExpiracao < limiteProposta
                && p.NegocioId != null && negociosDoRecorte.Any(n => n.Id == p.NegocioId));
        var qtdPropostas = await qProp.CountAsync(ct);
        var propostas = await qProp.OrderBy(p => p.DataExpiracao).Take(5)
            .Select(p => new { p.Id, p.Titulo, p.Numero, p.Valor, p.DataExpiracao, Cliente = p.Cliente != null ? p.Cliente.Nome : null })
            .ToListAsync(ct);

        var emRisco = abertos
            .Select(a => new { a, i = ind.GetValueOrDefault(a.Id) })
            .Where(x => x.i is { Nivel: "Risco" })
            .OrderBy(x => x.i!.Saude).ThenByDescending(x => x.a.Valor)
            .ToList();

        // ---- radar ----
        var radar = new List<ItemRadarDto>();
        radar.AddRange(atrasadas.Select(a => new ItemRadarDto("atividade_atrasada", a.Titulo,
            Detalhe($"Venceu em {ContextoAst.ParaLocal(a.DataVencimento!.Value, fuso):dd/MM}", a.Negocio),
            a.NegocioId is { } nid ? $"/negocios/{nid}" : "/atividades", "risco", a.DataVencimento, a.Id)));
        radar.AddRange(emRisco.Take(5).Select(x => new ItemRadarDto("negocio_risco", x.a.Titulo,
            $"{x.a.Cliente} · saúde {x.i!.Saude}% · {x.i.Motivos.FirstOrDefault()}", $"/negocios/{x.a.Id}", "risco", null)));
        radar.AddRange(hoje.Select(a => new ItemRadarDto("atividade_hoje", a.Titulo,
            Detalhe($"Hoje às {ContextoAst.ParaLocal(a.DataVencimento!.Value, fuso):HH:mm}", a.Negocio),
            a.NegocioId is { } nid ? $"/negocios/{nid}" : "/atividades", "atencao", a.DataVencimento, a.Id)));
        radar.AddRange(propostas.Select(p => new ItemRadarDto("proposta_vencendo",
            p.Titulo ?? $"Proposta #{p.Numero ?? p.Id}",
            $"{p.Cliente} · {ContextoAst.Moeda(p.Valor)} · vence {ContextoAst.ParaLocal(p.DataExpiracao!.Value, fuso):dd/MM}",
            $"/propostas/{p.Id}", "atencao", p.DataExpiracao)));

        // ---- clientes em destaque: maior valor em aberto ----
        var clientes = abertos.GroupBy(a => new { a.ClienteId, a.Cliente })
            .Select(g =>
            {
                var saudes = g.Select(a => ind.GetValueOrDefault(a.Id)?.Saude).Where(s => s is not null).Select(s => s!.Value).ToList();
                var media = saudes.Count == 0 ? 100 : (int)Math.Round(saudes.Average());
                var valor = g.Sum(a => a.Valor ?? 0m);
                var qtd = g.Count();
                return new ClienteDestaqueDto(g.Key.ClienteId, g.Key.Cliente, valor, qtd, media,
                    $"{ContextoAst.Moeda(valor)} em {qtd} {(qtd == 1 ? "negócio" : "negócios")}");
            })
            .OrderByDescending(c => c.ValorAberto).Take(3).ToList();

        // ---- frases ----
        var sujeito = recorte switch { "equipe" => "Sua equipe tem", "todos" => "A empresa tem", _ => "Você tem" };
        var frases = new List<string>
        {
            totalAbertos == 0
                ? $"{sujeito} nenhum negócio aberto no momento."
                : $"{sujeito} {totalAbertos} {(totalAbertos == 1 ? "negócio aberto" : "negócios abertos")} somando {ContextoAst.Moeda(valorAberto)}.",
        };
        if (qtdAtrasadas > 0) frases.Add($"{qtdAtrasadas} {(qtdAtrasadas == 1 ? "atividade está atrasada" : "atividades estão atrasadas")}: comece por elas.");
        if (qtdHoje > 0) frases.Add($"{qtdHoje} {(qtdHoje == 1 ? "atividade vence" : "atividades vencem")} hoje.");
        if (qtdPropostas > 0) frases.Add($"{qtdPropostas} {(qtdPropostas == 1 ? "proposta vence" : "propostas vencem")} nos próximos 7 dias.");
        if (emRisco.FirstOrDefault() is { } pior)
            frases.Add($"\"{pior.a.Titulo}\" ({pior.a.Cliente}) está em risco: {pior.i!.Motivos.FirstOrDefault()?.TrimEnd('.').ToLowerInvariant()}.");
        if (frases.Count == 1 && totalAbertos > 0) frases.Add("Nada urgente hoje. Bom momento para avançar os negócios de maior valor.");

        return new BriefingDto(agora, recorte,
            new ContagensBriefingDto(totalAbertos, valorAberto, qtdHoje, qtdAtrasadas, qtdPropostas, emRisco.Count),
            frases, radar.Take(12).ToList(), clientes);
    }

    private static string Detalhe(string quando, string? negocio) => negocio is null ? quando : $"{quando} · {negocio}";
}
