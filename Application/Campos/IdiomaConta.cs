using Microsoft.EntityFrameworkCore;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;

namespace AST.Comercial.Application.Campos;

/// <summary>
/// Ponto único que diz em que idioma a conta está e qual título de campo usar nele. Idiomas com título próprio: <c>pt-BR</c> (o
/// <see cref="Campo.Nome"/>, sempre a reserva), <c>en-US</c> e <c>es</c>.
/// <para>
/// O idioma vem de <c>Empresa.Idioma</c> (Configurações > Dados da empresa; padrão pt-BR).
/// Documentos e catálogo do editor usam <see cref="ObterAsync"/>; a tela lê o mesmo valor em <c>GET api/idioma-conta</c>.
/// </para>
/// </summary>
public static class IdiomaConta
{
    public const string PtBr = "pt-BR";
    public const string EnUs = "en-US";
    public const string Es = "es";

    /// <summary>Lê o idioma gravado da conta (qualquer forma: "en", "en-US", "es-MX"...). Nulo = não definido.</summary>
    public static Func<AppDbContext, long, CancellationToken, Task<string?>> Leitor { get; set; }
        = (db, empresaId, ct) => db.Empresas.IgnoreQueryFilters().Where(e => e.Id == empresaId).Select(e => e.Idioma).FirstOrDefaultAsync(ct);

    public static async Task<string> ObterAsync(AppDbContext db, long empresaId, CancellationToken ct = default)
        => Normalizar(await Leitor(db, empresaId, ct));

    /// <summary>"en", "en-US", "EN_us" → en-US; "es", "es-MX" → es; o resto (ou vazio) → pt-BR.</summary>
    public static string Normalizar(string? idioma)
    {
        var i = (idioma ?? "").Trim().Replace('_', '-').ToLowerInvariant();
        return i.StartsWith("en", StringComparison.Ordinal) ? EnUs : i.StartsWith("es", StringComparison.Ordinal) ? Es : PtBr;
    }

    /// <summary>Título do campo no idioma da conta; sem tradução cadastrada, o nome em pt-BR.</summary>
    public static string Rotulo(Campo campo, string idioma) => Rotulo(campo.Nome, campo.RotuloEnUs, campo.RotuloEs, idioma);

    public static string Rotulo(string nome, string? enUs, string? es, string idioma)
    {
        var traduzido = Normalizar(idioma) switch { EnUs => enUs, Es => es, _ => null };
        return string.IsNullOrWhiteSpace(traduzido) ? nome : traduzido.Trim();
    }
}
