using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Assinatura;
namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Provedores de assinatura dos testes (sem internet): guardam os envelopes em memória e deixam o teste decidir quem assinou.
/// O webhook usa o mesmo HMAC dos provedores reais (cabeçalho Content-Hmac sobre o corpo, com o segredo configurado).
/// </summary>
public sealed class ProvedoresAssinaturaFalsos : IProvedoresAssinatura
{
    public ProvedorAssinaturaFalso Clicksign { get; } = new("Clicksign");
    public ProvedorAssinaturaFalso D4Sign { get; } = new("D4Sign");
    public IReadOnlyList<string> Nomes => ["Clicksign", "D4Sign"];
    public IProvedorAssinatura? Obter(string? nome)
        => string.Equals(nome, "Clicksign", StringComparison.OrdinalIgnoreCase) ? Clicksign
         : string.Equals(nome, "D4Sign", StringComparison.OrdinalIgnoreCase) ? D4Sign : null;
}

public sealed class ProvedorAssinaturaFalso(string nome) : IProvedorAssinatura
{
    public sealed class Envelope
    {
        public required string Id { get; init; }
        public required CredenciaisAssinatura Credenciais { get; init; }
        public required PedidoEnvelope Pedido { get; init; }
        public StatusEnvelopeAssinatura Status { get; set; } = StatusEnvelopeAssinatura.Aguardando;
        public ConcurrentDictionary<string, StatusSignatario> Signatarios { get; } = new(StringComparer.OrdinalIgnoreCase);
        public string? Motivo { get; set; }
        public bool Cancelado { get; set; }
        public int Consultas;
        public int Downloads;
    }

    public ConcurrentDictionary<string, Envelope> Envelopes { get; } = new();
    public int Testes;
    /// <summary>Quando preenchido, a próxima chamada ao provedor falha com essa mensagem.</summary>
    public string? Falha { get; set; }

    public string Nome => nome;

    private void Checar()
    {
        if (Falha is { } f) throw new ProvedorAssinaturaException(f);
    }

    public Task<EnvelopeCriado> CriarEnvelopeAsync(CredenciaisAssinatura credenciais, PedidoEnvelope pedido, CancellationToken ct = default)
    {
        Checar();
        var id = $"env-{Guid.NewGuid():N}";
        var e = new Envelope { Id = id, Credenciais = credenciais, Pedido = pedido };
        foreach (var s in pedido.Signatarios) e.Signatarios[s.Email] = StatusSignatario.Aguardando;
        Envelopes[id] = e;
        return Task.FromResult(new EnvelopeCriado(id, pedido.Signatarios.ToDictionary(s => s.Email, s => $"sig-{Guid.NewGuid():N}")));
    }

    /// <summary>O teste faz o signatário assinar (ou recusar) no "provedor".</summary>
    public void Assinar(string envelopeId, string email, StatusSignatario status = StatusSignatario.Assinado) => Envelopes[envelopeId].Signatarios[email] = status;

    public void Concluir(string envelopeId)
    {
        var e = Envelopes[envelopeId];
        foreach (var k in e.Signatarios.Keys) e.Signatarios[k] = StatusSignatario.Assinado;
        e.Status = StatusEnvelopeAssinatura.Concluido;
    }

    public Task<SituacaoEnvelope> ConsultarAsync(CredenciaisAssinatura credenciais, string envelopeId, CancellationToken ct = default)
    {
        Checar();
        var e = Envelopes[envelopeId];
        Interlocked.Increment(ref e.Consultas);
        var sigs = e.Signatarios.Select(s => new SituacaoSignatario(s.Key, s.Value, s.Value == StatusSignatario.Assinado ? DateTime.UtcNow : null, null)).ToList();
        return Task.FromResult(new SituacaoEnvelope(e.Status, sigs, e.Motivo));
    }

    public Task<byte[]> BaixarAssinadoAsync(CredenciaisAssinatura credenciais, string envelopeId, CancellationToken ct = default)
    {
        Checar();
        var e = Envelopes[envelopeId];
        Interlocked.Increment(ref e.Downloads);
        // "Assinado": o PDF enviado mais uma marca no fim, para o teste reconhecer que é o arquivo do provedor.
        return Task.FromResult(e.Pedido.Pdf.Concat(Encoding.ASCII.GetBytes("\n%ASSINADO-PELO-FALSO\n")).ToArray());
    }

    public Task CancelarAsync(CredenciaisAssinatura credenciais, string envelopeId, CancellationToken ct = default)
    {
        Checar();
        var e = Envelopes[envelopeId];
        e.Cancelado = true;
        e.Status = StatusEnvelopeAssinatura.Cancelado;
        return Task.CompletedTask;
    }

    public Task TestarConexaoAsync(CredenciaisAssinatura credenciais, CancellationToken ct = default)
    {
        Interlocked.Increment(ref Testes);
        Checar();
        if (credenciais.Token != "token-valido") throw new ProvedorAssinaturaException($"A {Nome} recusou a requisição (401): token inválido.");
        return Task.CompletedTask;
    }

    public EventoWebhookAssinatura? LerWebhook(byte[] corpo, string? contentType)
    {
        try
        {
            using var doc = JsonDocument.Parse(corpo);
            var id = doc.RootElement.TryGetProperty("envelope", out var e) ? e.GetString() : null;
            return string.IsNullOrEmpty(id) ? null : new EventoWebhookAssinatura(id, null, doc.RootElement.TryGetProperty("motivo", out var m) ? m.GetString() : null);
        }
        catch (JsonException) { return null; }
    }

    public bool ValidarWebhook(CredenciaisAssinatura credenciais, IReadOnlyDictionary<string, string> cabecalhos, byte[] corpo, EventoWebhookAssinatura evento)
        => !string.IsNullOrWhiteSpace(credenciais.SegredoWebhook) && cabecalhos.TryGetValue("Content-Hmac", out var h) && HmacAssinatura.Confere(credenciais.SegredoWebhook, corpo, h);
}
