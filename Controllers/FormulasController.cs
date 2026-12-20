using System.Globalization;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using AST.Comercial.Infrastructure.Formulas;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Controllers;

public record TestarFormulaRequest(string? Entidade, string? Formula, long? RegistroId, string? TipoCampo, bool Booleano = false);

public record RegistroResumo(long Id, string Titulo);

public record EstadoEmEdicaoRequest(
    Dictionary<string, System.Text.Json.JsonElement>? Nativos,
    Dictionary<string, System.Text.Json.JsonElement>? Personalizados);

/// <summary>
/// Apoio ao editor de fórmulas: lista registros reais e testa a fórmula num deles com o mesmo motor do servidor.
/// Rotas api/formulas não estão na matriz de permissões: só o Administrador acessa (MapaPermissaoRotas, falha fechada).
/// </summary>
[ApiController]
[Route("api/formulas")]
public class FormulasController(AppDbContext db) : ControllerBase
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>GET api/formulas/registros?entidade=Negocio&amp;busca=... : até 20 registros recentes para testar.</summary>
    [HttpGet("registros")]
    public async Task<ActionResult<IReadOnlyList<RegistroResumo>>> Registros([FromQuery] string? entidade, [FromQuery] string? busca, CancellationToken ct)
    {
        if (!Enum.TryParse<EntidadeAlvo>(entidade, out var alvo) || !RecalculadorFormulas.Entidades.Contains(alvo))
            return Ok(Array.Empty<RegistroResumo>());
        var termo = string.IsNullOrWhiteSpace(busca) ? null : busca.Trim().ToLower();
        return Ok(await ListarAsync(alvo, termo, ct));
    }

    /// <summary>
    /// GET api/formulas/estado/{entidade}/{id}: campos ocultos, obrigatórios e bloqueados neste registro (fórmulas condicionais).
    /// Liberado para quem pode ver o registro (MapaPermissaoRotas: Livre); os filtros globais garantem a visibilidade.
    /// </summary>
    [HttpGet("estado/{entidade}/{id:long}")]
    public async Task<ActionResult> Estado(string entidade, long id, CancellationToken ct)
    {
        if (!Enum.TryParse<EntidadeAlvo>(entidade, out var alvo) || !RecalculadorFormulas.Entidades.Contains(alvo))
            return Ok(new Dictionary<string, EstadoCampo>());
        if ((await ListarAsync(alvo, null, ct, id)).Count == 0) return NotFound(new { erro = "Registro não encontrado.", status = 404 });
        return Ok(await new AvaliadorCondicoesCampo(db).AvaliarAsync(alvo, id, db.EmpresaIdAtual, ct));
    }

    /// <summary>
    /// GET api/formulas/estado/{entidade}: estado para um registro novo (ainda sem id): obrigatório fixo e permissão
    /// por campo do usuário. As fórmulas condicionais dependem do registro gravado e não entram.
    /// </summary>
    [HttpGet("estado/{entidade}")]
    public async Task<ActionResult> EstadoNovo(string entidade, CancellationToken ct)
    {
        if (!Enum.TryParse<EntidadeAlvo>(entidade, out var alvo) || !RecalculadorFormulas.Entidades.Contains(alvo))
            return Ok(new Dictionary<string, EstadoCampo>());
        return Ok(await new AvaliadorCondicoesCampo(db).AvaliarAsync(alvo, 0, db.EmpresaIdAtual, ct));
    }

    /// <summary>
    /// POST api/formulas/estado/{entidade}/{id}: o mesmo estado, avaliado com os valores que o usuário está editando
    /// (ainda não salvos). Corpo: { nativos: { Valor: 5000 }, personalizados: { "67": "x" } }. Não grava nada.
    /// </summary>
    [HttpPost("estado/{entidade}/{id:long}")]
    public async Task<ActionResult> EstadoEmEdicao(string entidade, long id, [FromBody] EstadoEmEdicaoRequest? corpo, CancellationToken ct)
    {
        if (!Enum.TryParse<EntidadeAlvo>(entidade, out var alvo) || !RecalculadorFormulas.Entidades.Contains(alvo))
            return Ok(new Dictionary<string, EstadoCampo>());
        if ((await ListarAsync(alvo, null, ct, id)).Count == 0) return NotFound(new { erro = "Registro não encontrado.", status = 404 });
        var personalizados = (corpo?.Personalizados ?? [])
            .Where(kv => long.TryParse(kv.Key, out _))
            .ToDictionary(kv => long.Parse(kv.Key), kv => (object?)kv.Value);
        var edicao = new ValoresEmEdicao(corpo?.Nativos?.ToDictionary(kv => kv.Key, kv => (object?)kv.Value), personalizados);
        return Ok(await new AvaliadorCondicoesCampo(db).AvaliarAsync(alvo, id, db.EmpresaIdAtual, ct, edicao));
    }

    /// <summary>POST api/formulas/testar: avalia a fórmula num registro (o informado ou o mais recente).</summary>
    [HttpPost("testar")]
    public async Task<ActionResult> Testar([FromBody] TestarFormulaRequest corpo, CancellationToken ct)
    {
        if (!Enum.TryParse<EntidadeAlvo>(corpo.Entidade, out var alvo))
            return Ok(new { sucesso = false, erro = "Entidade inválida." });
        var formula = corpo.Formula?.Trim() ?? "";
        if (formula.Length == 0) return Ok(new { sucesso = false, erro = "Escreva a fórmula para testar." });
        if (AvaliadorFormula.ValidarSintaxe(formula) is { } sintaxe) return Ok(new { sucesso = false, erro = sintaxe, sintaxe = true });

        RegistroResumo? registro = null;
        Dictionary<string, object?> variaveis = new() { ["$registro"] = new Dictionary<string, object?>(), ["$campos"] = new Dictionary<string, object?>() };
        if (RecalculadorFormulas.Entidades.Contains(alvo))
        {
            var id = corpo.RegistroId ?? (await ListarAsync(alvo, null, ct)).FirstOrDefault()?.Id;
            if (id is { } registroId)
            {
                var personalizados = await db.Campos.AsNoTracking().Where(c => c.EntidadeAlvo == alvo && !c.Nativo).OrderBy(c => c.Ordem).ThenBy(c => c.Id).ToListAsync(ct);
                var valores = await db.ValoresCampo.AsNoTracking().Where(v => v.EntidadeAlvo == alvo && v.RegistroId == registroId).ToListAsync(ct);
                var montadas = await new MontadorContextoFormula(db).MontarAsync(alvo, registroId, db.EmpresaIdAtual, personalizados, valores, ct);
                if (montadas is not null)
                {
                    variaveis = montadas;
                    registro = (await ListarAsync(alvo, null, ct, registroId)).FirstOrDefault();
                }
            }
        }

        var fuso = await AST.Comercial.Infrastructure.Fusos.FusoHorarioEmpresa.ObterAsync(db, db.EmpresaIdAtual, ct);
        var resultado = AvaliadorFormula.Avaliar(formula, variaveis, fuso);
        if (!resultado.Sucesso) return Ok(new { sucesso = false, erro = resultado.Erro, registro });

        object? valor = resultado.Valor;
        string? aviso = null;
        if (corpo.Booleano)
        {
            if (valor is not (bool or null))
                aviso = $"A fórmula deve dar verdadeiro ou falso, mas deu {Formatar(valor, null, fuso)}. Use uma comparação (>, ===, !==).";
        }
        else if (Enum.TryParse<TipoCampo>(corpo.TipoCampo, out var tipo))
        {
            var convertido = RecalculadorFormulas.Converter(new Campo { Tipo = tipo, Nome = "teste" }, valor, fuso);
            if (valor is not null && convertido is null)
                aviso = $"O resultado ({Formatar(valor, null, fuso)}) não serve para um campo do tipo {NomeTipo(tipo)}; o campo ficaria vazio.";
            valor = convertido;
            return Ok(new { sucesso = true, valor, texto = Formatar(valor, tipo, fuso), aviso, registro });
        }
        return Ok(new { sucesso = true, valor, texto = Formatar(valor, null, fuso), aviso, registro });
    }

    private async Task<List<RegistroResumo>> ListarAsync(EntidadeAlvo alvo, string? termo, CancellationToken ct, long? id = null)
    {
        // Filtros globais valem (empresa e visibilidade do usuário). Filtra antes de projetar (o EF não traduz filtro
        // sobre o record montado). Mais recentes primeiro.
        IQueryable<T> Filtrar<T>(IQueryable<T> q, System.Linq.Expressions.Expression<Func<T, bool>> busca) where T : EntidadeBase
        {
            if (id is not null) q = q.Where(x => x.Id == id);
            if (termo is not null) q = q.Where(busca);
            return q.OrderByDescending(x => x.Id).Take(20);
        }

        return alvo switch
        {
            EntidadeAlvo.Cliente => await Filtrar(db.Clientes, x => x.Nome.ToLower().Contains(termo!))
                .Select(x => new RegistroResumo(x.Id, x.Nome)).ToListAsync(ct),
            EntidadeAlvo.Negocio => await Filtrar(db.Negocios, x => x.Titulo.ToLower().Contains(termo!) || x.Cliente.Nome.ToLower().Contains(termo!))
                .Select(x => new RegistroResumo(x.Id, x.Titulo + " · " + x.Cliente.Nome)).ToListAsync(ct),
            EntidadeAlvo.PessoaContato => await Filtrar(db.PessoasContato, x => x.Nome.ToLower().Contains(termo!))
                .Select(x => new RegistroResumo(x.Id, x.Nome)).ToListAsync(ct),
            EntidadeAlvo.Produto => await Filtrar(db.Produtos, x => x.Nome.ToLower().Contains(termo!))
                .Select(x => new RegistroResumo(x.Id, x.Nome)).ToListAsync(ct),
            EntidadeAlvo.Proposta => await Filtrar(db.Propostas.Where(x => !x.IsTemplate && x.UltimaRevisao), x => (x.Titulo ?? "").ToLower().Contains(termo!))
                .Select(x => new RegistroResumo(x.Id, x.Titulo ?? ("Proposta " + x.Numero))).ToListAsync(ct),
            _ => await Filtrar(db.Atividades, x => x.Titulo.ToLower().Contains(termo!))
                .Select(x => new RegistroResumo(x.Id, x.Titulo)).ToListAsync(ct),
        };
    }

    private static string Formatar(object? valor, TipoCampo? tipo, TimeZoneInfo fuso) => valor switch
    {
        null => "(vazio)",
        bool b => b ? "verdadeiro" : "falso",
        decimal d when tipo == TipoCampo.Moeda => d.ToString("C2", PtBr),
        decimal d when tipo == TipoCampo.Percentagem => d.ToString("0.##", PtBr) + "%",
        decimal d => d.ToString("#,0.######", PtBr),
        int i => i.ToString("#,0", PtBr),
        DateTime dt when tipo == TipoCampo.DataHora => HoraLocal(dt, fuso).ToString("dd/MM/yyyy HH:mm", PtBr),
        DateTime dt => dt.ToString("dd/MM/yyyy", PtBr),
        string s => $"\"{s}\"",
        _ => valor.ToString() ?? "",
    };

    private static DateTime HoraLocal(DateTime utc, TimeZoneInfo fuso)
    => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), fuso);

    private static string NomeTipo(TipoCampo t) => t switch
    {
        TipoCampo.Numero => "número inteiro",
        TipoCampo.Duracao => "duração (minutos)",
        TipoCampo.DataRelativa => "data",
        TipoCampo.Decimal => "número com decimais",
        TipoCampo.Moeda => "moeda",
        TipoCampo.Percentagem => "percentagem",
        TipoCampo.Data => "data",
        TipoCampo.DataHora => "data e hora",
        TipoCampo.Booleano => "checkbox",
        _ => t.ToString().ToLowerInvariant(),
    };
}
