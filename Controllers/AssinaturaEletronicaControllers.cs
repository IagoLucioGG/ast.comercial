using System.Text.Json;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Infrastructure.Assinatura;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.OData.Routing.Controllers;
namespace AST.Comercial.Controllers;

/// <summary>Falha do provedor de assinatura = 502, PDF indisponível = 503, PDF lento = 504, sempre com { erro, status } e sem detalhes internos.</summary>
public class ErrosAssinaturaFilterAttribute : ExceptionFilterAttribute
{
    public override void OnException(ExceptionContext context)
    {
        var (status, mensagem) = context.Exception switch
        {
            ProvedorAssinaturaException e => (502, e.Message),
            AST.Comercial.Infrastructure.Pdf.PdfIndisponivelException e => (503, e.Message),
            TimeoutException e => (504, e.Message),
            _ => (0, ""),
        };
        if (status == 0) return;
        context.Result = new JsonResult(new { erro = mensagem, status }) { StatusCode = status };
        context.ExceptionHandled = true;
    }
}

/// <summary>Configuração da assinatura eletrônica (Configurações > Integrações). Só o administrador (regra da rota); credenciais nunca voltam.</summary>
[ApiController]
[ErrosAssinaturaFilter]
[Route("api/assinatura-eletronica")]
public class AssinaturaEletronicaController(IConfiguracaoAssinaturaServico servico) : ControllerBase
{
    [HttpGet("configuracao")]
    public async Task<ActionResult<ConfiguracaoAssinaturaDto>> Obter(CancellationToken ct) => Ok(await servico.ObterAsync(ct));

    [HttpPut("configuracao")]
    public async Task<ActionResult<ConfiguracaoAssinaturaDto>> Salvar([FromBody] SalvarConfiguracaoAssinaturaDto corpo, CancellationToken ct)
        => Ok(await servico.SalvarAsync(corpo, ct));

    [HttpPost("configuracao/testar")]
    public async Task<ActionResult> Testar(CancellationToken ct)
    {
        await servico.TestarAsync(ct);
        return Ok(new { ok = true, mensagem = "Conexão confirmada." });
    }
}

/// <summary>Assinatura eletrônica da proposta: status por signatário, envio, cancelamento e o PDF assinado.</summary>
[ErrosAssinaturaFilter]
public class AssinaturaPropostaController(IAssinaturaPropostaServico servico) : ODataController
{
    private static readonly JsonSerializerOptions OpcoesApi = new(JsonSerializerDefaults.Web);

    private ActionResult Resposta(AssinaturaPropostaDto? r) => r is null ? NotFound() : new JsonResult(r, OpcoesApi);

    [HttpGet("odata/Propostas({key})/Assinatura")]
    public async Task<ActionResult> Obter(long key, CancellationToken ct) => Resposta(await servico.ObterAsync(key, ct));

    [HttpPost("odata/Propostas({key})/EnviarAssinatura")]
    public async Task<ActionResult> Enviar(long key, [FromBody] EnviarAssinaturaRequest? corpo, CancellationToken ct)
        => Resposta(await servico.EnviarAsync(key, corpo ?? new EnviarAssinaturaRequest(null, null), ct));

    [HttpPost("odata/Propostas({key})/CancelarAssinatura")]
    public async Task<ActionResult> Cancelar(long key, CancellationToken ct) => Resposta(await servico.CancelarAsync(key, ct));

    /// <summary>Consulta o provedor agora (o mesmo que o webhook e a consulta periódica fazem).</summary>
    [HttpPost("odata/Propostas({key})/AtualizarAssinatura")]
    public async Task<ActionResult> Atualizar(long key, CancellationToken ct) => Resposta(await servico.AtualizarAsync(key, ct));

    /// <summary>PDF assinado do último envio concluído. Mesma permissão de ver a proposta.</summary>
    [HttpGet("odata/Propostas({key})/AssinaturaPdf")]
    public async Task<ActionResult> Pdf(long key, CancellationToken ct)
    {
        var arquivo = await servico.BaixarAssinadoAsync(key, ct);
        if (arquivo is null) return NotFound(new { erro = "Esta proposta não tem PDF assinado.", status = 404 });
        return File(arquivo.Conteudo, "application/pdf", arquivo.Nome);
    }
}

/// <summary>
/// Webhook público dos provedores. A autorização é a assinatura (HMAC) do aviso, conferida com o segredo da empresa dona do
/// envelope; sem ela nada é feito. O corpo é lido cru (a assinatura vale sobre os bytes) e limitado a 256 KB.
/// </summary>
[AllowAnonymous]
[ApiController]
[ErrosAssinaturaFilter]
[Route("api/publico/assinatura")]
public class AssinaturaWebhookController(IAssinaturaPropostaServico servico) : ControllerBase
{
    private const int LimiteCorpo = 256 * 1024;

    [HttpPost("{provedor}")]
    public async Task<ActionResult> Receber(string provedor, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        if (Request.ContentLength is > LimiteCorpo) return StatusCode(413, new { erro = "Corpo grande demais.", status = 413 });
        using var ms = new MemoryStream();
        var buffer = new byte[8192];
        int n;
        while ((n = await Request.Body.ReadAsync(buffer, ct)) > 0)
        {
            ms.Write(buffer, 0, n);
            if (ms.Length > LimiteCorpo) return StatusCode(413, new { erro = "Corpo grande demais.", status = 413 });
        }
        var cabecalhos = Request.Headers.ToDictionary(h => h.Key, h => h.Value.ToString(), StringComparer.OrdinalIgnoreCase);
        var r = await servico.ProcessarWebhookAsync(provedor, ms.ToArray(), Request.ContentType, cabecalhos, ct);
        return r switch
        {
            ResultadoWebhookAssinatura.Processado => Ok(new { ok = true }),
            ResultadoWebhookAssinatura.Ignorado => Ok(new { ok = true, ignorado = true }),
            ResultadoWebhookAssinatura.NaoReconhecido => StatusCode(400, new { erro = "Aviso não reconhecido.", status = 400 }),
            ResultadoWebhookAssinatura.AssinaturaInvalida => StatusCode(401, new { erro = "Assinatura do aviso inválida.", status = 401 }),
            _ => StatusCode(404, new { erro = "Provedor desconhecido.", status = 404 }),
        };
    }
}
