using System.Net;
using AST.Comercial.Application.Conta;
using AST.Comercial.Application.Servicos;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Infrastructure.Email;

/// <summary>
/// Camada em volta do envio real: veste o e-mail com a marca da empresa (cabeçalho com logo e cor), acrescenta a cópia oculta
/// configurada e registra cada envio (para quem, assunto, origem, situação). Nunca guarda corpo nem anexos.
/// Só atua quando a mensagem informa a empresa; falha ao registrar nunca derruba o envio.
/// </summary>
public sealed class EnvioEmailRegistrador(IEnvioEmail interno, IServiceScopeFactory escopos, IConfiguration configuracao, ILogger<EnvioEmailRegistrador> logger) : IEnvioEmail
{
    public bool Configurado => interno.Configurado;

    public async Task EnviarAsync(MensagemEmail mensagem, CancellationToken ct)
    {
        if (mensagem.EmpresaId is not { } empresaId || empresaId <= 0)
        {
            await interno.EnviarAsync(mensagem, ct);
            return;
        }
        Empresa? empresa = null;
        try
        {
            using var escopo = escopos.CreateScope();
            var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            empresa = await db.Empresas.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(e => e.Id == empresaId, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogWarning(e, "Não foi possível ler a marca da empresa {Empresa} para o e-mail.", empresaId);
        }
        var cco = empresa?.EmailCopiaOculta;
        var ccoLista = (mensagem.Cco ?? []).ToList();
        if (!string.IsNullOrWhiteSpace(cco) && EnvioEmailSmtp.EnderecoValido(cco)
            && !mensagem.Para.Concat(mensagem.Copia).Concat(ccoLista).Contains(cco, StringComparer.OrdinalIgnoreCase))
            ccoLista.Add(cco);
        var enviada = mensagem with
        {
            Html = empresa is null ? mensagem.Html : MarcaEmail.Aplicar(mensagem.Html, empresa, configuracao["App:UrlPublica"]),
            Cco = ccoLista,
        };
        try
        {
            await interno.EnviarAsync(enviada, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            await RegistrarAsync(enviada, SituacaoRegistroEmail.Falhou, e.Message, ct);
            throw;
        }
        await RegistrarAsync(enviada, SituacaoRegistroEmail.Enviado, null, ct);
    }

    private async Task RegistrarAsync(MensagemEmail m, SituacaoRegistroEmail situacao, string? erro, CancellationToken ct)
    {
        try
        {
            using var escopo = escopos.CreateScope();
            var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            db.EmpresaIdAtual = m.EmpresaId!.Value;
            db.RegistrosEmail.Add(new RegistroEmail
            {
                EmpresaId = m.EmpresaId.Value,
                Para = Limitar(string.Join(", ", m.Para), 2000)!,
                Copia = m.Copia.Count == 0 ? null : Limitar(string.Join(", ", m.Copia), 2000),
                CopiaOculta = m.Cco is { Count: > 0 } ? Limitar(string.Join(", ", m.Cco), 254) : null,
                Assunto = Limitar(m.Assunto, 300) ?? "",
                Origem = m.Origem is "Proposta" or "Automacao" or "Aprovacao" ? m.Origem : "Outro",
                Situacao = situacao,
                Erro = Limitar(erro?.ReplaceLineEndings(" "), 500),
                QuantidadeAnexos = m.Anexos.Count,
            });
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Não foi possível registrar o e-mail enviado ({Assunto}).", m.Assunto);
        }
    }

    private static string? Limitar(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];
}

/// <summary>Cabeçalho de marca nos e-mails: logo, nome e cor da empresa. Sem marca configurada, o e-mail sai como sempre.</summary>
public static class MarcaEmail
{
    public static bool TemMarca(Empresa e)
        => e.CorPrincipal is not null || e.CorDestaque is not null || e.LogoChave is not null || !string.IsNullOrWhiteSpace(e.NomeSistema);

    public static string Aplicar(string html, Empresa e, string? urlPublica)
    {
        if (!TemMarca(e)) return html;
        var principal = CoresMarca.Normalizar(e.CorPrincipal) ?? "#13214a";
        var texto = CoresMarca.CorTexto(principal);
        var nome = string.IsNullOrWhiteSpace(e.NomeSistema) ? e.Nome : e.NomeSistema;
        var logo = "";
        if (e.LogoChave is not null && AparenciaServico.UrlImagem(e, false) is { } relativa
            && Uri.TryCreate(urlPublica?.Trim(), UriKind.Absolute, out var baseUri) && baseUri.Scheme is "http" or "https")
            logo = $"<img src=\"{WebUtility.HtmlEncode(baseUri.GetLeftPart(UriPartial.Authority) + relativa)}\" alt=\"\" height=\"32\" style=\"height:32px;vertical-align:middle;margin-right:10px;border:0\">";
        var cabecalho = $"<div data-marca=\"cabecalho\" style=\"max-width:600px;background:{principal};color:{texto};padding:14px 18px;border-radius:8px;margin:0 0 16px;font-family:Arial,Helvetica,sans-serif;font-size:16px;font-weight:bold\">{logo}<span style=\"vertical-align:middle\">{WebUtility.HtmlEncode(nome)}</span></div>";
        if (CoresMarca.Normalizar(e.CorDestaque) is { } destaque)
            html = html.Replace("background:#1d4ed8;color:#ffffff", $"background:{destaque};color:{CoresMarca.CorTexto(destaque)}");
        var corpo = html.IndexOf("<body", StringComparison.OrdinalIgnoreCase);
        if (corpo >= 0)
        {
            var fim = html.IndexOf('>', corpo);
            if (fim >= 0) return html.Insert(fim + 1, cabecalho);
        }
        return cabecalho + html;
    }
}
