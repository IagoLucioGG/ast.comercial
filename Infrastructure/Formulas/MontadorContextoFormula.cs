using System.Reflection;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Infrastructure.Formulas;

/// <summary>
/// Monta as variáveis de uma fórmula para um registro real, na mesma forma do esquema do editor
/// (<see cref="ContextoFormula.ObterEsquema"/>): <c>$registro</c> com as propriedades simples e um nível de navegação,
/// atalhos (<c>$cliente</c>, <c>$etapa</c>...), <c>$campos</c> (campos personalizados pelo apelido),
/// <c>$usuario</c> (quem está salvando) e <c>$empresa</c>. Navegação vazia vira objeto vazio, para
/// <c>$cliente.Nome</c> dar vazio em vez de erro.
/// </summary>
public sealed class MontadorContextoFormula(AppDbContext db)
{
    private static readonly MethodInfo MetodoCarregar =
        typeof(MontadorContextoFormula).GetMethod(nameof(CarregarGenericoAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private readonly Dictionary<(Type, long), Dictionary<string, object?>?> cache = [];

    public async Task<Dictionary<string, object?>?> MontarAsync(
        EntidadeAlvo alvo, long registroId, long empresaId,
        IEnumerable<Campo> camposPersonalizados, IEnumerable<ValorCampo> valores, CancellationToken ct)
    {
        var tipo = ContextoFormula.TipoDe(alvo);
        if (tipo is null) return null;
        var entidade = await CarregarAsync(tipo, registroId, empresaId, ct);
        if (entidade is null || !entidade.Ativo) return null;

        var variaveis = new Dictionary<string, object?>();
        var registro = Simples(entidade, tipo);
        foreach (var (nome, tipoNav, fk) in ContextoFormula.NavegacoesComChave(tipo))
        {
            var nav = fk.GetValue(entidade) is long fkId ? await SimplesPorIdAsync(tipoNav, fkId, empresaId, ct) : null;
            registro[nome] = nav ?? [];
            if (tipoNav != tipo) variaveis.TryAdd(ContextoFormula.NomeAtalho(nome), nav ?? []);
        }
        variaveis["$registro"] = registro;
        variaveis["$campos"] = Campos(camposPersonalizados, valores);

        if (tipo != typeof(Usuario))
            variaveis["$usuario"] = db.UsuarioIdAtual is { } usuarioId
                ? await SimplesPorIdAsync(typeof(Usuario), usuarioId, empresaId, ct) ?? []
                : new Dictionary<string, object?>();
        if (tipo != typeof(Empresa))
            variaveis["$empresa"] = await SimplesPorIdAsync(typeof(Empresa), empresaId, empresaId, ct) ?? [];

        return variaveis;
    }

    /// <summary>Campos personalizados do registro pelo apelido. Lista devolve o nome da opção escolhida.</summary>
    public static Dictionary<string, object?> Campos(IEnumerable<Campo> campos, IEnumerable<ValorCampo> valores)
    {
        var porCampo = valores.Where(v => v.Ativo).GroupBy(v => v.CampoId).ToDictionary(g => g.Key, g => g.First());
        var resultado = new Dictionary<string, object?>();
        foreach (var c in campos)
            resultado[c.ObterApelido()] = porCampo.TryGetValue(c.Id, out var v) ? ValorParaFormula(c, v) : null;
        return resultado;
    }

    /// <summary>
    /// Valor do campo para a fórmula. Campo com vários valores (texto, e-mail, telefone, número) vira lista
    /// (<c>$campos.Emails.includes('a@b.com')</c>); Anexo vira a lista de nomes dos arquivos.
    /// </summary>
    public static object? ValorParaFormula(Campo campo, ValorCampo? v)
    {
        if (v is null || !v.Ativo) return null;
        if (campo.Tipo == TipoCampo.Anexo) return Application.Campos.ConversorValorCampo.LerRotulos(v);
        if (campo.PermiteMultiplosValores && Application.Campos.ConversorValorCampo.TipoAceitaMultiplos(campo.Tipo))
        {
            var lista = Application.Campos.ConversorValorCampo.LerMultiplos(v);
            return campo.Tipo == TipoCampo.Numero
                ? lista.Select(s => int.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray()
                : lista.ToArray();
        }
        return ValorParaFormula(campo.Tipo, v);
    }

    public static object? ValorParaFormula(TipoCampo tipo, ValorCampo? v) => v is null || !v.Ativo ? null : tipo switch
    {
        TipoCampo.TextoLongo or TipoCampo.Html => v.ValorTextoGrande,
        TipoCampo.Numero or TipoCampo.Duracao => v.ValorInteiro, // Duração: minutos
        TipoCampo.Decimal or TipoCampo.Moeda or TipoCampo.Percentagem => v.ValorDecimal,
        TipoCampo.Data or TipoCampo.DataHora or TipoCampo.DataRelativa => v.ValorDataHora,
        // Assinatura: o momento em que foi assinada (vazio = sem assinatura).
        TipoCampo.Assinatura => v.ValorDataHora,
        TipoCampo.Booleano or TipoCampo.Consentimento => v.ValorBooleano,
        TipoCampo.Lista => v.OpcaoValorNome,
        // MultiLista: lista com os nomes das opções (.X.includes('Opção')).
        TipoCampo.MultiLista => Application.Campos.ConversorValorCampo.LerRotulos(v),
        // Referência: id do registro apontado.
        TipoCampo.Referencia => v.ReferenciaValorId,
        _ => v.ValorTexto,
    };

    private async Task<Dictionary<string, object?>?> SimplesPorIdAsync(Type tipo, long id, long empresaId, CancellationToken ct)
    {
        if (cache.TryGetValue((tipo, id), out var pronto)) return pronto;
        var entidade = await CarregarAsync(tipo, id, empresaId, ct);
        var simples = entidade is null ? null : Simples(entidade, tipo);
        // Usuário (responsável, quem está salvando): os campos personalizados dele ficam em .Campos ($responsavel.Campos.Apelido).
        if (simples is not null && tipo == typeof(Usuario)) simples["Campos"] = await CamposDoUsuarioAsync(id, empresaId, ct);
        cache[(tipo, id)] = simples;
        return simples;
    }

    private List<Campo>? camposDeUsuario;

    private async Task<Dictionary<string, object?>> CamposDoUsuarioAsync(long usuarioId, long empresaId, CancellationToken ct)
    {
        camposDeUsuario ??= await db.Campos.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.EmpresaId == empresaId && c.Ativo && !c.Nativo && c.EntidadeAlvo == EntidadeAlvo.Usuario).ToListAsync(ct);
        if (camposDeUsuario.Count == 0) return [];
        var valores = await db.ValoresCampo.IgnoreQueryFilters().AsNoTracking()
            .Where(v => v.EmpresaId == empresaId && v.EntidadeAlvo == EntidadeAlvo.Usuario && v.RegistroId == usuarioId && v.Ativo).ToListAsync(ct);
        return Campos(camposDeUsuario, valores);
    }

    private static Dictionary<string, object?> Simples(object entidade, Type tipo)
    {
        var d = new Dictionary<string, object?>();
        foreach (var p in ContextoFormula.PropriedadesSimples(tipo))
        {
            var valor = p.GetValue(entidade);
            d[p.Name] = valor is Enum e ? e.ToString() : valor;
        }
        // Momento da criação: base do campo Data relativa ($registro.CriadoEm). Fora do esquema do editor de propósito.
        if (entidade is EntidadeBase b) d["CriadoEm"] = b.CriadoEm;
        return d;
    }

    private Task<EntidadeBase?> CarregarAsync(Type tipo, long id, long empresaId, CancellationToken ct)
        => (Task<EntidadeBase?>)MetodoCarregar.MakeGenericMethod(tipo).Invoke(this, [id, empresaId, ct])!;

    // Sem filtros globais (pode rodar fora de requisição); o tenant é conferido aqui. EmpresaId 0 = catálogo global.
    private async Task<EntidadeBase?> CarregarGenericoAsync<T>(long id, long empresaId, CancellationToken ct) where T : EntidadeBase
    {
        if (typeof(T) == typeof(Empresa))
            return await db.Set<T>().IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == id && id == empresaId, ct);
        return await db.Set<T>().IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == id && (e.EmpresaId == empresaId || e.EmpresaId == 0), ct);
    }
}
