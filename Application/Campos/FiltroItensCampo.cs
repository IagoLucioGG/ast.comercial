using System.Globalization;
using System.Reflection;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using AST.Comercial.Infrastructure.Formulas;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Campos;

/// <summary>Item que o campo oferece (opção de lista ou registro de referência).</summary>
public sealed record ItemEscolha(long Id, string Nome);

/// <summary>Uma condição simples do filtro: <c>campo</c> (propriedade do item ou <c>$campos.Apelido</c>), operador e valor.</summary>
public sealed record CondicaoFiltro(string Campo, OperadorRegra Operador, JsonElement? Valor);

/// <summary>
/// Limitar itens listados (Lista, MultiLista e Referência). Dois filtros combinados (todos precisam valer):
/// condições simples (<see cref="Campo.FiltroItens"/>) e uma fórmula (<see cref="Campo.FormulaFiltroItens"/>) que enxerga
/// <c>$item</c> (o candidato), <c>$itemCampos</c> (campos personalizados do candidato, só em Referência) e o registro que está
/// sendo editado (<c>$registro</c>, <c>$campos</c>, com as chaves de relacionamento: <c>$registro.ClienteId</c>).
/// O mesmo filtro monta a busca e confere o valor ao gravar. Valor que já estava gravado e não muda não é conferido de novo.
/// </summary>
public static class FiltroItensCampo
{
    public const int MaximoCondicoes = 20;
    /// <summary>Quantos candidatos são lidos do banco para aplicar o filtro na busca (os primeiros por nome).</summary>
    public const int MaximoCandidatos = 1000;

    private static readonly JsonSerializerOptions Opcoes = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    private static readonly HashSet<string> Sensiveis = new(StringComparer.OrdinalIgnoreCase)
    {
        "SenhaHash", "TokenIntegracao", "SenhaAlteradaEm", "MfaSegredoCifrado", "MfaUltimoPasso", "MfaTentativasFalhas", "MfaBloqueadoAte", "Email",
    };

    public static bool TipoAceita(TipoCampo tipo) => tipo is TipoCampo.Lista or TipoCampo.MultiLista or TipoCampo.Referencia;

    public static bool TemFiltro(Campo c)
        => TipoAceita(c.Tipo) && (!string.IsNullOrWhiteSpace(c.FormulaFiltroItens) || LerCondicoes(c.FiltroItens).Count > 0 || LimitaPorGrupoProduto(c));

    /// <summary>Referência a Produto limitada a grupos de produto ("Grupos de produto" do campo).</summary>
    private static bool LimitaPorGrupoProduto(Campo c)
        => c.Tipo == TipoCampo.Referencia && c.EntidadeReferencia == EntidadeAlvo.Produto && c.GruposProdutoReferencia.Count > 0;

    public static List<CondicaoFiltro> LerCondicoes(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return JsonSerializer.Deserialize<List<CondicaoFiltro>>(json, Opcoes) ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>Confere o filtro configurado no campo (antes de gravar o campo) e devolve o JSON normalizado (null se não houver condições).</summary>
    public static async Task<string?> NormalizarAsync(AppDbContext db, Campo campo, CancellationToken ct)
    {
        List<CondicaoFiltro> condicoes;
        try { condicoes = string.IsNullOrWhiteSpace(campo.FiltroItens) ? [] : JsonSerializer.Deserialize<List<CondicaoFiltro>>(campo.FiltroItens, Opcoes) ?? []; }
        catch (JsonException) { throw new RegraNegocioException("O filtro de itens do campo está em um formato inválido."); }
        if (condicoes.Count > MaximoCondicoes) throw new RegraNegocioException($"O filtro de itens aceita no máximo {MaximoCondicoes} condições.");
        if (condicoes.Count == 0) return null;

        var propriedades = PropriedadesDoItem(campo);
        foreach (var c in condicoes)
        {
            var nome = (c.Campo ?? "").Trim();
            if (nome.Length == 0) throw new RegraNegocioException("Escolha o campo de cada condição do filtro de itens.");
            if (!Enum.IsDefined(c.Operador) || c.Operador == OperadorRegra.FormulaCustomizada)
                throw new RegraNegocioException("Operador inválido no filtro de itens.");
            var semValor = c.Operador is OperadorRegra.Vazio or OperadorRegra.NaoVazio;
            if (!semValor && (c.Valor is null || c.Valor.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined))
                throw new RegraNegocioException($"Informe o valor da condição sobre \"{nome}\".");
            if (nome.StartsWith("$campos.", StringComparison.Ordinal))
            {
                if (campo.Tipo != TipoCampo.Referencia || campo.EntidadeReferencia is not { } alvo)
                    throw new RegraNegocioException("Campos personalizados só podem ser usados no filtro de um campo de referência.");
                var chave = $"{alvo}_{nome["$campos.".Length..]}";
                if (!await db.Campos.AnyAsync(x => x.EntidadeAlvo == alvo && x.Chave == chave && !x.Nativo, ct))
                    throw new RegraNegocioException($"O campo \"{nome}\" do filtro de itens não existe.");
            }
            else if (!propriedades.Contains(nome))
                throw new RegraNegocioException($"A propriedade \"{nome}\" não existe nos itens deste campo.");
        }
        return JsonSerializer.Serialize(condicoes.Select(c => c with { Campo = c.Campo.Trim() }), Opcoes);
    }

    /// <summary>Nomes de propriedade aceitos nas condições (os itens do campo).</summary>
    public static HashSet<string> PropriedadesDoItem(Campo campo)
    {
        if (campo.Tipo != TipoCampo.Referencia) return new(["Id", "Rotulo", "Valor", "Ordem", "Cor"], StringComparer.OrdinalIgnoreCase);
        var tipo = campo.EntidadeReferencia is { } alvo ? ContextoFormula.TipoDe(alvo) : null;
        return tipo is null ? new(StringComparer.OrdinalIgnoreCase) : new(PropriedadesLidas(tipo).Select(p => p.Name), StringComparer.OrdinalIgnoreCase);
    }

    private static IEnumerable<PropertyInfo> PropriedadesLidas(Type tipo)
        => tipo.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => !Sensiveis.Contains(p.Name) && p.Name is not ("EmpresaId" or "CriadoEm" or "AtualizadoEm" or "ChaveExterna"))
            .Where(p => { var t = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType; return t == typeof(string) || t == typeof(bool) || t.IsPrimitive || t == typeof(decimal) || t == typeof(DateTime) || t.IsEnum; });

    private static Dictionary<string, object?> Propriedades(object entidade)
    {
        var d = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in PropriedadesLidas(entidade.GetType()))
            d[p.Name] = p.GetValue(entidade) is Enum e ? e.ToString() : p.GetValue(entidade);
        return d;
    }

    private sealed record Candidato(long Id, string Nome, Dictionary<string, object?> Itens, Dictionary<string, object?> Campos);

    /// <summary>
    /// Variáveis da fórmula para o registro: o gravado (com as chaves de relacionamento) e, por cima, o que está em edição.
    /// Registro novo (id 0) só tem o que veio em edição.
    /// </summary>
    public static async Task<Dictionary<string, object?>> VariaveisDoRegistroAsync(
        AppDbContext db, EntidadeAlvo entidade, long registroId, ValoresEmEdicao? edicao, CancellationToken ct)
    {
        var empresa = db.EmpresaIdAtual;
        var campos = await db.Campos.AsNoTracking().Include(c => c.Opcoes).Where(c => c.EntidadeAlvo == entidade && !c.Nativo).ToListAsync(ct);
        Dictionary<string, object?>? variaveis = null;
        if (registroId > 0 && RecalculadorFormulas.Entidades.Contains(entidade))
        {
            var valores = await db.ValoresCampo.IgnoreQueryFilters().AsNoTracking()
                .Where(v => v.EmpresaId == empresa && v.EntidadeAlvo == entidade && v.RegistroId == registroId).ToListAsync(ct);
            variaveis = await new MontadorContextoFormula(db).MontarAsync(entidade, registroId, empresa, campos, valores, ct);
            if (variaveis?["$registro"] is Dictionary<string, object?> reg)
            {
                EntidadeBase? e = entidade switch
                {
                    EntidadeAlvo.Cliente => await db.Clientes.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == registroId && x.EmpresaId == empresa, ct),
                    EntidadeAlvo.Negocio => await db.Negocios.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == registroId && x.EmpresaId == empresa, ct),
                    EntidadeAlvo.PessoaContato => await db.PessoasContato.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == registroId && x.EmpresaId == empresa, ct),
                    EntidadeAlvo.Produto => await db.Produtos.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == registroId && x.EmpresaId == empresa, ct),
                    EntidadeAlvo.Proposta => await db.Propostas.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == registroId && x.EmpresaId == empresa, ct),
                    EntidadeAlvo.Atividade => await db.Atividades.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == registroId && x.EmpresaId == empresa, ct),
                    _ => null,
                };
                if (e is not null)
                    foreach (var p in e.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                                 .Where(p => p.Name.EndsWith("Id") && p.Name is not ("Id" or "EmpresaId") && (Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType) == typeof(long)))
                        reg[p.Name] = p.GetValue(e);
            }
        }
        variaveis ??= new Dictionary<string, object?>
        {
            ["$registro"] = (edicao?.Nativos?.Keys ?? []).ToDictionary(k => k, _ => (object?)null, StringComparer.OrdinalIgnoreCase),
            ["$campos"] = new Dictionary<string, object?>(),
        };
        if (edicao is not null) AvaliadorCondicoesCampo.Sobrepor(variaveis, campos, edicao);
        return variaveis;
    }

    /// <summary>Itens que o campo oferece agora: só os que passam no filtro (e na busca por nome), até <paramref name="limite"/>.</summary>
    public static async Task<List<ItemEscolha>> ListarAsync(
        AppDbContext db, Campo campo, string? busca, Dictionary<string, object?>? variaveisRegistro, int limite, CancellationToken ct)
    {
        var candidatos = await CandidatosAsync(db, campo, busca, null, ct);
        var fuso = await Infrastructure.Fusos.FusoHorarioEmpresa.ObterAsync(db, db.EmpresaIdAtual, ct);
        return candidatos.Where(c => Atende(campo, c, variaveisRegistro, fuso)).Take(limite).Select(c => new ItemEscolha(c.Id, c.Nome)).ToList();
    }

    /// <summary>Dos ids informados, quais NÃO passam no filtro (ou nem existem como item do campo).</summary>
    public static async Task<List<long>> NaoAtendemAsync(
        AppDbContext db, Campo campo, IReadOnlyCollection<long> ids, Dictionary<string, object?>? variaveisRegistro, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        var candidatos = await CandidatosAsync(db, campo, null, ids, ct);
        var fuso = await Infrastructure.Fusos.FusoHorarioEmpresa.ObterAsync(db, db.EmpresaIdAtual, ct);
        var bons = candidatos.Where(c => Atende(campo, c, variaveisRegistro, fuso)).Select(c => c.Id).ToHashSet();
        return ids.Where(i => !bons.Contains(i)).ToList();
    }

    private static bool Atende(Campo campo, Candidato c, Dictionary<string, object?>? variaveisRegistro, TimeZoneInfo fuso)
    {
        if (LimitaPorGrupoProduto(campo) && !(c.Itens.GetValueOrDefault("GrupoProdutoId") is long grupo && campo.GruposProdutoReferencia.Contains(grupo)))
            return false;
        foreach (var cond in LerCondicoes(campo.FiltroItens))
        {
            object? atual = cond.Campo.StartsWith("$campos.", StringComparison.Ordinal)
                ? c.Campos.GetValueOrDefault(cond.Campo["$campos.".Length..])
                : c.Itens.GetValueOrDefault(cond.Campo);
            object? esperado = cond.Valor is { } v ? AvaliadorCondicoesCampo.Simples(v) : null;
            if (!AvaliadorCondicoesCampo.Comparar(atual, cond.Operador, esperado)) return false;
        }
        if (string.IsNullOrWhiteSpace(campo.FormulaFiltroItens)) return true;
        var vars = new Dictionary<string, object?>(variaveisRegistro ?? new Dictionary<string, object?> { ["$registro"] = new Dictionary<string, object?>(), ["$campos"] = new Dictionary<string, object?>() })
        {
            ["$item"] = c.Itens,
            ["$itemCampos"] = c.Campos,
        };
        return AvaliadorCondicoesCampo.Verdadeiro(campo.FormulaFiltroItens, vars, fuso);
    }

    private static async Task<List<Candidato>> CandidatosAsync(AppDbContext db, Campo campo, string? busca, IReadOnlyCollection<long>? ids, CancellationToken ct)
    {
        var termo = string.IsNullOrWhiteSpace(busca) ? null : busca.Trim().ToLower();
        if (campo.Tipo != TipoCampo.Referencia)
        {
            var opcoes = await db.OpcoesCampo.AsNoTracking().Where(o => o.CampoId == campo.Id).OrderBy(o => o.Ordem).ThenBy(o => o.Id).ToListAsync(ct);
            return opcoes
                .Where(o => ids is null ? !o.Inativa : ids.Contains(o.Id))
                .Where(o => termo is null || o.Rotulo.ToLower().Contains(termo))
                .Select(o => new Candidato(o.Id, o.Rotulo, Propriedades(o), []))
                .ToList();
        }

        if (campo.EntidadeReferencia is not { } alvo) throw new RegraNegocioException($"O campo \"{campo.Nome}\" não tem o cadastro de referência configurado.");
        var empresa = db.EmpresaIdAtual;
        // Mesmo critério de ReferenciasCampo: só o filtro da empresa, sem o escopo do usuário.
        var lista = alvo switch
        {
            EntidadeAlvo.Cliente => (await db.Clientes.IgnoreQueryFilters().AsNoTracking().Where(x => x.EmpresaId == empresa && x.Ativo && (ids == null || ids.Contains(x.Id)) && (termo == null || x.Nome.ToLower().Contains(termo))).OrderBy(x => x.Nome).Take(ids == null ? MaximoCandidatos : ids.Count).ToListAsync(ct)).Cast<EntidadeBase>().ToList(),
            EntidadeAlvo.PessoaContato => (await db.PessoasContato.IgnoreQueryFilters().AsNoTracking().Where(x => x.EmpresaId == empresa && x.Ativo && (ids == null || ids.Contains(x.Id)) && (termo == null || x.Nome.ToLower().Contains(termo))).OrderBy(x => x.Nome).Take(ids == null ? MaximoCandidatos : ids.Count).ToListAsync(ct)).Cast<EntidadeBase>().ToList(),
            EntidadeAlvo.Negocio => (await db.Negocios.IgnoreQueryFilters().AsNoTracking().Where(x => x.EmpresaId == empresa && x.Ativo && (ids == null || ids.Contains(x.Id)) && (termo == null || x.Titulo.ToLower().Contains(termo))).OrderBy(x => x.Titulo).Take(ids == null ? MaximoCandidatos : ids.Count).ToListAsync(ct)).Cast<EntidadeBase>().ToList(),
            EntidadeAlvo.Produto => (await db.Produtos.IgnoreQueryFilters().AsNoTracking().Where(x => x.EmpresaId == empresa && x.Ativo && (ids == null || ids.Contains(x.Id)) && (termo == null || x.Nome.ToLower().Contains(termo))).OrderBy(x => x.Nome).Take(ids == null ? MaximoCandidatos : ids.Count).ToListAsync(ct)).Cast<EntidadeBase>().ToList(),
            EntidadeAlvo.Usuario => (await db.Usuarios.IgnoreQueryFilters().AsNoTracking().Where(x => x.EmpresaId == empresa && x.Ativo && x.Tipo == TipoUsuario.Normal && (ids == null || ids.Contains(x.Id)) && (termo == null || x.Nome.ToLower().Contains(termo))).OrderBy(x => x.Nome).Take(ids == null ? MaximoCandidatos : ids.Count).ToListAsync(ct)).Cast<EntidadeBase>().ToList(),
            _ => throw new RegraNegocioException("Cadastro de referência não suportado."),
        };

        // Campos personalizados do candidato: só se o filtro os usa.
        var usaCampos = LerCondicoes(campo.FiltroItens).Any(c => c.Campo.StartsWith("$campos.", StringComparison.Ordinal))
                        || (campo.FormulaFiltroItens ?? "").Contains("$itemCampos", StringComparison.Ordinal);
        var camposPorRegistro = new Dictionary<long, Dictionary<string, object?>>();
        if (usaCampos && lista.Count > 0)
        {
            var idsRegistros = lista.Select(x => x.Id).ToList();
            var definicoes = await db.Campos.AsNoTracking().Include(c => c.Opcoes).Where(c => c.EntidadeAlvo == alvo && !c.Nativo).ToListAsync(ct);
            var valores = await db.ValoresCampo.IgnoreQueryFilters().AsNoTracking()
                .Where(v => v.EmpresaId == empresa && v.EntidadeAlvo == alvo && idsRegistros.Contains(v.RegistroId)).ToListAsync(ct);
            foreach (var grupo in valores.GroupBy(v => v.RegistroId))
                camposPorRegistro[grupo.Key] = MontadorContextoFormula.Campos(definicoes, grupo);
            foreach (var x in idsRegistros.Where(i => !camposPorRegistro.ContainsKey(i)))
                camposPorRegistro[x] = MontadorContextoFormula.Campos(definicoes, []);
        }
        return lista.Select(e => new Candidato(e.Id, NomeDe(e), Propriedades(e), camposPorRegistro.GetValueOrDefault(e.Id) ?? [])).ToList();
    }

    private static string NomeDe(EntidadeBase e) => e switch
    {
        Cliente x => x.Nome,
        PessoaContato x => x.Nome,
        Negocio x => x.Titulo,
        Produto x => x.Nome,
        Usuario x => x.Nome,
        _ => $"#{e.Id}",
    };

    /// <summary>Erro padrão ao gravar um valor fora do filtro.</summary>
    public static RegraNegocioException ErroForaDoFiltro(Campo campo)
        => new($"O valor escolhido em \"{campo.Nome}\" não atende ao filtro do campo.");
}
