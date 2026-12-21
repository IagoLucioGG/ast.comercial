using System.Text.RegularExpressions;

namespace AST.Comercial.Infrastructure.Arquivos;

/// <summary>
/// Guarda os arquivos numa pasta. Configuração: <c>Arquivos:Pasta</c> (em produção, uma pasta persistente e com backup;
/// sem ela usa <c>App_Data/arquivos</c> dentro da aplicação, que se perde numa nova publicação). A pasta fica fora de
/// wwwroot: o download passa sempre pela API, que confere a permissão.
/// </summary>
public sealed partial class ArmazenamentoArquivosEmDisco : IArmazenamentoArquivos
{
    private readonly string raiz;

    public ArmazenamentoArquivosEmDisco(IConfiguration configuracao, IHostEnvironment ambiente)
    {
        var pasta = configuracao["Arquivos:Pasta"];
        raiz = Path.GetFullPath(string.IsNullOrWhiteSpace(pasta) ? Path.Combine(ambiente.ContentRootPath, "App_Data", "arquivos") : pasta);
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_\-]*(/[A-Za-z0-9][A-Za-z0-9_\-]*)*$")]
    private static partial Regex ChaveValida();

    /// <summary>Caminho do arquivo; recusa chave fora do padrão e qualquer caminho que escape da pasta.</summary>
    private string Caminho(string chave)
    {
        if (!ChaveValida().IsMatch(chave)) throw new ArgumentException("Chave de arquivo inválida.", nameof(chave));
        var caminho = Path.GetFullPath(Path.Combine(raiz, chave.Replace('/', Path.DirectorySeparatorChar)));
        if (!caminho.StartsWith(raiz + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new ArgumentException("Chave de arquivo inválida.", nameof(chave));
        return caminho;
    }

    public async Task SalvarAsync(string chave, Stream conteudo, CancellationToken ct = default)
    {
        var caminho = Caminho(chave);
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        await using var saida = new FileStream(caminho, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        await conteudo.CopyToAsync(saida, ct);
    }

    public Task<Stream?> AbrirAsync(string chave, CancellationToken ct = default)
    {
        var caminho = Caminho(chave);
        Stream? s = File.Exists(caminho) ? new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true) : null;
        return Task.FromResult(s);
    }

    public Task ExcluirAsync(string chave, CancellationToken ct = default)
    {
        var caminho = Caminho(chave);
        if (File.Exists(caminho)) File.Delete(caminho);
        return Task.CompletedTask;
    }
}
