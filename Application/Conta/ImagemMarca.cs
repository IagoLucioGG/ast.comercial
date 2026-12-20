using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace AST.Comercial.Application.Conta;

/// <summary>Imagem aceita para a marca: tipo detectado pelo conteúdo (nunca pelo nome ou pelo Content-Type enviado).</summary>
public sealed record ImagemAceita(string Tipo, string Extensao);

/// <summary>
/// Validação da logo e do favicon. Aceita PNG, JPG e SVG (favicon também ICO). O tipo vem dos primeiros bytes.
/// SVG com qualquer coisa executável é recusado (script, atributos on*, foreignObject, referências externas, DTD).
/// </summary>
public static partial class ImagemMarca
{
    public const int TamanhoMaximoLogo = 512 * 1024;
    public const int TamanhoMaximoFavicon = 128 * 1024;

    private static readonly HashSet<string> ElementosProibidos = new(StringComparer.OrdinalIgnoreCase)
    {
        "script", "foreignObject", "iframe", "embed", "object", "link", "meta", "audio", "video", "canvas", "handler", "listener", "animate", "set", "animateTransform", "animateMotion",
    };

    [GeneratedRegex(@"url\(\s*['""]?\s*(?!#)", RegexOptions.IgnoreCase)]
    private static partial Regex UrlExterna();

    [GeneratedRegex(@"@import|javascript:|vbscript:|expression\(|behavior\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex EstiloPerigoso();

    [GeneratedRegex(@"^data:image/(png|jpe?g|gif|webp);base64,[A-Za-z0-9+/=\s]+$", RegexOptions.IgnoreCase)]
    private static partial Regex DadosImagem();

    public static ImagemAceita Validar(byte[] bytes, bool favicon)
    {
        var maximo = favicon ? TamanhoMaximoFavicon : TamanhoMaximoLogo;
        var rotulo = favicon ? "O favicon" : "A logo";
        if (bytes.Length == 0) throw new RegraNegocioException("O arquivo está vazio.");
        if (bytes.Length > maximo) throw new RegraNegocioException($"{rotulo} pode ter até {maximo / 1024} KB.");
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47) return new("image/png", "png");
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return new("image/jpeg", "jpg");
        if (favicon && bytes.Length >= 4 && bytes[0] == 0 && bytes[1] == 0 && bytes[2] == 1 && bytes[3] == 0) return new("image/x-icon", "ico");
        if (EhSvg(bytes))
        {
            ValidarSvg(bytes);
            return new("image/svg+xml", "svg");
        }
        throw new RegraNegocioException(favicon ? "Envie o favicon em PNG, JPG, SVG ou ICO." : "Envie a logo em PNG, JPG ou SVG.");
    }

    private static bool EhSvg(byte[] bytes)
    {
        var inicio = Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 2048)).TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
        return inicio.StartsWith("<svg", StringComparison.OrdinalIgnoreCase) || inicio.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase)
            || inicio.StartsWith("<!--", StringComparison.Ordinal);
    }

    private static void ValidarSvg(byte[] bytes)
    {
        const string recusa = "O SVG contém conteúdo não permitido (scripts, eventos ou referências externas). Exporte um SVG simples, só com formas.";
        var configuracao = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersFromEntities = 0, IgnoreComments = true };
        try
        {
            using var leitor = XmlReader.Create(new StreamReader(new MemoryStream(bytes), new UTF8Encoding(false), true), configuracao);
            var raiz = false;
            while (leitor.Read())
            {
                switch (leitor.NodeType)
                {
                    case XmlNodeType.Element:
                        if (!raiz)
                        {
                            raiz = true;
                            if (!leitor.LocalName.Equals("svg", StringComparison.OrdinalIgnoreCase)) throw new RegraNegocioException("O arquivo não é um SVG válido.");
                        }
                        if (ElementosProibidos.Contains(leitor.LocalName)) throw new RegraNegocioException(recusa);
                        if (leitor.HasAttributes)
                        {
                            while (leitor.MoveToNextAttribute())
                            {
                                var nome = leitor.LocalName;
                                var valor = leitor.Value;
                                if (nome.StartsWith("on", StringComparison.OrdinalIgnoreCase)) throw new RegraNegocioException(recusa);
                                if (nome.Equals("href", StringComparison.OrdinalIgnoreCase) && !(valor.StartsWith('#') || DadosImagem().IsMatch(valor)))
                                    throw new RegraNegocioException(recusa);
                                if (EstiloPerigoso().IsMatch(valor) || UrlExterna().IsMatch(valor)) throw new RegraNegocioException(recusa);
                            }
                            leitor.MoveToElement();
                        }
                        break;
                    case XmlNodeType.Text or XmlNodeType.CDATA:
                        if (EstiloPerigoso().IsMatch(leitor.Value) || UrlExterna().IsMatch(leitor.Value)) throw new RegraNegocioException(recusa);
                        break;
                    case XmlNodeType.DocumentType or XmlNodeType.EntityReference:
                        throw new RegraNegocioException(recusa);
                }
            }
            if (!raiz) throw new RegraNegocioException("O arquivo não é um SVG válido.");
        }
        catch (XmlException)
        {
            throw new RegraNegocioException("O arquivo SVG está malformado ou usa recursos não permitidos.");
        }
    }
}
