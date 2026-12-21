using System.IO.Compression;

namespace AST.Comercial.Application.Campos;

/// <summary>Arquivo que passou na validação: o tipo de conteúdo vem da detecção do servidor, não do que o navegador informou.</summary>
public sealed record ArquivoAprovado(string NomeOriginal, string Extensao, string TipoConteudo);

/// <summary>
/// Validação dos arquivos de campos Anexo. Confere o tamanho, a extensão (lista do campo, sempre dentro das extensões
/// conhecidas) e o conteúdo real pelos primeiros bytes (assinatura do formato): a extensão precisa combinar com o que o
/// arquivo é. Executáveis (Windows, Linux, macOS, scripts) são recusados mesmo com outra extensão. Função pura, sem E/S.
/// </summary>
public static class ValidadorArquivo
{
    public const int TamanhoPadraoMb = 10;
    public const int TamanhoLimiteMb = 25;
    /// <summary>Bytes lidos do início do arquivo para detectar o formato.</summary>
    public const int BytesDeCabecalho = 8192;

    private enum Formato { Pdf, Png, Jpeg, Gif, Webp, Bmp, Zip, Ole, Rtf, Texto }

    private static readonly Dictionary<string, (Formato Formato, string Mime)> Conhecidas = new(StringComparer.OrdinalIgnoreCase)
    {
        ["pdf"] = (Formato.Pdf, "application/pdf"),
        ["png"] = (Formato.Png, "image/png"),
        ["jpg"] = (Formato.Jpeg, "image/jpeg"),
        ["jpeg"] = (Formato.Jpeg, "image/jpeg"),
        ["gif"] = (Formato.Gif, "image/gif"),
        ["webp"] = (Formato.Webp, "image/webp"),
        ["bmp"] = (Formato.Bmp, "image/bmp"),
        ["zip"] = (Formato.Zip, "application/zip"),
        ["docx"] = (Formato.Zip, "application/vnd.openxmlformats-officedocument.wordprocessingml.document"),
        ["xlsx"] = (Formato.Zip, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"),
        ["pptx"] = (Formato.Zip, "application/vnd.openxmlformats-officedocument.presentationml.presentation"),
        ["odt"] = (Formato.Zip, "application/vnd.oasis.opendocument.text"),
        ["ods"] = (Formato.Zip, "application/vnd.oasis.opendocument.spreadsheet"),
        ["odp"] = (Formato.Zip, "application/vnd.oasis.opendocument.presentation"),
        ["doc"] = (Formato.Ole, "application/msword"),
        ["xls"] = (Formato.Ole, "application/vnd.ms-excel"),
        ["ppt"] = (Formato.Ole, "application/vnd.ms-powerpoint"),
        ["rtf"] = (Formato.Rtf, "application/rtf"),
        ["txt"] = (Formato.Texto, "text/plain"),
        ["csv"] = (Formato.Texto, "text/csv"),
        ["json"] = (Formato.Texto, "application/json"),
    };

    /// <summary>Extensões que nunca entram, nem dentro de um .zip.</summary>
    private static readonly HashSet<string> Bloqueadas = new(StringComparer.OrdinalIgnoreCase)
    {
        "exe", "dll", "com", "scr", "msi", "msp", "bat", "cmd", "ps1", "psm1", "vbs", "vbe", "js", "jse", "wsf", "wsh", "hta", "cpl", "reg",
        "lnk", "pif", "jar", "apk", "app", "dmg", "deb", "rpm", "sh", "bash", "run", "bin", "elf", "so", "dylib", "sys", "drv", "ocx",
        "py", "pl", "php", "asp", "aspx", "jsp", "html", "htm", "svg", "xhtml", "swf", "iso", "vhd", "gadget", "inf", "url", "appx", "msix",
    };

    /// <summary>Extensões que o servidor sabe validar (as opções do campo só podem ser um subconjunto delas).</summary>
    public static IReadOnlyCollection<string> ExtensoesConhecidas => Conhecidas.Keys.OrderBy(k => k).ToArray();

    /// <summary>Normaliza a lista de extensões do campo (sem ponto, minúsculas, sem repetidas); recusa as desconhecidas e as executáveis.</summary>
    public static List<string> NormalizarExtensoes(IEnumerable<string>? extensoes)
    {
        var lista = new List<string>();
        foreach (var bruta in extensoes ?? [])
        {
            var e = (bruta ?? "").Trim().TrimStart('.').ToLowerInvariant();
            if (e.Length == 0 || lista.Contains(e)) continue;
            if (Bloqueadas.Contains(e)) throw new RegraNegocioException($"A extensão .{e} não pode ser aceita: arquivos executáveis e scripts são bloqueados.");
            if (!Conhecidas.ContainsKey(e))
                throw new RegraNegocioException($"A extensão .{e} não é suportada. Use: {string.Join(", ", ExtensoesConhecidas.Select(x => "." + x))}.");
            lista.Add(e);
        }
        return lista;
    }

    /// <summary>Nome do arquivo para guardar e mostrar: sem pasta nem caracteres de controle, até 200 caracteres (a extensão é mantida).</summary>
    public static string LimparNome(string? nome)
    {
        var n = (nome ?? "").Replace('\\', '/');
        n = n[(n.LastIndexOf('/') + 1)..];
        n = new string(n.Where(c => !char.IsControl(c) && c is not ('"' or '<' or '>' or '|' or ':' or '*' or '?')).ToArray()).Trim().Trim('.');
        if (n.Length == 0) return "arquivo";
        if (n.Length > 200)
        {
            var ext = Path.GetExtension(n);
            n = n[..Math.Max(1, 200 - ext.Length)] + ext;
        }
        return n;
    }

    /// <summary>
    /// Confere o arquivo. <paramref name="conteudo"/> é o arquivo inteiro (usado só para olhar dentro de .zip).
    /// Lança <see cref="RegraNegocioException"/> com a mensagem para o usuário.
    /// </summary>
    public static ArquivoAprovado Validar(string? nomeOriginal, ReadOnlySpan<byte> cabecalho, long tamanho, Stream? conteudo, int? tamanhoMaximoMb, IReadOnlyCollection<string>? permitidas)
    {
        var nome = LimparNome(nomeOriginal);
        var limiteMb = Math.Clamp(tamanhoMaximoMb ?? TamanhoPadraoMb, 1, TamanhoLimiteMb);
        if (tamanho <= 0) throw new RegraNegocioException("O arquivo está vazio.");
        if (tamanho > limiteMb * 1024L * 1024L) throw new RegraNegocioException($"O arquivo \"{nome}\" passa do limite de {limiteMb} MB.");

        var extensao = Path.GetExtension(nome).TrimStart('.').ToLowerInvariant();
        if (extensao.Length == 0) throw new RegraNegocioException($"O arquivo \"{nome}\" não tem extensão.");
        if (Bloqueadas.Contains(extensao) || EhExecutavel(cabecalho))
            throw new RegraNegocioException($"O arquivo \"{nome}\" não é aceito: arquivos executáveis e scripts são bloqueados.");
        // Nomes com extensão dupla (relatorio.exe.pdf) passam pelo conteúdo, mas "foto.php.png" e afins são barrados.
        foreach (var parte in nome.Split('.').Skip(1).SkipLast(1))
            if (Bloqueadas.Contains(parte)) throw new RegraNegocioException($"O arquivo \"{nome}\" não é aceito: o nome sugere um arquivo executável.");
        if (!Conhecidas.TryGetValue(extensao, out var info))
            throw new RegraNegocioException($"O tipo .{extensao} não é aceito. Use: {string.Join(", ", ExtensoesConhecidas.Select(x => "." + x))}.");
        if (permitidas is { Count: > 0 } && !permitidas.Contains(extensao, StringComparer.OrdinalIgnoreCase))
            throw new RegraNegocioException($"Este campo aceita apenas: {string.Join(", ", permitidas.Select(x => "." + x))}.");
        if (!CombinaComFormato(info.Formato, cabecalho))
            throw new RegraNegocioException($"O conteúdo de \"{nome}\" não é um arquivo .{extensao} válido.");

        if (extensao == "zip" && conteudo is { CanSeek: true })
        {
            try
            {
                conteudo.Position = 0;
                using var zip = new ZipArchive(conteudo, ZipArchiveMode.Read, leaveOpen: true);
                if (zip.Entries.Count > 5000) throw new RegraNegocioException($"O arquivo \"{nome}\" tem arquivos demais.");
                foreach (var entrada in zip.Entries)
                {
                    var e = Path.GetExtension(entrada.Name).TrimStart('.');
                    if (e.Length > 0 && Bloqueadas.Contains(e))
                        throw new RegraNegocioException($"O arquivo \"{nome}\" contém um arquivo executável ({entrada.Name}).");
                }
            }
            catch (InvalidDataException) { throw new RegraNegocioException($"O arquivo \"{nome}\" está corrompido."); }
            finally { conteudo.Position = 0; }
        }
        return new ArquivoAprovado(nome, extensao, info.Mime);
    }

    private static bool EhExecutavel(ReadOnlySpan<byte> c)
    {
        if (c.Length >= 2 && c[0] == 'M' && c[1] == 'Z') return true;                           // Windows PE/DOS
        if (c.Length >= 4 && c[0] == 0x7F && c[1] == 'E' && c[2] == 'L' && c[3] == 'F') return true; // Linux ELF
        if (c.Length >= 2 && c[0] == '#' && c[1] == '!') return true;                            // script com shebang
        if (c.Length >= 4)
        {
            var m = (uint)(c[0] << 24 | c[1] << 16 | c[2] << 8 | c[3]);
            // Mach-O (32/64 bits, nos dois sentidos) e binário universal / classe Java (CAFEBABE).
            if (m is 0xFEEDFACE or 0xFEEDFACF or 0xCEFAEDFE or 0xCFFAEDFE or 0xCAFEBABE or 0xBEBAFECA) return true;
        }
        return false;
    }

    private static bool Comeca(ReadOnlySpan<byte> c, params byte[] assinatura) => c.Length >= assinatura.Length && c[..assinatura.Length].SequenceEqual(assinatura);

    private static bool CombinaComFormato(Formato f, ReadOnlySpan<byte> c) => f switch
    {
        Formato.Pdf => c.Length >= 5 && c[..Math.Min(c.Length, 1024)].IndexOf("%PDF-"u8) >= 0,
        Formato.Png => Comeca(c, 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A),
        Formato.Jpeg => Comeca(c, 0xFF, 0xD8, 0xFF),
        Formato.Gif => Comeca(c, (byte)'G', (byte)'I', (byte)'F', (byte)'8'),
        Formato.Webp => c.Length >= 12 && Comeca(c, (byte)'R', (byte)'I', (byte)'F', (byte)'F') && c.Slice(8, 4).SequenceEqual("WEBP"u8),
        Formato.Bmp => Comeca(c, (byte)'B', (byte)'M'),
        Formato.Zip => Comeca(c, 0x50, 0x4B, 0x03, 0x04) || Comeca(c, 0x50, 0x4B, 0x05, 0x06),
        Formato.Ole => Comeca(c, 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1),
        Formato.Rtf => Comeca(c, (byte)'{', (byte)'\\', (byte)'r', (byte)'t', (byte)'f'),
        Formato.Texto => EhTexto(c),
        _ => false,
    };

    /// <summary>Texto: sem bytes de controle (exceto tab, quebras de linha e página). A codificação não é exigida (CSV em Latin-1 é comum).</summary>
    private static bool EhTexto(ReadOnlySpan<byte> c)
    {
        foreach (var b in c)
            if (b < 0x20 && b is not (0x09 or 0x0A or 0x0D or 0x0C)) return false;
        return true;
    }
}
