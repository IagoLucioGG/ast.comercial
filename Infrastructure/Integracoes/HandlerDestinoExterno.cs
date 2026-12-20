using System.Net;
using System.Net.Sockets;
using AST.Comercial.Infrastructure.Automacoes;

namespace AST.Comercial.Infrastructure.Integracoes;

/// <summary>
/// Conexão HTTP para destinos escolhidos por usuários (ação "Chamar webhook" das automações e REST hooks).
/// O endereço é conferido de novo na hora de conectar (anti-SSRF e DNS rebinding): só IPs públicos, sem redirecionamento
/// e sem proxy.
/// </summary>
public static class HandlerDestinoExterno
{
    public static SocketsHttpHandler Criar() => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        ConnectTimeout = TimeSpan.FromSeconds(10),
        ConnectCallback = async (ctx, token) =>
        {
            var ips = await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host, token);
            if (ips.Length == 0 || ips.Any(CatalogoAutomacao.EhEnderecoPrivado))
                throw new HttpRequestException("Destino do webhook aponta para endereço local/privado.");
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(ips, ctx.DnsEndPoint.Port, token);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch { socket.Dispose(); throw; }
        }
    };
}

/// <summary>Origem do handler HTTP dos REST hooks. Os testes trocam por um handler falso (sem internet).</summary>
public interface IFabricaHttpDestino
{
    HttpMessageHandler CriarHandler();
}

public sealed class FabricaHttpDestinoSegura : IFabricaHttpDestino
{
    public HttpMessageHandler CriarHandler() => HandlerDestinoExterno.Criar();
}
