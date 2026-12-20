using System.Security.Cryptography;
using System.Text;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>Chaves de API da empresa (Zapier, Make, n8n). Só o hash fica no banco; a chave aparece uma vez, ao criar.</summary>
public class ChavesApiServico(AppDbContext db) : IChavesApiServico
{
    /// <summary>Prefixo que distingue estas chaves do token antigo do usuário de integração (TenantMiddleware).</summary>
    public const string Prefixo = "astk_";
    private const int MaxChavesAtivas = 50;

    public static string NovoValor()
        => Prefixo + Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    /// <summary>SHA-256 em hexadecimal. A chave tem 256 bits aleatórios: não precisa de hash lento.</summary>
    public static string Hash(string valor) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(valor))).ToLowerInvariant();

    public async Task<IReadOnlyList<ChaveApiDto>> ListarAsync(CancellationToken ct = default)
    {
        var lista = await db.ChavesApi.AsNoTracking().Include(c => c.Usuario).OrderByDescending(c => c.Id).ToListAsync(ct);
        return lista.Select(Montar).ToList();
    }

    public async Task<ChaveApiCriadaDto> CriarAsync(ChaveApiEntradaDto entrada, CancellationToken ct = default)
    {
        var nome = entrada.Nome?.Trim();
        if (string.IsNullOrEmpty(nome)) throw new RegraNegocioException("Dê um nome à chave.");
        if (nome.Length > 150) throw new RegraNegocioException("O nome aceita até 150 caracteres.");
        var usuario = await db.Usuarios.AsNoTracking().FirstOrDefaultAsync(u => u.Id == entrada.UsuarioId && u.Tipo == TipoUsuario.Integracao, ct)
            ?? throw new RegraNegocioException("Escolha um usuário de integração ativo.");
        if (await db.ChavesApi.CountAsync(c => c.RevogadaEm == null, ct) >= MaxChavesAtivas)
            throw new RegraNegocioException($"São permitidas até {MaxChavesAtivas} chaves ativas. Revogue as que não usa mais.");

        var valor = NovoValor();
        var chave = new ChaveApi
        {
            EmpresaId = db.EmpresaIdAtual, Nome = nome, Prefixo = valor[..(Prefixo.Length + 4)], Hash = Hash(valor), UsuarioId = usuario.Id,
        };
        db.ChavesApi.Add(chave);
        await db.SaveChangesAsync(ct);
        chave.Usuario = usuario;
        return new ChaveApiCriadaDto(Montar(chave), valor);
    }

    public async Task<bool> RevogarAsync(long id, CancellationToken ct = default)
    {
        var chave = await db.ChavesApi.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (chave is null) return false;
        if (chave.RevogadaEm is null)
        {
            chave.RevogadaEm = DateTime.UtcNow;
            // Os hooks assinados com a chave deixam de valer junto com ela.
            await db.AssinaturasHook.Where(a => a.ChaveApiId == id).ExecuteUpdateAsync(s => s.SetProperty(a => a.Ativo, false), ct);
            await db.SaveChangesAsync(ct);
        }
        return true;
    }

    private static ChaveApiDto Montar(ChaveApi c)
        => new(c.Id, c.Nome, c.Prefixo, c.UsuarioId, c.Usuario?.Nome, c.CriadoEm, c.UltimoUsoEm, c.RevogadaEm);
}
