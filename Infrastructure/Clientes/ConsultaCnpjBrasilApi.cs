using System.Net;
using System.Text.Json;
using AST.Comercial.Application.Clientes;

namespace AST.Comercial.Infrastructure.Clientes;

/// <summary>
/// Consulta o CNPJ na BrasilAPI (https://brasilapi.com.br/api/cnpj/v1/{cnpj}).
/// O host é fixo (BaseAddress no registro) e só dígitos validados entram na URL: sem SSRF.
/// </summary>
public sealed class ConsultaCnpjBrasilApi(HttpClient http) : ICnpjConsulta
{
    public async Task<DadosCnpjDto?> ConsultarAsync(string cnpjSomenteDigitos, CancellationToken ct = default)
    {
        if (!CnpjUtil.EhValido(cnpjSomenteDigitos) || cnpjSomenteDigitos.Length != 14 || !cnpjSomenteDigitos.All(char.IsAsciiDigit))
            throw new ArgumentException("CNPJ inválido.", nameof(cnpjSomenteDigitos));

        try
        {
            using var resp = await http.GetAsync($"api/cnpj/v1/{cnpjSomenteDigitos}", ct);
            if (resp.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest) return null;
            if (!resp.IsSuccessStatusCode)
                throw new ConsultaCnpjIndisponivelException($"Serviço de consulta respondeu {(int)resp.StatusCode}.");
            return CnpjUtil.MapearBrasilApi(await resp.Content.ReadAsStringAsync(ct));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ConsultaCnpjIndisponivelException("Tempo esgotado ao consultar o CNPJ.");
        }
        catch (HttpRequestException ex)
        {
            throw new ConsultaCnpjIndisponivelException("Não foi possível acessar o serviço de consulta.", ex);
        }
        catch (JsonException ex)
        {
            throw new ConsultaCnpjIndisponivelException("Resposta inválida do serviço de consulta.", ex);
        }
    }
}
