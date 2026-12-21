using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace AST.Comercial.Infrastructure.Email;

public sealed record AnexoEmail(string Nome, byte[] Conteudo, string Tipo);

public sealed record MensagemEmail(
    IReadOnlyList<string> Para, IReadOnlyList<string> Copia, string Assunto, string Html, string Texto,
    string? ResponderPara, string? NomeRemetente, IReadOnlyList<AnexoEmail> Anexos,
    long? EmpresaId = null, string? Origem = null, IReadOnlyList<string>? Cco = null);

public interface IEnvioEmail
{
    /// <summary>Há como enviar (SMTP ou pasta configurados)?</summary>
    bool Configurado { get; }
    Task EnviarAsync(MensagemEmail mensagem, CancellationToken ct);
}

/// <summary>O servidor não tem e-mail configurado.</summary>
public sealed class EmailIndisponivelException(string mensagem) : Exception(mensagem);

/// <summary>
/// Envio por SMTP (MailKit). Configuração (appsettings ou variáveis de ambiente, ex.: <c>Email__Smtp__Host</c>):
/// <code>
/// "Email": { "Remetente": "propostas@suaempresa.com.br", "RemetenteNome": "AST Comercial",
///            "Smtp": { "Host": "email-smtp.sa-east-1.amazonaws.com", "Porta": 587, "Seguranca": "StartTls",
///                      "Usuario": "...", "Senha": "..." },
///            "Pasta": null }
/// </code>
/// <c>Pasta</c> (desenvolvimento e testes) grava cada e-mail como .eml em vez de enviar.
/// Desenvolvimento local: Mailpit em 127.0.0.1:1025, sem usuário, <c>Seguranca: Nenhuma</c>.
/// </summary>
public sealed class EnvioEmailSmtp(IConfiguration configuracao, ILogger<EnvioEmailSmtp> logger) : IEnvioEmail
{
    private string? Host => configuracao["Email:Smtp:Host"];
    private string? Pasta => configuracao["Email:Pasta"];
    private string Remetente => configuracao["Email:Remetente"] ?? "nao-responda@astcomercial.local";

    public bool Configurado => !string.IsNullOrWhiteSpace(Host) || !string.IsNullOrWhiteSpace(Pasta);

    public async Task EnviarAsync(MensagemEmail m, CancellationToken ct)
    {
        if (!Configurado)
            throw new EmailIndisponivelException("O envio de e-mail não está configurado no servidor (Email:Smtp:Host).");

        var mime = new MimeMessage();
        var nome = string.IsNullOrWhiteSpace(m.NomeRemetente) ? configuracao["Email:RemetenteNome"] ?? "AST Comercial" : m.NomeRemetente;
        mime.From.Add(new MailboxAddress(nome, Remetente));
        foreach (var p in m.Para) mime.To.Add(MailboxAddress.Parse(p));
        foreach (var c in m.Copia) mime.Cc.Add(MailboxAddress.Parse(c));
        foreach (var c in m.Cco ?? []) mime.Bcc.Add(MailboxAddress.Parse(c));
        if (!string.IsNullOrWhiteSpace(m.ResponderPara)) mime.ReplyTo.Add(MailboxAddress.Parse(m.ResponderPara));
        mime.Subject = m.Assunto;
        var corpo = new BodyBuilder { HtmlBody = m.Html, TextBody = m.Texto };
        foreach (var a in m.Anexos) corpo.Attachments.Add(a.Nome, a.Conteudo, ContentType.Parse(a.Tipo));
        mime.Body = corpo.ToMessageBody();

        if (!string.IsNullOrWhiteSpace(Pasta) && string.IsNullOrWhiteSpace(Host))
        {
            Directory.CreateDirectory(Pasta);
            var arquivo = Path.Combine(Pasta, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.eml");
            await mime.WriteToAsync(arquivo, ct);
            return;
        }

        using var smtp = new SmtpClient { Timeout = 20_000 };
        var seguranca = (configuracao["Email:Smtp:Seguranca"] ?? "Auto").ToLowerInvariant() switch
        {
            "nenhuma" or "none" => SecureSocketOptions.None,
            "starttls" => SecureSocketOptions.StartTls,
            "ssl" or "sslonconnect" => SecureSocketOptions.SslOnConnect,
            _ => SecureSocketOptions.Auto,
        };
        var porta = int.TryParse(configuracao["Email:Smtp:Porta"], out var p2) ? p2 : 587;
        await smtp.ConnectAsync(Host, porta, seguranca, ct);
        if (configuracao["Email:Smtp:Usuario"] is { Length: > 0 } usuario)
            await smtp.AuthenticateAsync(usuario, configuracao["Email:Smtp:Senha"] ?? "", ct);
        await smtp.SendAsync(mime, cancellationToken: ct);
        await smtp.DisconnectAsync(true, ct);
        logger.LogInformation("E-mail enviado para {Quantidade} destinatário(s): {Assunto}", m.Para.Count + m.Copia.Count, m.Assunto);
    }

    /// <summary>Endereço aceito pelo envio (sintaxe válida, sem nome nem quebra de linha).</summary>
    public static bool EnderecoValido(string? email)
        => !string.IsNullOrWhiteSpace(email) && email.Length <= 254 && !email.Any(char.IsWhiteSpace)
           && MailboxAddress.TryParse(email, out var m) && m.Address == email && email.IndexOf('@') > 0 && email.LastIndexOf('.') > email.IndexOf('@');
}
