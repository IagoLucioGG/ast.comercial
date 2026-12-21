using AST.Comercial.Domain.Entidades;
namespace AST.Comercial.Infrastructure.Assinatura;

/// <summary>Credenciais já decifradas, só em memória. Cada provedor usa o que precisa.</summary>
/// <param name="Producao">false = sandbox do provedor.</param>
/// <param name="Token">Clicksign: access token. D4Sign: tokenAPI.</param>
/// <param name="ChaveSecreta">D4Sign: cryptKey.</param>
/// <param name="Cofre">D4Sign: UUID do cofre (vazio = o primeiro da conta).</param>
/// <param name="SegredoWebhook">Segredo do HMAC que assina os avisos do provedor.</param>
public sealed record CredenciaisAssinatura(bool Producao, string Token, string? ChaveSecreta, string? Cofre, string? SegredoWebhook);

public sealed record SignatarioPedido(string Nome, string Email);

/// <param name="UrlWebhook">Endereço público do webhook (quando o provedor registra por documento, como o D4Sign); pode ser nulo.</param>
public sealed record PedidoEnvelope(string Nome, string NomeArquivo, byte[] Pdf, IReadOnlyList<SignatarioPedido> Signatarios,
    DateTime? PrazoUtc, string? Mensagem, string? UrlWebhook);

/// <summary>Envelope criado no provedor e o identificador de cada signatário (por e-mail, minúsculo).</summary>
public sealed record EnvelopeCriado(string EnvelopeId, IReadOnlyDictionary<string, string> SignatariosPorEmail);

public sealed record SituacaoSignatario(string Email, StatusSignatario Status, DateTime? Em, string? Motivo);

/// <summary>Situação do envelope no provedor. Signatários que o provedor não detalha ficam fora da lista.</summary>
public sealed record SituacaoEnvelope(StatusEnvelopeAssinatura Status, IReadOnlyList<SituacaoSignatario> Signatarios, string? MotivoRecusa);

/// <summary>O que o webhook diz: de qual envelope é o aviso. O estado verdadeiro sempre vem de <see cref="IProvedorAssinatura.ConsultarAsync"/>.</summary>
public sealed record EventoWebhookAssinatura(string EnvelopeId, string? Tipo, string? Motivo);

/// <summary>Falha ao falar com o provedor (rede, tempo, recusa ou resposta fora do esperado). A mensagem é segura para mostrar na tela.</summary>
public sealed class ProvedorAssinaturaException(string mensagem, Exception? inner = null) : Exception(mensagem, inner);

/// <summary>
/// Provedor de assinatura eletrônica. Cada adaptador fala só com o host fixo do provedor (sandbox ou produção) e converte
/// tudo para os tipos acima. Implementados: Clicksign (API v3, envelopes) e D4Sign. DocuSign ficou de fora: exige OAuth com JWT
/// assinado por chave RSA e consentimento por usuário, que pede um fluxo de configuração próprio.
/// </summary>
public interface IProvedorAssinatura
{
    /// <summary>Nome gravado na configuração e usado na URL do webhook (<c>Clicksign</c>, <c>D4Sign</c>).</summary>
    string Nome { get; }
    /// <summary>Cria o envelope com o PDF e os signatários e o deixa pronto para assinar (os signatários são avisados).</summary>
    Task<EnvelopeCriado> CriarEnvelopeAsync(CredenciaisAssinatura credenciais, PedidoEnvelope pedido, CancellationToken ct = default);
    Task<SituacaoEnvelope> ConsultarAsync(CredenciaisAssinatura credenciais, string envelopeId, CancellationToken ct = default);
    /// <summary>PDF assinado (só existe com o envelope concluído).</summary>
    Task<byte[]> BaixarAssinadoAsync(CredenciaisAssinatura credenciais, string envelopeId, CancellationToken ct = default);
    Task CancelarAsync(CredenciaisAssinatura credenciais, string envelopeId, CancellationToken ct = default);
    /// <summary>Chamada leve que confere as credenciais e o ambiente. Lança <see cref="ProvedorAssinaturaException"/> se falhar.</summary>
    Task TestarConexaoAsync(CredenciaisAssinatura credenciais, CancellationToken ct = default);
    /// <summary>Lê o aviso do provedor (JSON ou formulário); null se não for reconhecido. Não confia em nada do corpo: só serve para achar o envelope.</summary>
    EventoWebhookAssinatura? LerWebhook(byte[] corpo, string? contentType);
    /// <summary>Confere a assinatura (HMAC) do aviso com o segredo configurado. Sem segredo, falha.</summary>
    bool ValidarWebhook(CredenciaisAssinatura credenciais, IReadOnlyDictionary<string, string> cabecalhos, byte[] corpo, EventoWebhookAssinatura evento);
}

/// <summary>Acha o adaptador pelo nome (sem diferenciar maiúsculas).</summary>
public interface IProvedoresAssinatura
{
    IReadOnlyList<string> Nomes { get; }
    IProvedorAssinatura? Obter(string? nome);
}

public sealed class ProvedoresAssinatura(IEnumerable<IProvedorAssinatura> provedores) : IProvedoresAssinatura
{
    private readonly List<IProvedorAssinatura> lista = provedores.ToList();
    public IReadOnlyList<string> Nomes => lista.Select(p => p.Nome).ToList();
    public IProvedorAssinatura? Obter(string? nome) => lista.FirstOrDefault(p => string.Equals(p.Nome, nome?.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>HMAC-SHA256 em hexadecimal e a comparação em tempo constante, usados pelos dois provedores.</summary>
public static class HmacAssinatura
{
    public static string Hex(string segredo, byte[] dados)
        => Convert.ToHexString(System.Security.Cryptography.HMACSHA256.HashData(System.Text.Encoding.UTF8.GetBytes(segredo), dados)).ToLowerInvariant();

    /// <summary>Aceita "sha256=abc..." ou só o hex, em qualquer caixa.</summary>
    public static bool Confere(string segredo, byte[] dados, string? recebido)
    {
        if (string.IsNullOrWhiteSpace(segredo) || string.IsNullOrWhiteSpace(recebido)) return false;
        var r = recebido.Trim();
        if (r.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase)) r = r[7..];
        var esperado = System.Text.Encoding.ASCII.GetBytes(Hex(segredo, dados));
        return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(esperado, System.Text.Encoding.ASCII.GetBytes(r.ToLowerInvariant()));
    }
}
