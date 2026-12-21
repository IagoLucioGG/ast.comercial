using System.Security.Cryptography;
using System.Text;

namespace AST.Comercial.Application.Seguranca;

/// <summary>
/// TOTP (RFC 6238) com HMAC-SHA1: intervalos de 30 s, 6 dígitos, segredo de 160 bits em Base32 (RFC 4648).
/// Sem pacotes externos.
/// </summary>
public static class Totp
{
    public const int IntervaloSegundos = 30;
    public const int Digitos = 6;
    /// <summary>Janelas aceitas para cada lado do intervalo atual (relógio levemente fora de hora).</summary>
    public const int Tolerancia = 1;

    private const string AlfabetoBase32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string GerarSegredo() => ParaBase32(RandomNumberGenerator.GetBytes(20));

    public static long PassoDe(DateTimeOffset momento) => momento.ToUnixTimeSeconds() / IntervaloSegundos;

    /// <summary>Código de 6 dígitos do intervalo informado.</summary>
    public static string Codigo(string segredoBase32, long passo)
    {
        var chave = DeBase32(segredoBase32);
        Span<byte> contador = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(contador, passo);
        Span<byte> hash = stackalloc byte[20];
        HMACSHA1.HashData(chave, contador, hash);

        var deslocamento = hash[^1] & 0x0F;
        var binario = ((hash[deslocamento] & 0x7F) << 24)
                      | (hash[deslocamento + 1] << 16)
                      | (hash[deslocamento + 2] << 8)
                      | hash[deslocamento + 3];
        return (binario % 1_000_000).ToString("D6");
    }

    /// <summary>
    /// Confere o código nas janelas -1, 0 e +1. Só aceita intervalos maiores que <paramref name="ultimoPasso"/>:
    /// o mesmo código (ou um mais antigo) não vale duas vezes. Em caso de sucesso devolve o intervalo usado.
    /// </summary>
    public static bool Verificar(string segredoBase32, string? codigo, DateTimeOffset agora, long? ultimoPasso, out long passoUsado)
    {
        passoUsado = 0;
        var informado = Normalizar(codigo);
        if (informado is null) return false;

        var atual = PassoDe(agora);
        var informadoBytes = Encoding.ASCII.GetBytes(informado);
        var acertou = false;
        // Percorre sempre as três janelas e compara em tempo constante (sem sair no primeiro acerto).
        for (var delta = -Tolerancia; delta <= Tolerancia; delta++)
        {
            var passo = atual + delta;
            var esperado = Encoding.ASCII.GetBytes(Codigo(segredoBase32, passo));
            var igual = CryptographicOperations.FixedTimeEquals(esperado, informadoBytes);
            if (igual && (ultimoPasso is null || passo > ultimoPasso) && (!acertou || passo > passoUsado))
            {
                acertou = true;
                passoUsado = passo;
            }
        }
        return acertou;
    }

    /// <summary>Só dígitos, exatamente 6 (aceita espaços e hífen digitados); caso contrário, nulo.</summary>
    public static string? Normalizar(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo)) return null;
        var limpo = new string(codigo.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());
        return limpo.Length == Digitos && limpo.All(char.IsAsciiDigit) ? limpo : null;
    }

    /// <summary>URI otpauth:// para aplicativos autenticadores (e para gerar o QR code).</summary>
    public static string UriOtpAuth(string emissor, string conta, string segredoBase32)
    {
        var rotulo = Uri.EscapeDataString($"{emissor}:{conta}");
        return $"otpauth://totp/{rotulo}?secret={segredoBase32}&issuer={Uri.EscapeDataString(emissor)}"
               + $"&algorithm=SHA1&digits={Digitos}&period={IntervaloSegundos}";
    }

    public static string ParaBase32(ReadOnlySpan<byte> dados)
    {
        var sb = new StringBuilder((dados.Length * 8 + 4) / 5);
        int buffer = 0, bits = 0;
        foreach (var b in dados)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                sb.Append(AlfabetoBase32[(buffer >> (bits - 5)) & 31]);
                bits -= 5;
            }
        }
        if (bits > 0) sb.Append(AlfabetoBase32[(buffer << (5 - bits)) & 31]);
        return sb.ToString();
    }

    public static byte[] DeBase32(string texto)
    {
        var saida = new List<byte>(texto.Length * 5 / 8);
        int buffer = 0, bits = 0;
        foreach (var c in texto.Trim().TrimEnd('=').ToUpperInvariant())
        {
            if (c is ' ' or '-') continue;
            var valor = AlfabetoBase32.IndexOf(c);
            if (valor < 0) throw new FormatException("Segredo Base32 inválido.");
            buffer = (buffer << 5) | valor;
            bits += 5;
            if (bits >= 8)
            {
                saida.Add((byte)((buffer >> (bits - 8)) & 0xFF));
                bits -= 8;
            }
        }
        return [.. saida];
    }
}
