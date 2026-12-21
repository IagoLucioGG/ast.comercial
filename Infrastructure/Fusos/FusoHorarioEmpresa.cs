using System.Collections.Concurrent;
using System.Globalization;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Infrastructure.Fusos;

/// <summary>
/// Resolução e cache do fuso horário das empresas. É estática para poder ser usada também por código sem injeção
/// de dependência (avaliação de fórmulas, formatação de documentos, <see cref="AppDbContext"/>).
/// </summary>
public static class FusoHorarioEmpresa
{
    public const string Padrao = "America/Sao_Paulo";

    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);
    private static readonly ConcurrentDictionary<long, (TimeZoneInfo Fuso, DateTime Expira)> Cache = new();

    /// <summary>Procura o fuso por id IANA ou do Windows. Null quando não existe nesta máquina.</summary>
    public static TimeZoneInfo? Tentar(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        id = id.Trim();
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (TimeZoneNotFoundException) { }
        catch (InvalidTimeZoneException) { }

        // Conversão explícita entre IANA e Windows (máquinas sem ICU ou com só um dos formatos).
        try
        {
            if (TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var win) && win is not null)
                return TimeZoneInfo.FindSystemTimeZoneById(win);
            if (TimeZoneInfo.TryConvertWindowsIdToIanaId(id, out var iana) && iana is not null)
                return TimeZoneInfo.FindSystemTimeZoneById(iana);
        }
        catch (TimeZoneNotFoundException) { }
        catch (InvalidTimeZoneException) { }
        return null;
    }

    /// <summary>O fuso do id informado; se inválido ou vazio, Brasília (America/Sao_Paulo).</summary>
    public static TimeZoneInfo Resolver(string? id)
        => Tentar(id) ?? Brasilia;

    private static readonly Lazy<TimeZoneInfo> BrasiliaLazy = new(() =>
        Tentar(Padrao) ?? Tentar("E. South America Standard Time")
        ?? TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "Brasília", "Brasília"));

    /// <summary>Fuso de Brasília: padrão de toda conta.</summary>
    public static TimeZoneInfo Brasilia => BrasiliaLazy.Value;

    /// <summary>Fuso da empresa (cache de alguns minutos). Empresa inexistente ou id inválido resultam em Brasília.</summary>
    public static async Task<TimeZoneInfo> ObterAsync(AppDbContext db, long empresaId, CancellationToken ct = default)
    {
        if (empresaId <= 0) return Brasilia;
        if (Cache.TryGetValue(empresaId, out var c) && c.Expira > DateTime.UtcNow) return c.Fuso;

        // Empresa não tem filtro global de tenant: restringe pelo Id.
        var id = await db.Empresas.AsNoTracking()
            .Where(e => e.Id == empresaId)
            .Select(e => e.FusoHorario)
            .FirstOrDefaultAsync(ct);
        var fuso = Resolver(id);
        Cache[empresaId] = (fuso, DateTime.UtcNow + Ttl);
        return fuso;
    }

    /// <summary>Como o fuso aparece em textos: "horário de Brasília" no padrão, senão o id.</summary>
    public static string Descricao(TimeZoneInfo fuso) => fuso.Id == Brasilia.Id ? "horário de Brasília" : $"fuso {fuso.Id}";

    public static void Invalidar(long empresaId) => Cache.TryRemove(empresaId, out _);

    /// <summary>Valida o id informado pelo usuário: devolve o id normalizado ou null se desconhecido.</summary>
    public static string? Normalizar(string? id)
    {
        if (Tentar(id) is null) return null;
        // Id do Windows vira IANA (formato da lista da tela); qualquer outro id válido é gravado como veio.
        return ParaIana(id!.Trim());
    }

    /// <summary>Id IANA equivalente (ids do Windows são convertidos); se não houver conversão, devolve o próprio id.</summary>
    public static string ParaIana(string id)
        => TimeZoneInfo.TryConvertWindowsIdToIanaId(id, out var iana) && !string.IsNullOrEmpty(iana) ? iana : id;

    // ------------------------------------------------------------------ lista de opções

    private static readonly (string Id, string Nome, string Grupo)[] Opcoes =
    [
        ("America/Sao_Paulo", "Brasília (Sul, Sudeste, Nordeste e Goiás)", "Brasil"),
        ("America/Manaus", "Manaus (Amazonas, Rondônia, Roraima, Mato Grosso e Mato Grosso do Sul)", "Brasil"),
        ("America/Rio_Branco", "Rio Branco (Acre)", "Brasil"),
        ("America/Noronha", "Fernando de Noronha", "Brasil"),
        ("America/Belem", "Belém (Pará e Amapá)", "Brasil"),
        ("America/Fortaleza", "Fortaleza (Ceará e Rio Grande do Norte)", "Brasil"),
        ("America/Bahia", "Salvador (Bahia)", "Brasil"),
        ("America/Cuiaba", "Cuiabá (Mato Grosso)", "Brasil"),
        ("America/Campo_Grande", "Campo Grande (Mato Grosso do Sul)", "Brasil"),
        ("America/Porto_Velho", "Porto Velho (Rondônia)", "Brasil"),
        ("America/Boa_Vista", "Boa Vista (Roraima)", "Brasil"),
        ("America/Araguaina", "Palmas (Tocantins)", "Brasil"),
        ("UTC", "UTC", "Mundo"),
        ("America/Argentina/Buenos_Aires", "Buenos Aires", "Mundo"),
        ("America/Santiago", "Santiago", "Mundo"),
        ("America/Bogota", "Bogotá", "Mundo"),
        ("America/Mexico_City", "Cidade do México", "Mundo"),
        ("America/New_York", "Nova York", "Mundo"),
        ("America/Chicago", "Chicago", "Mundo"),
        ("America/Denver", "Denver", "Mundo"),
        ("America/Los_Angeles", "Los Angeles", "Mundo"),
        ("Europe/Lisbon", "Lisboa", "Mundo"),
        ("Europe/London", "Londres", "Mundo"),
        ("Europe/Madrid", "Madri", "Mundo"),
        ("Europe/Paris", "Paris", "Mundo"),
        ("Europe/Berlin", "Berlim", "Mundo"),
        ("Asia/Dubai", "Dubai", "Mundo"),
        ("Asia/Kolkata", "Índia", "Mundo"),
        ("Asia/Shanghai", "Xangai", "Mundo"),
        ("Asia/Tokyo", "Tóquio", "Mundo"),
        ("Australia/Sydney", "Sydney", "Mundo"),
    ];

    /// <summary>Lista para a tela, só com os fusos que existem nesta máquina.</summary>
    public static IReadOnlyList<FusoOpcaoDto> ListarOpcoes(DateTime? agoraUtc = null)
    {
        var agora = agoraUtc ?? DateTime.UtcNow;
        var lista = new List<FusoOpcaoDto>();
        foreach (var (id, nome, grupo) in Opcoes)
        {
            var fuso = Tentar(id);
            if (fuso is null) continue;
            var offset = fuso.GetUtcOffset(agora);
            var local = TimeZoneInfo.ConvertTimeFromUtc(agora, fuso);
            var sinal = offset < TimeSpan.Zero ? "-" : "+";
            lista.Add(new FusoOpcaoDto(id, nome, grupo,
                local.ToString("HH:mm", CultureInfo.InvariantCulture),
                $"UTC{sinal}{Math.Abs(offset.Hours):00}:{Math.Abs(offset.Minutes):00}"));
        }
        return lista;
    }

    /// <summary>
    /// Próxima vez (em UTC) que o relógio da conta marca <paramref name="horario"/>, estritamente depois de <paramref name="agoraUtc"/>.
    /// </summary>
    public static DateTime ProximaOcorrencia(TimeOnly horario, TimeZoneInfo fuso, DateTime? agoraUtc = null)
    {
        var agora = agoraUtc ?? DateTime.UtcNow;
        var hojeLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(agora, DateTimeKind.Utc), fuso).Date;
        var candidato = ParaUtc(hojeLocal.Add(horario.ToTimeSpan()), fuso);
        return candidato > agora ? candidato : ParaUtc(hojeLocal.AddDays(1).Add(horario.ToTimeSpan()), fuso);
    }

    /// <summary>Data/hora local → UTC, tratando horário inexistente (salto do verão) como o instante seguinte.</summary>
    public static DateTime ParaUtc(DateTime local, TimeZoneInfo fuso)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (fuso.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, fuso);
    }
}
