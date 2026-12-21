using System.Security.Cryptography;
using System.Text.RegularExpressions;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Assinatura;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Configuração da assinatura eletrônica da empresa. Token, chave e segredo do webhook são cifrados com o Data Protection
/// e nunca voltam pela API: a tela só recebe "configurado".
/// </summary>
public partial class ConfiguracaoAssinaturaServico(AppDbContext db, IDataProtectionProvider protecao, IProvedoresAssinatura provedores,
    Microsoft.Extensions.Configuration.IConfiguration configuracao) : IConfiguracaoAssinaturaServico
{
    private readonly IDataProtector cofre = protecao.CreateProtector("AST.Comercial.Assinatura.Credenciais.v1");

    [GeneratedRegex(@"^[A-Za-z0-9\-]{1,100}$")]
    private static partial Regex RegexCofre();

    public async Task<ConfiguracaoAssinaturaDto> ObterAsync(CancellationToken ct = default)
        => ParaDto(await db.ConfiguracoesAssinatura.AsNoTracking().FirstOrDefaultAsync(ct));

    public async Task<ConfiguracaoAssinaturaDto> SalvarAsync(SalvarConfiguracaoAssinaturaDto dto, CancellationToken ct = default)
    {
        var provedor = provedores.Obter(dto.Provedor)
            ?? throw new RegraNegocioException($"Provedor inválido. Use: {string.Join(", ", provedores.Nomes)}.");
        var c = await db.ConfiguracoesAssinatura.FirstOrDefaultAsync(ct);
        if (c is null)
        {
            c = new ConfiguracaoAssinatura { EmpresaId = db.EmpresaIdAtual, Provedor = provedor.Nome };
            db.ConfiguracoesAssinatura.Add(c);
        }
        // Credenciais de um provedor não servem em outro: trocar de provedor começa do zero.
        if (!string.Equals(c.Provedor, provedor.Nome, StringComparison.Ordinal) || dto.RemoverCredenciais == true)
            (c.TokenCifrado, c.ChaveSecretaCifrada, c.SegredoWebhookCifrado) = (null, null, null);
        c.Provedor = provedor.Nome;
        c.Producao = dto.Producao;
        var cofreD4 = string.IsNullOrWhiteSpace(dto.Cofre) ? null : dto.Cofre.Trim();
        if (cofreD4 is not null && !RegexCofre().IsMatch(cofreD4)) throw new RegraNegocioException("O identificador do cofre é inválido.");
        c.Cofre = cofreD4;
        if (Preenchido(dto.Token, "O token", 500) is { } token) c.TokenCifrado = cofre.Protect(token);
        if (Preenchido(dto.ChaveSecreta, "A chave secreta", 500) is { } chave) c.ChaveSecretaCifrada = cofre.Protect(chave);
        if (Preenchido(dto.SegredoWebhook, "O segredo do webhook", 500) is { } segredo) c.SegredoWebhookCifrado = cofre.Protect(segredo);

        c.Habilitado = dto.Habilitado && dto.RemoverCredenciais != true;
        if (c.Habilitado)
        {
            if (c.TokenCifrado is null) throw new RegraNegocioException("Informe o token de acesso para ligar a assinatura eletrônica.");
            if (provedor.Nome == "D4Sign" && c.ChaveSecretaCifrada is null) throw new RegraNegocioException("Informe a cryptKey da D4Sign para ligar a assinatura eletrônica.");
            if (c.SegredoWebhookCifrado is null && provedor.Nome == "Clicksign")
                throw new RegraNegocioException("Informe o segredo do webhook (HMAC): sem ele não dá para confiar nos avisos de assinatura.");
        }
        await db.SaveChangesAsync(ct);
        return ParaDto(c);
    }

    public async Task TestarAsync(CancellationToken ct = default)
    {
        var r = await ResolverCompletoAsync(exigirHabilitado: false, ct)
            ?? throw new RegraNegocioException("Salve o provedor e as credenciais antes de testar.");
        await r.Provedor.TestarConexaoAsync(r.Credenciais, ct);
    }

    public Task<ProvedorConfigurado?> ResolverAsync(CancellationToken ct = default) => ResolverCompletoAsync(exigirHabilitado: false, ct);

    private async Task<ProvedorConfigurado?> ResolverCompletoAsync(bool exigirHabilitado, CancellationToken ct)
    {
        var c = await db.ConfiguracoesAssinatura.AsNoTracking().FirstOrDefaultAsync(ct);
        if (c is null || c.TokenCifrado is null || (exigirHabilitado && !c.Habilitado)) return null;
        var provedor = provedores.Obter(c.Provedor);
        if (provedor is null) return null;
        try
        {
            var credenciais = new CredenciaisAssinatura(c.Producao, cofre.Unprotect(c.TokenCifrado),
                c.ChaveSecretaCifrada is null ? null : cofre.Unprotect(c.ChaveSecretaCifrada), c.Cofre,
                c.SegredoWebhookCifrado is null ? null : cofre.Unprotect(c.SegredoWebhookCifrado));
            if (provedor.Nome == "D4Sign" && string.IsNullOrWhiteSpace(credenciais.ChaveSecreta)) return null;
            return new ProvedorConfigurado(provedor, credenciais, c.Habilitado);
        }
        catch (CryptographicException)
        {
            throw new ProvedorAssinaturaException("As credenciais guardadas não puderam ser lidas. Informe-as de novo em Configurações > Integrações.");
        }
    }

    private static string? Preenchido(string? valor, string rotulo, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var v = valor.Trim();
        if (v.Length > max || v.Any(char.IsControl)) throw new RegraNegocioException($"{rotulo} é inválido.");
        return v;
    }

    private ConfiguracaoAssinaturaDto ParaDto(ConfiguracaoAssinatura? c)
    {
        var provedor = c?.Provedor ?? provedores.Nomes.FirstOrDefault() ?? "Clicksign";
        var caminho = $"/api/publico/assinatura/{provedor.ToLowerInvariant()}";
        var raiz = configuracao["App:UrlPublica"]?.Trim().TrimEnd('/');
        return new ConfiguracaoAssinaturaDto(c?.Habilitado ?? false, provedor, c?.Producao ?? false, c?.Cofre,
            c?.TokenCifrado is not null, c?.ChaveSecretaCifrada is not null, c?.SegredoWebhookCifrado is not null,
            string.IsNullOrWhiteSpace(raiz) ? caminho : raiz + caminho, provedores.Nomes);
    }
}
