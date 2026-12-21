using System.Collections.Concurrent;
using AST.Comercial.Infrastructure.Email;

namespace AST.Comercial.Tests.Integracao;

/// <summary>E-mail dos testes: guarda as mensagens em memória. Destinatário "recusa@..." simula o servidor recusando.</summary>
public sealed class CaixaEmailTeste : IEnvioEmail
{
    public ConcurrentQueue<MensagemEmail> Mensagens { get; } = new();

    public bool Configurado => true;

    public Task EnviarAsync(MensagemEmail mensagem, CancellationToken ct)
    {
        if (mensagem.Para.Any(p => p.StartsWith("recusa@", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("550 Caixa postal inexistente");
        Mensagens.Enqueue(mensagem);
        return Task.CompletedTask;
    }

    /// <summary>Última mensagem enviada para o endereço.</summary>
    public MensagemEmail? Para(string email) => Mensagens.LastOrDefault(m => m.Para.Contains(email, StringComparer.OrdinalIgnoreCase));
}
