using System.Globalization;
using System.Text;

namespace AST.Comercial.Application.IntegracoesProntas;

/// <summary>Um evento do calendário (instantes em UTC; o gerador converte para o fuso da conta).</summary>
public sealed record EventoIcs(
    string Uid, string Titulo, DateTime InicioUtc, DateTime FimUtc, string? Descricao, string? Url, bool Concluida,
    DateTime? AtualizadoEmUtc, string? Categoria = null);

/// <summary>
/// iCalendar (RFC 5545) sem dependências. Linhas terminam em CRLF e são dobradas em 75 octetos; textos são escapados.
/// Os horários saem no fuso da conta (DTSTART;TZID=...), com um VTIMEZONE montado das transições reais do fuso.
/// </summary>
public static class GeradorIcs
{
    public static string Calendario(string nome, TimeZoneInfo fuso, string tzid, IReadOnlyList<EventoIcs> eventos, DateTime agoraUtc)
    {
        var sb = new StringBuilder();
        Linha(sb, "BEGIN:VCALENDAR");
        Linha(sb, "VERSION:2.0");
        Linha(sb, "PRODID:-//AST Comercial//Agenda//PT-BR");
        Linha(sb, "CALSCALE:GREGORIAN");
        Linha(sb, "METHOD:PUBLISH");
        Linha(sb, "X-WR-CALNAME:" + Escapar(nome));
        Linha(sb, "X-WR-TIMEZONE:" + tzid);
        Linha(sb, "REFRESH-INTERVAL;VALUE=DURATION:PT1H");
        Linha(sb, "X-PUBLISHED-TTL:PT1H");
        if (eventos.Count > 0)
        {
            var de = eventos.Min(e => e.InicioUtc).AddDays(-2);
            var ate = eventos.Max(e => e.FimUtc).AddDays(2);
            VTimezone(sb, fuso, tzid, de, ate);
        }
        foreach (var e in eventos) Evento(sb, e, fuso, tzid, agoraUtc);
        Linha(sb, "END:VCALENDAR");
        return sb.ToString();
    }

    private static void Evento(StringBuilder sb, EventoIcs e, TimeZoneInfo fuso, string tzid, DateTime agoraUtc)
    {
        Linha(sb, "BEGIN:VEVENT");
        Linha(sb, "UID:" + e.Uid);
        Linha(sb, "DTSTAMP:" + Utc(agoraUtc));
        Linha(sb, $"DTSTART;TZID={tzid}:{Local(e.InicioUtc, fuso)}");
        Linha(sb, $"DTEND;TZID={tzid}:{Local(e.FimUtc, fuso)}");
        Linha(sb, "SUMMARY:" + Escapar((e.Concluida ? "✓ " : "") + e.Titulo));
        if (!string.IsNullOrWhiteSpace(e.Descricao)) Linha(sb, "DESCRIPTION:" + Escapar(e.Descricao));
        if (!string.IsNullOrWhiteSpace(e.Url)) Linha(sb, "URL:" + e.Url);
        if (!string.IsNullOrWhiteSpace(e.Categoria)) Linha(sb, "CATEGORIES:" + Escapar(e.Categoria));
        Linha(sb, "STATUS:CONFIRMED");
        Linha(sb, "TRANSP:TRANSPARENT");
        if (e.AtualizadoEmUtc is { } m) Linha(sb, "LAST-MODIFIED:" + Utc(m));
        Linha(sb, "END:VEVENT");
    }

    // ------------------------------------------------------------------ fuso

    /// <summary>
    /// VTIMEZONE com o deslocamento inicial e uma subcomponente por troca de horário no período dos eventos
    /// (sem RRULE: cada troca vira um STANDARD/DAYLIGHT próprio, válido pela RFC).
    /// </summary>
    private static void VTimezone(StringBuilder sb, TimeZoneInfo fuso, string tzid, DateTime deUtc, DateTime ateUtc)
    {
        Linha(sb, "BEGIN:VTIMEZONE");
        Linha(sb, "TZID:" + tzid);
        var inicio = DateTime.SpecifyKind(new DateTime(deUtc.Year, deUtc.Month, deUtc.Day, 0, 0, 0), DateTimeKind.Utc);
        var offset = fuso.GetUtcOffset(inicio);
        Componente(sb, fuso.IsDaylightSavingTime(inicio) ? "DAYLIGHT" : "STANDARD", new DateTime(1970, 1, 1), offset, offset);
        var t = inicio;
        while (t < ateUtc)
        {
            var seguinte = t.AddHours(6);
            var novo = fuso.GetUtcOffset(seguinte);
            if (novo != offset)
            {
                // Acha a hora da troca em passos de 15 minutos.
                var p = t;
                while (fuso.GetUtcOffset(p) == offset) p = p.AddMinutes(15);
                var inicioLocal = DateTime.SpecifyKind(p.Add(offset), DateTimeKind.Unspecified);
                Componente(sb, fuso.IsDaylightSavingTime(p) ? "DAYLIGHT" : "STANDARD", inicioLocal, offset, novo);
                offset = novo;
            }
            t = seguinte;
        }
        Linha(sb, "END:VTIMEZONE");
    }

    private static void Componente(StringBuilder sb, string tipo, DateTime inicioLocal, TimeSpan de, TimeSpan para)
    {
        Linha(sb, "BEGIN:" + tipo);
        Linha(sb, "DTSTART:" + inicioLocal.ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture));
        Linha(sb, "TZOFFSETFROM:" + Deslocamento(de));
        Linha(sb, "TZOFFSETTO:" + Deslocamento(para));
        Linha(sb, "END:" + tipo);
    }

    private static string Deslocamento(TimeSpan o)
        => (o < TimeSpan.Zero ? "-" : "+") + Math.Abs(o.Hours).ToString("00", CultureInfo.InvariantCulture) + Math.Abs(o.Minutes).ToString("00", CultureInfo.InvariantCulture);

    public static string Local(DateTime utc, TimeZoneInfo fuso)
        => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), fuso).ToString("yyyyMMdd'T'HHmmss", CultureInfo.InvariantCulture);

    public static string Utc(DateTime utc)
        => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ texto

    /// <summary>Escapa um valor TEXT: barra, ponto e vírgula, vírgula e quebras de linha.</summary>
    public static string Escapar(string texto)
        => texto.Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\r\n", "\\n").Replace("\n", "\\n").Replace("\r", "\\n");

    /// <summary>Acrescenta a linha dobrada em 75 octetos (UTF-8), sem cortar um caractere ao meio.</summary>
    public static void Linha(StringBuilder sb, string linha)
    {
        const int Max = 75;
        var octetos = 0;
        var primeira = true;
        foreach (var rune in linha.EnumerateRunes())
        {
            var tamanho = rune.Utf8SequenceLength;
            var limite = primeira ? Max : Max - 1; // a continuação começa com um espaço
            if (octetos + tamanho > limite)
            {
                sb.Append("\r\n ");
                octetos = 0;
                primeira = false;
            }
            sb.Append(rune.ToString());
            octetos += tamanho;
        }
        sb.Append("\r\n");
    }
}
