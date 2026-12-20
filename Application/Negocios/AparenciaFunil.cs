using System.Text.RegularExpressions;
using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Application.Negocios;

/// <summary>
/// Aparência e textos do funil: nome da unidade (singular/plural/gênero), ícone, cor e texto/cor dos botões de ganhar e perder.
/// Vazio em qualquer campo = padrão. A lista de ícones é a mesma de AST.Comercial.Web (utils/aparenciaFunil.ts).
/// </summary>
public static partial class AparenciaFunil
{
    public const int MaxNomeUnidade = 60;
    public const int MaxTextoBotao = 30;

    /// <summary>Ícones permitidos: os dos tipos de atividade e interação, mais alguns de funil.</summary>
    public static readonly IReadOnlySet<string> Icones = new HashSet<string>(StringComparer.Ordinal)
    {
        "mdi-checkbox-marked-circle-outline", "mdi-phone-outline", "mdi-email-outline", "mdi-account-group-outline",
        "mdi-note-text-outline", "mdi-whatsapp", "mdi-video-outline", "mdi-car-outline", "mdi-map-marker-outline",
        "mdi-presentation", "mdi-file-document-outline", "mdi-file-sign", "mdi-currency-usd", "mdi-truck-outline",
        "mdi-tools", "mdi-school-outline", "mdi-coffee-outline", "mdi-silverware-fork-knife", "mdi-calendar-outline",
        "mdi-bell-outline", "mdi-message-text-outline", "mdi-linkedin", "mdi-star-outline", "mdi-flag-outline",
        "mdi-filter-variant", "mdi-handshake-outline", "mdi-briefcase-outline", "mdi-rocket-launch-outline",
        "mdi-target", "mdi-cart-outline",
    };

    [GeneratedRegex("^#[0-9A-Fa-f]{6}$")]
    private static partial Regex CorRegex();

    /// <summary>Normaliza (apara; vazio vira nulo; cor em maiúsculas) e valida. Lança <see cref="RegraNegocioException"/>.</summary>
    public static void Validar(Funil f)
    {
        f.NomeSingular = Texto(f.NomeSingular, MaxNomeUnidade, "O nome da unidade no singular");
        f.NomePlural = Texto(f.NomePlural, MaxNomeUnidade, "O nome da unidade no plural");
        if ((f.NomeSingular is null) != (f.NomePlural is null))
            throw new RegraNegocioException("Informe o nome da unidade no singular e no plural, ou deixe os dois em branco.");
        if (f.NomeSingular is null) f.UnidadeFeminina = false;
        f.TextoGanhar = Texto(f.TextoGanhar, MaxTextoBotao, "O texto do botão de ganhar");
        f.TextoPerder = Texto(f.TextoPerder, MaxTextoBotao, "O texto do botão de perder");
        f.Cor = Cor(f.Cor, "A cor do funil");
        f.CorGanhar = Cor(f.CorGanhar, "A cor do botão de ganhar");
        f.CorPerder = Cor(f.CorPerder, "A cor do botão de perder");

        f.Icone = string.IsNullOrWhiteSpace(f.Icone) ? null : f.Icone.Trim();
        if (f.Icone is not null && !Icones.Contains(f.Icone))
            throw new RegraNegocioException("Ícone do funil inválido. Escolha um da lista.");
    }

    private static string? Texto(string? valor, int max, string rotulo)
    {
        var t = valor?.Trim();
        if (string.IsNullOrEmpty(t)) return null;
        if (t.Length > max) throw new RegraNegocioException($"{rotulo} pode ter até {max} caracteres.");
        return t;
    }

    private static string? Cor(string? valor, string rotulo)
    {
        var c = valor?.Trim();
        if (string.IsNullOrEmpty(c)) return null;
        if (!CorRegex().IsMatch(c)) throw new RegraNegocioException($"{rotulo} deve estar no formato #RRGGBB.");
        return c.ToUpperInvariant();
    }
}
