using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using AngleSharp.Html.Parser;
using AST.Comercial.Application.Documentos;
using Microsoft.Extensions.Caching.Memory;
using PuppeteerSharp;
using PuppeteerSharp.Media;

namespace AST.Comercial.Infrastructure.Pdf;

/// <summary>Página pronta (HTML do documento), cabeçalho e rodapé repetidos em toda página, e o layout.</summary>
public sealed record PaginaPdf(string Html, string? Cabecalho, string? Rodape, LayoutDocumento Layout);

public interface IGeradorPdf
{
    Task<byte[]> GerarAsync(PaginaPdf pagina, CancellationToken ct);
}

/// <summary>O servidor não tem navegador para gerar PDF.</summary>
public sealed class PdfIndisponivelException(string mensagem) : Exception(mensagem);

/// <summary>
/// Gera PDF com o Chromium (Chrome, Edge ou Chromium do servidor) em modo headless, igual ao que se vê na tela.
/// <list type="bullet">
/// <item>Cabeçalho e rodapé vão nos modelos de cabeçalho/rodapé do Chromium: repetem em toda página, com "Página N de M".</item>
/// <item>JavaScript desligado. Imagens, fontes e CSS externos passam pelo nosso cliente HTTP, que recusa endereços
/// internos (localhost, rede privada, metadados de nuvem) na hora da conexão e limita tamanho e tempo.</item>
/// <item>Um navegador para o processo todo (reaberto se cair), no máximo 2 PDFs ao mesmo tempo, e cache de 10 minutos
/// pelo conteúdo (o mesmo documento não é gerado de novo a cada download).</item>
/// </list>
/// Caminho do navegador: <c>Pdf:Chromium</c> na configuração ou variável <c>AST_CHROMIUM</c>; sem isso, procura
/// Chrome, Edge e Chromium nos lugares de instalação comuns.
/// </summary>
public sealed class GeradorPdf(IConfiguration configuracao, IMemoryCache cache, ILogger<GeradorPdf> logger) : IGeradorPdf, IAsyncDisposable
{
    private const long MaximoRecurso = 5 * 1024 * 1024;
    private static readonly TimeSpan TempoRecurso = TimeSpan.FromSeconds(10);
    private static readonly HttpClient Http = CriarHttpSeguro();

    private readonly SemaphoreSlim abrindo = new(1, 1);
    private readonly SemaphoreSlim paginas = new(2, 2);
    private IBrowser? navegador;

    public async Task<byte[]> GerarAsync(PaginaPdf pagina, CancellationToken ct)
    {
        var chave = "pdf:" + Hash(pagina);
        if (cache.TryGetValue(chave, out byte[]? pronto) && pronto is not null) return pronto;

        var cabecalho = string.IsNullOrWhiteSpace(pagina.Cabecalho) ? null : await EmbutirImagensAsync(pagina.Cabecalho, ct);
        var rodape = string.IsNullOrWhiteSpace(pagina.Rodape) ? null : await EmbutirImagensAsync(pagina.Rodape, ct);
        var l = pagina.Layout;
        var topo = l.MargemSuperior + (cabecalho is null ? 0 : l.AlturaCabecalho);
        var base_ = l.MargemInferior + (rodape is null ? 0 : l.AlturaRodape) + (l.NumerarPaginas ? 6 : 0);

        using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limite.CancelAfter(TimeSpan.FromSeconds(45));
        await paginas.WaitAsync(limite.Token);
        try
        {
            var browser = await NavegadorAsync();
            await using var page = await browser.NewPageAsync();
            await page.SetJavaScriptEnabledAsync(false);
            await page.SetRequestInterceptionAsync(true);
            page.Request += async (_, e) => await TratarRequisicaoAsync(e.Request);

            await page.SetContentAsync(ParaPdf(pagina.Html, topo, base_, l.MargemLateral), new NavigationOptions
            {
                WaitUntil = [WaitUntilNavigation.Networkidle0], Timeout = 30_000,
            });
            var temModelo = cabecalho is not null || rodape is not null || l.NumerarPaginas;
            var pdf = await page.PdfDataAsync(new PdfOptions
            {
                Format = PaperFormat.A4,
                PrintBackground = true,
                MarginOptions = new MarginOptions { Top = $"{topo}mm", Bottom = $"{base_}mm", Left = $"{l.MargemLateral}mm", Right = $"{l.MargemLateral}mm" },
                DisplayHeaderFooter = temModelo,
                HeaderTemplate = temModelo ? ModeloCabecalho(cabecalho, l) : "<span></span>",
                FooterTemplate = temModelo ? ModeloRodape(rodape, l) : "<span></span>",
            });
            cache.Set(chave, pdf, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10) });
            return pdf;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("O PDF demorou demais para ser gerado.");
        }
        finally { paginas.Release(); }
    }

    // ---------------- Navegador ----------------

    private async Task<IBrowser> NavegadorAsync()
    {
        if (navegador is { IsConnected: true } aberto) return aberto;
        await abrindo.WaitAsync();
        try
        {
            if (navegador is { IsConnected: true } ja) return ja;
            var caminho = AcharChromium(configuracao)
                ?? throw new PdfIndisponivelException("Gerador de PDF indisponível: instale o Chrome, o Edge ou o Chromium no servidor, ou informe o caminho em Pdf:Chromium.");
            var linux = OperatingSystem.IsLinux();
            navegador = await Puppeteer.LaunchAsync(new LaunchOptions
            {
                ExecutablePath = caminho,
                Headless = true,
                // Perfil temporário próprio (não usa nem trava o navegador de quem está no servidor).
                Args = linux
                    ? ["--no-sandbox", "--disable-dev-shm-usage", "--disable-gpu", "--no-first-run", "--disable-extensions", "--disable-background-networking"]
                    : ["--disable-gpu", "--no-first-run", "--disable-extensions", "--disable-background-networking"],
            });
            logger.LogInformation("Gerador de PDF usando {Caminho}", caminho);
            return navegador;
        }
        finally { abrindo.Release(); }
    }

    public static string? AcharChromium(IConfiguration configuracao)
    {
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string?[] candidatos =
        [
            configuracao["Pdf:Chromium"], Environment.GetEnvironmentVariable("AST_CHROMIUM"),
            Path.Combine(pf, @"Google\Chrome\Application\chrome.exe"), Path.Combine(pf86, @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(local, @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(pf86, @"Microsoft\Edge\Application\msedge.exe"), Path.Combine(pf, @"Microsoft\Edge\Application\msedge.exe"),
            "/usr/bin/chromium", "/usr/bin/chromium-browser", "/usr/bin/google-chrome", "/usr/bin/google-chrome-stable", "/snap/bin/chromium",
            "/Applications/Google Chrome.app/Contents/MacOS/Google Chrome",
        ];
        return candidatos.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c) && File.Exists(c));
    }

    public async ValueTask DisposeAsync()
    {
        if (navegador is not null) await navegador.CloseAsync();
    }

    // ---------------- Página ----------------

    /// <summary>
    /// Margens do PDF por CSS (as mesmas do Chromium, para não haver conflito) e o cabeçalho/rodapé da página
    /// escondidos: no PDF eles vão para o topo e o pé de toda página.
    /// </summary>
    private static string ParaPdf(string html, int topo, int base_, int lateral)
    {
        var css = $"<style>@page {{ size: A4; margin: {topo}mm {lateral}mm {base_}mm {lateral}mm; }}"
            + " .doc-cabecalho, .doc-rodape { display: none !important; } html { background: none !important; }"
            + " .doc-pagina { max-width: none !important; padding: 0 !important; } * { -webkit-print-color-adjust: exact; print-color-adjust: exact; }</style>";
        var i = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        return i >= 0 ? html.Insert(i, css) : css + html;
    }

    private const string Fonte = "font-family: Arial, Helvetica, sans-serif; color: #1f2933; -webkit-print-color-adjust: exact;";

    private static string ModeloCabecalho(string? html, LayoutDocumento l)
        => $"<div style=\"{Fonte} font-size: 10px; width: 100%; box-sizing: border-box; padding: {l.MargemSuperior}mm {l.MargemLateral}mm 0; height: {l.MargemSuperior + l.AlturaCabecalho}mm; overflow: hidden;\">{html}</div>";

    private static string ModeloRodape(string? html, LayoutDocumento l)
    {
        var numero = l.NumerarPaginas
            ? "<div style=\"text-align: right; font-size: 9px; color: #6b7280; margin-top: 2mm;\">Página <span class=\"pageNumber\"></span> de <span class=\"totalPages\"></span></div>"
            : "";
        return $"<div style=\"{Fonte} font-size: 10px; width: 100%; box-sizing: border-box; padding: 0 {l.MargemLateral}mm {l.MargemInferior}mm;\">{html}{numero}</div>";
    }

    /// <summary>O cabeçalho/rodapé do Chromium não carrega imagens externas: elas entram embutidas (data:).</summary>
    private static async Task<string> EmbutirImagensAsync(string html, CancellationToken ct)
    {
        var doc = new HtmlParser().ParseDocument($"<body>{html}</body>");
        foreach (var img in doc.QuerySelectorAll("img[src]"))
        {
            var src = img.GetAttribute("src") ?? "";
            if (!Uri.TryCreate(src, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https")) continue;
            var (tipo, dados) = await BaixarAsync(uri, ct);
            if (dados is null || tipo is null || !tipo.StartsWith("image/") || tipo.Contains("svg")) { img.Remove(); continue; }
            img.SetAttribute("src", $"data:{tipo};base64,{Convert.ToBase64String(dados)}");
        }
        return doc.Body!.InnerHtml;
    }

    // ---------------- Rede ----------------

    private static async Task TratarRequisicaoAsync(IRequest r)
    {
        try
        {
            if (r.Url.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || r.Url == "about:blank") { await r.ContinueAsync(); return; }
            var permitido = r.ResourceType is ResourceType.Image or ResourceType.Font or ResourceType.StyleSheet;
            if (!permitido || r.Method != HttpMethod.Get || !Uri.TryCreate(r.Url, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
            {
                await r.AbortAsync();
                return;
            }
            var (tipo, dados) = await BaixarAsync(uri, CancellationToken.None);
            if (dados is null) { await r.AbortAsync(); return; }
            await r.RespondAsync(new ResponseData { Status = HttpStatusCode.OK, ContentType = tipo ?? "application/octet-stream", BodyData = dados });
        }
        catch
        {
            try { await r.AbortAsync(); } catch { /* página já fechada */ }
        }
    }

    private static async Task<(string? Tipo, byte[]? Dados)> BaixarAsync(Uri uri, CancellationToken ct)
    {
        try
        {
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(TempoRecurso);
            using var resp = await Http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, limite.Token);
            if (!resp.IsSuccessStatusCode || resp.Content.Headers.ContentLength > MaximoRecurso) return (null, null);
            await using var corpo = await resp.Content.ReadAsStreamAsync(limite.Token);
            using var memoria = new MemoryStream();
            var buffer = new byte[81920];
            int lidos;
            while ((lidos = await corpo.ReadAsync(buffer, limite.Token)) > 0)
            {
                if (memoria.Length + lidos > MaximoRecurso) return (null, null);
                memoria.Write(buffer, 0, lidos);
            }
            return (resp.Content.Headers.ContentType?.MediaType, memoria.ToArray());
        }
        catch { return (null, null); }
    }

    /// <summary>Cliente que só conecta em endereço público (checado no IP real da conexão: vale também contra DNS rebinding).</summary>
    private static HttpClient CriarHttpSeguro()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 3,
            ConnectTimeout = TimeSpan.FromSeconds(5),
            ConnectCallback = async (contexto, ct) =>
            {
                var enderecos = await Dns.GetHostAddressesAsync(contexto.DnsEndPoint.Host, ct);
                var publico = enderecos.FirstOrDefault(EnderecoPublico)
                    ?? throw new HttpRequestException($"Endereço não permitido: {contexto.DnsEndPoint.Host}");
                if (enderecos.Any(e => !EnderecoPublico(e))) throw new HttpRequestException($"Endereço não permitido: {contexto.DnsEndPoint.Host}");
                var socket = new Socket(publico.AddressFamily, SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(new IPEndPoint(publico, contexto.DnsEndPoint.Port), ct);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch { socket.Dispose(); throw; }
            },
        };
        var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(15) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("AST-Comercial-PDF/1.0");
        return http;
    }

    public static bool EnderecoPublico(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any) || ip.Equals(IPAddress.IPv6None)) return false;
        if (ip.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = ip.GetAddressBytes();
            return !(b[0] == 10 || b[0] == 0 || b[0] == 127 || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) || (b[0] == 192 && b[1] == 168)
                || (b[0] == 169 && b[1] == 254) || (b[0] == 100 && b[1] >= 64 && b[1] <= 127) || b[0] >= 224);
        }
        return !(ip.IsIPv6LinkLocal || ip.IsIPv6SiteLocal || ip.IsIPv6Multicast || ip.IsIPv6UniqueLocal);
    }

    private static string Hash(PaginaPdf p)
    {
        var texto = $"{p.Html}\u0001{p.Cabecalho}\u0001{p.Rodape}\u0001{p.Layout}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(texto)));
    }
}
