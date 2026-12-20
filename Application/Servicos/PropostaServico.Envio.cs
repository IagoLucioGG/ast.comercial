using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Email;
using AST.Comercial.Infrastructure.Pdf;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Envio da proposta ao cliente (e-mail, WhatsApp, link) com um código por envio no link, e o rastreio das aberturas.
/// Enviar = compartilhar: valem as mesmas regras (aprovação, revisão atual) e o documento é gerado de novo.
/// </summary>
public partial class PropostaServico
{
    private const int MaximoDestinatarios = 10;

    public async Task<ResultadoEnvioPropostaDto?> EnviarEmailAsync(long id, EnviarEmailPropostaRequest r, CancellationToken ct = default)
    {
        var para = Enderecos(r.Para, "destinatário", obrigatorio: true);
        var copia = Enderecos(r.Copia, "cópia", obrigatorio: false);
        var assunto = (r.Assunto ?? "").Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (assunto.Length is 0 or > 200) throw new RegraNegocioException("Informe o assunto (até 200 caracteres).");
        var mensagem = (r.Mensagem ?? "").Trim();
        if (mensagem.Length > 5000) throw new RegraNegocioException("A mensagem pode ter até 5000 caracteres.");
        if (!email.Configurado) throw new EmailIndisponivelException("O envio de e-mail não está configurado no servidor.");

        var preparo = await PrepararEnvioAsync(id, r.Origem, ct);
        if (preparo is null) return null;
        var (p, envio, link) = preparo.Value;
        envio.Canal = CanalEnvioProposta.Email;
        envio.Destinatarios = string.Join(", ", para);
        envio.Copia = copia.Count == 0 ? null : string.Join(", ", copia);
        envio.Assunto = assunto;
        envio.Mensagem = mensagem;
        envio.ComPdf = r.AnexarPdf;

        var anexos = new List<AnexoEmail>();
        if (r.AnexarPdf)
        {
            try
            {
                var arquivo = await PdfAsync(id, ct);
                if (arquivo is not null) anexos.Add(new AnexoEmail(arquivo.NomeArquivo, arquivo.Conteudo, "application/pdf"));
            }
            catch (PdfIndisponivelException)
            {
                throw new RegraNegocioException("O PDF não está disponível agora. Envie sem o anexo: o cliente baixa o PDF pelo link.");
            }
        }

        var (empresa, responsavelEmail, responsavelNome) = await RemetenteAsync(p, ct);
        var codigo = CodigoProposta.De(p);
        var (html, texto) = CorpoEmail(mensagem, link, codigo, p.Titulo, empresa, p.DataExpiracao, responsavelNome, await FusoDaPropostaAsync(p, ct));
        try
        {
            await email.EnviarAsync(new MensagemEmail(para, copia, assunto, html, texto,
                EnvioEmailSmtp.EnderecoValido(responsavelEmail) ? responsavelEmail : null, empresa, anexos, p.EmpresaId, "Proposta"), ct);
            envio.Situacao = SituacaoEnvioProposta.Enviado;
        }
        catch (Exception e) when (e is not OperationCanceledException and not EmailIndisponivelException)
        {
            envio.Situacao = SituacaoEnvioProposta.Falhou;
            envio.Erro = Truncar(e.Message, 1000);
        }
        db.EnviosProposta.Add(envio);
        await db.SaveChangesAsync(ct);
        return new ResultadoEnvioPropostaDto(envio.Id, link, envio.Situacao.ToString(), envio.Erro, null);
    }

    /// <summary>WhatsApp (devolve o link wa.me com a mensagem) ou link copiado: registra o envio com código próprio.</summary>
    public async Task<ResultadoEnvioPropostaDto?> RegistrarEnvioAsync(long id, RegistrarEnvioPropostaRequest r, CancellationToken ct = default)
    {
        if (!Enum.TryParse<CanalEnvioProposta>(r.Canal, true, out var canal) || canal == CanalEnvioProposta.Email || !Enum.IsDefined(canal))
            throw new RegraNegocioException("Canal inválido: use WhatsApp ou Link.");
        var mensagem = (r.Mensagem ?? "").Trim();
        if (mensagem.Length > 2000) throw new RegraNegocioException("A mensagem pode ter até 2000 caracteres.");
        string? telefone = null;
        if (canal == CanalEnvioProposta.WhatsApp)
        {
            var pais = await db.Empresas.AsNoTracking().Where(e => e.Id == db.EmpresaIdAtual).Select(e => e.PaisPadrao).FirstOrDefaultAsync(ct);
            telefone = Telefone(r.Destinatario, Conta.FormatosRegionais.DdiDe(pais))
                ?? throw new RegraNegocioException("Informe o celular com DDD (ex.: 11 98765-4321) ou com o código do país (ex.: +351 912 345 678).");
        }

        var preparo = await PrepararEnvioAsync(id, r.Origem, ct);
        if (preparo is null) return null;
        var (_, envio, link) = preparo.Value;
        envio.Canal = canal;
        envio.Destinatarios = telefone;
        envio.Mensagem = mensagem.Length == 0 ? null : mensagem;
        envio.Situacao = SituacaoEnvioProposta.Enviado;
        db.EnviosProposta.Add(envio);
        await db.SaveChangesAsync(ct);

        string? whatsapp = null;
        if (telefone is not null)
        {
            var textoCompleto = mensagem.Length == 0 ? link : $"{mensagem}\n\n{link}";
            whatsapp = $"https://wa.me/{telefone}?text={Uri.EscapeDataString(textoCompleto)}";
        }
        return new ResultadoEnvioPropostaDto(envio.Id, link, envio.Situacao.ToString(), null, whatsapp);
    }

    /// <summary>Tenta de novo um e-mail que falhou, com os mesmos destinatários, assunto, mensagem e anexo (novo envio).</summary>
    public async Task<ResultadoEnvioPropostaDto?> ReenviarAsync(long id, long envioId, string? origem, CancellationToken ct = default)
    {
        var e = await db.EnviosProposta.AsNoTracking().FirstOrDefaultAsync(x => x.Id == envioId && x.PropostaId == id, ct);
        if (e is null) return null;
        if (e.Canal != CanalEnvioProposta.Email) throw new RegraNegocioException("Só e-mail pode ser reenviado por aqui; para WhatsApp, use Enviar.");
        if (e.Situacao != SituacaoEnvioProposta.Falhou) throw new RegraNegocioException("Este e-mail já foi enviado.");
        return await EnviarEmailAsync(id, new EnviarEmailPropostaRequest([e.Destinatarios ?? ""], e.Copia is null ? null : [e.Copia],
            e.Assunto, e.Mensagem, e.ComPdf, origem), ct);
    }

    public async Task<EnviosPropostaDto?> ListarEnviosAsync(long id, CancellationToken ct = default)
    {
        var p = await db.Propostas.AsNoTracking().Where(x => x.Id == id).Select(x => new { x.Id, x.AberturasExternas, x.UltimaAberturaExterna }).FirstOrDefaultAsync(ct);
        if (p is null) return null;
        var envios = await db.EnviosProposta.AsNoTracking().Where(e => e.PropostaId == id).OrderByDescending(e => e.CriadoEm).Take(100)
            .Select(e => new EnvioPropostaDto(e.Id, e.Canal.ToString(), e.Destinatarios, e.Copia, e.Assunto, e.ComPdf, e.Situacao.ToString(), e.Erro,
                e.UsuarioNome, e.CriadoEm, e.Aberturas, e.PrimeiraAberturaEm, e.UltimaAberturaEm))
            .ToListAsync(ct);
        var canais = envios.ToDictionary(e => e.Id, e => e.Canal);
        var aberturas = await db.AberturasProposta.AsNoTracking().Where(a => a.PropostaId == id).OrderByDescending(a => a.Em).Take(50)
            .Select(a => new { a.Em, a.Navegador, a.EnvioPropostaId }).ToListAsync(ct);
        return new EnviosPropostaDto(envios, p.AberturasExternas, p.UltimaAberturaExterna,
            aberturas.Select(a => new AberturaPropostaDto(a.Em, a.Navegador, a.EnvioPropostaId is { } eid && canais.TryGetValue(eid, out var c) ? c : null)).ToList());
    }

    // ---------------- Apoio ----------------

    /// <summary>Compartilha (regras de aprovação e revisão, documento atualizado) e prepara o envio com o link próprio.</summary>
    private async Task<(Proposta Proposta, EnvioProposta Envio, string Link)?> PrepararEnvioAsync(long id, string? origem, CancellationToken ct)
    {
        var compartilhamento = await CompartilharAsync(id, ct);
        if (compartilhamento is null) return null;
        var p = await db.Propostas.FirstAsync(x => x.Id == id, ct);
        var baseUrl = UrlPublica(origem);
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var envio = new EnvioProposta
        {
            EmpresaId = p.EmpresaId, PropostaId = p.Id, Token = token, UsuarioId = db.UsuarioIdAtual,
            UsuarioNome = Truncar(db.UsuarioAtual, 200),
        };
        return (p, envio, $"{baseUrl}/p/{compartilhamento.Chave}?e={token}");
    }

    /// <summary>Endereço do sistema para o link: <c>App:UrlPublica</c> ou, sem ele, a origem da tela (http/https, sem caminho).</summary>
    private string UrlPublica(string? origem)
    {
        var configurada = configuracao["App:UrlPublica"];
        var candidato = !string.IsNullOrWhiteSpace(configurada) ? configurada : origem;
        if (!Uri.TryCreate(candidato?.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new RegraNegocioException("Endereço do sistema desconhecido para montar o link (configure App:UrlPublica).");
        return uri.GetLeftPart(UriPartial.Authority);
    }

    private static List<string> Enderecos(IEnumerable<string>? lista, string papel, bool obrigatorio)
    {
        var enderecos = (lista ?? []).SelectMany(x => (x ?? "").Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Select(x => x.ToLowerInvariant()).Distinct().ToList();
        if (obrigatorio && enderecos.Count == 0) throw new RegraNegocioException("Informe ao menos um e-mail de destinatário.");
        if (enderecos.Count > MaximoDestinatarios) throw new RegraNegocioException($"No máximo {MaximoDestinatarios} e-mails de {papel}.");
        var invalido = enderecos.FirstOrDefault(e => !EnvioEmailSmtp.EnderecoValido(e));
        if (invalido is not null) throw new RegraNegocioException($"E-mail de {papel} inválido: {invalido}");
        return enderecos;
    }

    [GeneratedRegex(@"\D")]
    private static partial Regex RegexNaoDigito();

    /// <summary>Celular só com dígitos e o código do país (o da conta, 55 por padrão, quando vier só o número nacional).</summary>
    public static string? Telefone(string? texto, string ddi = "55")
    {
        var digitos = RegexNaoDigito().Replace(texto ?? "", "");
        var internacional = digitos.StartsWith("00");
        if (internacional) digitos = digitos[2..];
        if (ddi == "55")
        {
            if (digitos.Length is 10 or 11) digitos = "55" + digitos;
            return digitos.Length is >= 12 and <= 15 ? digitos : null;
        }
        if (!internacional && !digitos.StartsWith(ddi) && digitos.Length is >= 7 and <= 11) digitos = ddi + digitos;
        return digitos.Length is >= 10 and <= 15 ? digitos : null;
    }

    private async Task<(string Empresa, string? Email, string? Nome)> RemetenteAsync(Proposta p, CancellationToken ct)
    {
        var empresa = await db.Empresas.AsNoTracking().Where(e => e.Id == p.EmpresaId).Select(e => e.Nome).FirstOrDefaultAsync(ct) ?? "AST Comercial";
        var usuarioId = p.ResponsavelId ?? db.UsuarioIdAtual;
        var usuario = usuarioId is null ? null
            : await db.Usuarios.AsNoTracking().Where(u => u.Id == usuarioId).Select(u => new { u.Email, u.Nome }).FirstOrDefaultAsync(ct);
        return (empresa, usuario?.Email, usuario?.Nome);
    }

    /// <summary>Corpo do e-mail: a mensagem (texto, escapado), o botão do link e o rodapé com o código e a validade.</summary>
    private static (string Html, string Texto) CorpoEmail(string mensagem, string link, string codigo, string? titulo, string empresa, DateTime? validade, string? responsavel, TimeZoneInfo fuso)
    {
        var enc = (string s) => WebUtility.HtmlEncode(s);
        var paragrafos = mensagem.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries)
            .Select(par => $"<p style=\"margin:0 0 14px\">{enc(par).Replace("\n", "<br>")}</p>");
        var validadeTexto = validade is { } v ? $" · válida até {TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(v, DateTimeKind.Utc), fuso).ToString("dd/MM/yyyy")}" : "";
        var html = new StringBuilder()
            .Append("<div style=\"font-family:Arial,Helvetica,sans-serif;font-size:15px;line-height:1.5;color:#1f2933;max-width:600px\">")
            .Append(string.Concat(paragrafos))
            .Append($"<p style=\"margin:24px 0\"><a href=\"{enc(link)}\" style=\"background:#1d4ed8;color:#ffffff;text-decoration:none;padding:12px 22px;border-radius:6px;font-weight:bold;display:inline-block\">Ver a proposta</a></p>")
            .Append($"<p style=\"font-size:12px;color:#6b7280;margin:0\">{enc(empresa)} · {enc(codigo)}{(string.IsNullOrWhiteSpace(titulo) ? "" : " · " + enc(titulo))}{enc(validadeTexto)}</p>")
            .Append($"<p style=\"font-size:12px;color:#6b7280;margin:4px 0 0\">Se o botão não abrir, copie o endereço: {enc(link)}</p>")
            .Append("</div>").ToString();
        var texto = $"{mensagem}\n\nVer a proposta: {link}\n\n{empresa} · {codigo}{(string.IsNullOrWhiteSpace(titulo) ? "" : " · " + titulo)}{validadeTexto}"
            + (string.IsNullOrWhiteSpace(responsavel) ? "" : $"\n{responsavel}");
        return (html, texto);
    }

    /// <summary>Fuso da conta dona da proposta (vale também no link público, que não tem usuário logado).</summary>
    private Task<TimeZoneInfo> FusoDaPropostaAsync(Proposta p, CancellationToken ct)
        => Infrastructure.Fusos.FusoHorarioEmpresa.ObterAsync(db, p.EmpresaId, ct);


    /// <summary>
    /// Abertura do link público: conta uma vez a cada 30 minutos por navegador e origem; a primeira de todas dispara
    /// "Proposta visualizada". O código do envio (?e=) diz de qual envio veio.
    /// </summary>
    private async Task RegistrarAberturaAsync(Proposta p, string? tokenEnvio, string? navegador, string? ip, CancellationToken ct)
    {
        var agora = DateTime.UtcNow;
        var origem = string.IsNullOrWhiteSpace(ip) ? null
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{p.EmpresaId}:{ip}")))[..32];
        var nav = Truncar(Limpar(navegador), 200);
        var envio = string.IsNullOrWhiteSpace(tokenEnvio) || tokenEnvio.Length > 64 ? null
            : await db.EnviosProposta.FirstOrDefaultAsync(e => e.PropostaId == p.Id && e.Token == tokenEnvio, ct);
        var limite = agora.AddMinutes(-30);
        var repetida = await db.AberturasProposta.AnyAsync(a => a.PropostaId == p.Id && a.EnvioPropostaId == (envio == null ? null : envio.Id)
            && a.OrigemHash == origem && a.Navegador == nav && a.Em > limite, ct);
        p.UltimaAberturaExterna = agora;
        if (!repetida)
        {
            db.AberturasProposta.Add(new AberturaProposta { EmpresaId = p.EmpresaId, PropostaId = p.Id, EnvioPropostaId = envio?.Id, Em = agora, Navegador = nav, OrigemHash = origem });
            p.AberturasExternas++;
            if (envio is not null)
            {
                envio.Aberturas++;
                envio.PrimeiraAberturaEm ??= agora;
                envio.UltimaAberturaEm = agora;
            }
        }
        await db.SaveChangesAsync(ct);
        if (!repetida && p.AberturasExternas == 1)
            await publicador.PublicarEventoAsync(new EventoAutomacao
            {
                EmpresaId = p.EmpresaId, RegistroId = p.Id, EntidadeAlvo = "Proposta", Gatilho = "PropostaVisualizada", DisparadoPor = db.UsuarioAtual,
            }, ct);
    }
}
