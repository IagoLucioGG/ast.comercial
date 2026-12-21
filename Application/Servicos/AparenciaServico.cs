using System.Security.Cryptography;
using AST.Comercial.Application.Conta;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Arquivos;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public sealed record AparenciaDto(
    string NomeSistema, string? NomeSistemaPersonalizado, string? CorPrincipal, string? CorDestaque,
    string? LogoUrl, string? FaviconUrl, string[] Avisos);

public sealed record AparenciaEntradaDto(string? NomeSistema, string? CorPrincipal, string? CorDestaque);

/// <summary>O que uma página pública (proposta, formulário externo) precisa para vestir a marca da empresa. Nada além disso.</summary>
public sealed record MarcaPublicaDto(string NomeSistema, string? NomeEmpresa, string? CorPrincipal, string? CorDestaque, string? LogoUrl, string? FaviconUrl);

public sealed record ImagemMarcaArquivo(Stream Conteudo, string Tipo);

/// <summary>
/// Personalização visual da empresa (white label): nome do sistema, cores, logo e favicon.
/// A logo e o favicon são arquivos no armazenamento; o endereço público usa um código aleatório da marca
/// (as imagens aparecem em páginas e e-mails que qualquer destinatário abre).
/// </summary>
public class AparenciaServico(AppDbContext db, IArmazenamentoArquivos arquivos)
{
    public const string NomePadrao = "AST Comercial";

    public static string? UrlImagem(Empresa e, bool favicon)
    {
        var chave = favicon ? e.FaviconChave : e.LogoChave;
        return chave is null || e.MarcaToken is null ? null : $"/api/publico/marca/{e.MarcaToken}/{(favicon ? "favicon" : "logo")}?v={e.MarcaVersao}";
    }

    public static AparenciaDto Montar(Empresa e)
        => new(string.IsNullOrWhiteSpace(e.NomeSistema) ? NomePadrao : e.NomeSistema, e.NomeSistema, e.CorPrincipal, e.CorDestaque,
            UrlImagem(e, false), UrlImagem(e, true), CoresMarca.Avisos(e.CorPrincipal, e.CorDestaque).ToArray());

    public static MarcaPublicaDto MontarPublica(Empresa e)
        => new(string.IsNullOrWhiteSpace(e.NomeSistema) ? NomePadrao : e.NomeSistema, e.Nome, e.CorPrincipal, e.CorDestaque, UrlImagem(e, false), UrlImagem(e, true));

    private async Task<Empresa> EmpresaAtualAsync(CancellationToken ct)
        => await db.Empresas.FirstOrDefaultAsync(e => e.Id == db.EmpresaIdAtual, ct) ?? throw new KeyNotFoundException();

    public async Task<AparenciaDto> ObterAsync(CancellationToken ct = default)
        => Montar(await db.Empresas.AsNoTracking().FirstOrDefaultAsync(e => e.Id == db.EmpresaIdAtual, ct) ?? throw new KeyNotFoundException());

    public async Task<AparenciaDto> SalvarAsync(AparenciaEntradaDto entrada, CancellationToken ct = default)
    {
        var e = await EmpresaAtualAsync(ct);
        var nome = (entrada.NomeSistema ?? "").Trim();
        if (nome.Length > 60) throw new RegraNegocioException("O nome do sistema pode ter até 60 caracteres.");
        if (nome.Any(char.IsControl)) throw new RegraNegocioException("O nome do sistema tem caracteres inválidos.");
        string? Cor(string? valor, string rotulo)
        {
            if (string.IsNullOrWhiteSpace(valor)) return null;
            return CoresMarca.Normalizar(valor) ?? throw new RegraNegocioException($"{rotulo} inválida. Use o formato #RRGGBB (ex.: #1F4FD8).");
        }
        e.NomeSistema = nome.Length == 0 || nome == NomePadrao ? null : nome;
        e.CorPrincipal = Cor(entrada.CorPrincipal, "A cor principal");
        e.CorDestaque = Cor(entrada.CorDestaque, "A cor de destaque");
        e.AtualizadoEm = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return Montar(e);
    }

    public async Task<AparenciaDto> EnviarImagemAsync(bool favicon, byte[] bytes, CancellationToken ct = default)
    {
        var imagem = ImagemMarca.Validar(bytes, favicon);
        var e = await EmpresaAtualAsync(ct);
        var chaveNova = $"{e.Id}/marca-{Guid.NewGuid():N}";
        await using (var fluxo = new MemoryStream(bytes)) await arquivos.SalvarAsync(chaveNova, fluxo, ct);
        var chaveAntiga = favicon ? e.FaviconChave : e.LogoChave;
        if (favicon) (e.FaviconChave, e.FaviconTipo) = (chaveNova, imagem.Tipo);
        else (e.LogoChave, e.LogoTipo) = (chaveNova, imagem.Tipo);
        e.MarcaToken ??= Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        e.MarcaVersao++;
        e.AtualizadoEm = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        if (chaveAntiga is not null) await arquivos.ExcluirAsync(chaveAntiga, ct);
        return Montar(e);
    }

    public async Task<AparenciaDto> RemoverImagemAsync(bool favicon, CancellationToken ct = default)
    {
        var e = await EmpresaAtualAsync(ct);
        var chave = favicon ? e.FaviconChave : e.LogoChave;
        if (favicon) (e.FaviconChave, e.FaviconTipo) = (null, null);
        else (e.LogoChave, e.LogoTipo) = (null, null);
        e.MarcaVersao++;
        e.AtualizadoEm = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        if (chave is not null) await arquivos.ExcluirAsync(chave, ct);
        return Montar(e);
    }

    // ---------------------------------------------------------------- público (anônimo)

    /// <summary>Marca da empresa dona da proposta compartilhada. Null se a chave não existe.</summary>
    public async Task<MarcaPublicaDto?> PorPropostaAsync(string? chave, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(chave) || chave.Length > 200) return null;
        var empresaId = await db.Propostas.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.Chave == chave && p.Ativo && p.Compartilhada && !p.IsTemplate).Select(p => (long?)p.EmpresaId).FirstOrDefaultAsync(ct);
        return await PorEmpresaAsync(empresaId, ct);
    }

    public async Task<MarcaPublicaDto?> PorFormularioAsync(string? token, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 200) return null;
        var empresaId = await db.FormulariosExternos.IgnoreQueryFilters().AsNoTracking()
            .Where(f => f.Token == token && f.Ativo && f.Habilitado).Select(f => (long?)f.EmpresaId).FirstOrDefaultAsync(ct);
        return await PorEmpresaAsync(empresaId, ct);
    }

    private async Task<MarcaPublicaDto?> PorEmpresaAsync(long? empresaId, CancellationToken ct)
    {
        if (empresaId is null) return null;
        var e = await db.Empresas.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == empresaId && x.Ativo, ct);
        return e is null ? null : MontarPublica(e);
    }

    /// <summary>Abre a logo ou o favicon pelo código da marca. Null se não existir.</summary>
    public async Task<ImagemMarcaArquivo?> AbrirImagemAsync(string? marcaToken, bool favicon, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(marcaToken) || marcaToken.Length > 64) return null;
        var e = await db.Empresas.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.MarcaToken == marcaToken && x.Ativo, ct);
        var chave = favicon ? e?.FaviconChave : e?.LogoChave;
        var tipo = favicon ? e?.FaviconTipo : e?.LogoTipo;
        if (chave is null || tipo is null) return null;
        var fluxo = await arquivos.AbrirAsync(chave, ct);
        return fluxo is null ? null : new ImagemMarcaArquivo(fluxo, tipo);
    }
}
