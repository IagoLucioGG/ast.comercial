using System.Text;
using System.Text.Json;
using AST.Comercial.Application;
using AST.Comercial.Application.Servicos;
using AST.Comercial.Domain.Entidades;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

public record AnonimizarRequest(string? Confirmacao);

/// <summary>
/// Dados pessoais (LGPD) de cliente pessoa física e contato. Só administrador (a matriz de rotas e o serviço conferem).
/// GET  api/lgpd/{cliente|contato}/{id}/exportar?formato=json|csv → baixa os campos marcados, consentimentos e histórico.
/// POST api/lgpd/{cliente|contato}/{id}/anonimizar               → corpo { confirmacao: "nome do registro" }; irreversível.
/// </summary>
[ApiController]
[Route("api/lgpd/{entidade}/{registroId:long}")]
public class LgpdController(ILgpdServico servico) : ControllerBase
{
    private static EntidadeAlvo Entidade(string nome) => nome.ToLowerInvariant() switch
    {
        "cliente" or "clientes" => EntidadeAlvo.Cliente,
        "contato" or "contatos" or "pessoacontato" or "pessoascontato" => EntidadeAlvo.PessoaContato,
        _ => throw new RegraNegocioException("Use cliente ou contato."),
    };

    [HttpGet("exportar")]
    public async Task<IActionResult> Exportar(string entidade, long registroId, [FromQuery] string? formato, CancellationToken ct)
    {
        var alvo = Entidade(entidade);
        var dados = await servico.ExportarAsync(alvo, registroId, ct);
        var nome = $"dados-pessoais-{alvo.ToString().ToLowerInvariant()}-{registroId}";
        if (string.Equals(formato, "csv", StringComparison.OrdinalIgnoreCase))
            return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(LgpdServico.ParaCsv(dados))).ToArray(), "text/csv; charset=utf-8", nome + ".csv");
        if (!string.IsNullOrEmpty(formato) && !string.Equals(formato, "json", StringComparison.OrdinalIgnoreCase))
            throw new RegraNegocioException("Formato inválido. Use json ou csv.");
        var json = JsonSerializer.SerializeToUtf8Bytes(dados, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        return File(json, "application/json; charset=utf-8", nome + ".json");
    }

    [HttpPost("anonimizar")]
    public async Task<ActionResult<ResultadoAnonimizacao>> Anonimizar(string entidade, long registroId, [FromBody] AnonimizarRequest? corpo, CancellationToken ct)
        => Ok(await servico.AnonimizarAsync(Entidade(entidade), registroId, corpo?.Confirmacao, ct));
}
