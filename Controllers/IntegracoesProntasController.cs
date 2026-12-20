using System.Text.Json;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

/// <summary>
/// Integrações prontas (Configurações &gt; Integrações): conexões do RD Station, chaves de API e inscrições de REST hooks.
/// Rota fora da matriz de permissões (api/integracoes-prontas): só o Administrador acessa.
/// </summary>
[Route("api/integracoes-prontas")]
public class IntegracoesProntasController(IRdStationServico rd, IChavesApiServico chaves, IHooksServico hooks) : ControllerBase
{
    private ObjectResult Erro(int status, string mensagem) => StatusCode(status, new { erro = mensagem, status });

    // ------------------------------------------------------------------ RD Station

    [HttpGet("rd-station")]
    public async Task<ActionResult> ListarRd(CancellationToken ct)
    {
        var (urlBase, conexoes) = await rd.ListarAsync(ct);
        return Ok(new { urlBase, conexoes });
    }

    [HttpGet("rd-station/campos")]
    public async Task<ActionResult> CamposRd(CancellationToken ct) => Ok(await rd.CamposAsync(ct));

    [HttpPost("rd-station")]
    public async Task<ActionResult> CriarRd([FromBody] ConexaoRdStationEntradaDto? corpo, CancellationToken ct)
    {
        if (corpo is null) return Erro(400, "Corpo da requisição inválido.");
        var dto = await rd.CriarAsync(corpo, ct);
        return Created($"/api/integracoes-prontas/rd-station/{dto.Id}", dto);
    }

    [HttpPut("rd-station/{id:long}")]
    public async Task<ActionResult> AtualizarRd(long id, [FromBody] ConexaoRdStationEntradaDto? corpo, CancellationToken ct)
    {
        if (corpo is null) return Erro(400, "Corpo da requisição inválido.");
        return await rd.AtualizarAsync(id, corpo, ct) is { } dto ? Ok(dto) : Erro(404, "Conexão não encontrada.");
    }

    [HttpPost("rd-station/{id:long}/ativar")]
    public async Task<ActionResult> AtivarRd(long id, CancellationToken ct)
        => await rd.DefinirHabilitadoAsync(id, true, ct) is { } dto ? Ok(dto) : Erro(404, "Conexão não encontrada.");

    [HttpPost("rd-station/{id:long}/desativar")]
    public async Task<ActionResult> DesativarRd(long id, CancellationToken ct)
        => await rd.DefinirHabilitadoAsync(id, false, ct) is { } dto ? Ok(dto) : Erro(404, "Conexão não encontrada.");

    [HttpPost("rd-station/{id:long}/regenerar-token")]
    public async Task<ActionResult> RegenerarRd(long id, CancellationToken ct)
        => await rd.RegenerarTokenAsync(id, ct) is { } dto ? Ok(dto) : Erro(404, "Conexão não encontrada.");

    [HttpDelete("rd-station/{id:long}")]
    public async Task<ActionResult> RemoverRd(long id, CancellationToken ct)
        => await rd.RemoverAsync(id, ct) ? NoContent() : Erro(404, "Conexão não encontrada.");

    // ------------------------------------------------------------------ Chaves de API

    [HttpGet("chaves-api")]
    public async Task<ActionResult> ListarChaves(CancellationToken ct) => Ok(await chaves.ListarAsync(ct));

    [HttpPost("chaves-api")]
    public async Task<ActionResult> CriarChave([FromBody] ChaveApiEntradaDto? corpo, CancellationToken ct)
    {
        if (corpo is null) return Erro(400, "Corpo da requisição inválido.");
        Response.Headers.CacheControl = "no-store";
        var dto = await chaves.CriarAsync(corpo, ct);
        return Created($"/api/integracoes-prontas/chaves-api/{dto.Chave.Id}", dto);
    }

    [HttpDelete("chaves-api/{id:long}")]
    public async Task<ActionResult> RevogarChave(long id, CancellationToken ct)
        => await chaves.RevogarAsync(id, ct) ? NoContent() : Erro(404, "Chave não encontrada.");

    // ------------------------------------------------------------------ Hooks (visão do administrador)

    [HttpGet("hooks")]
    public async Task<ActionResult> ListarHooks(CancellationToken ct) => Ok(await hooks.ListarAsync(todas: true, ct));

    [HttpGet("hooks/{id:long}/entregas")]
    public async Task<ActionResult> EntregasHook(long id, [FromQuery] int top = 50, CancellationToken ct = default)
        => Ok(await hooks.EntregasAsync(id, top, ct));

    [HttpDelete("hooks/{id:long}")]
    public async Task<ActionResult> CancelarHook(long id, CancellationToken ct)
        => await hooks.CancelarAsync(id, administrador: true, ct) ? NoContent() : Erro(404, "Assinatura não encontrada.");
}

/// <summary>
/// REST hooks para Zapier, Make e n8n. Autenticação por JWT ou pelo cabeçalho X-Api-Key (chave de API da empresa).
/// Cada usuário vê e cancela só as próprias assinaturas (o Administrador cancela qualquer uma).
/// </summary>
[Route("api/hooks")]
public class HooksController(IHooksServico servico, AppDbContext db) : ControllerBase
{
    private ObjectResult Erro(int status, string mensagem) => StatusCode(status, new { erro = mensagem, status });

    [HttpGet("eventos")]
    public ActionResult Eventos() => Ok(servico.Eventos());

    [HttpGet]
    public async Task<ActionResult> Listar(CancellationToken ct) => Ok(await servico.ListarAsync(todas: false, ct));

    /// <summary>Assina um evento. Resposta: { id, evento, entidade, url, segredo }. O segredo assina os envios (HMAC-SHA256).</summary>
    [HttpPost]
    public async Task<ActionResult> Assinar([FromBody] AssinaturaHookEntradaDto? corpo, CancellationToken ct)
    {
        if (corpo is null) return Erro(400, "Corpo da requisição inválido.");
        Response.Headers.CacheControl = "no-store";
        var dto = await servico.AssinarAsync(corpo, ct);
        return Created($"/api/hooks/{dto.Id}", dto);
    }

    [HttpDelete("{id:long}")]
    public async Task<ActionResult> Cancelar(long id, CancellationToken ct)
        => await servico.CancelarAsync(id, db.PerfilAtual == PerfilUsuario.Administrador, ct) ? NoContent() : Erro(404, "Assinatura não encontrada.");

    /// <summary>Lista com um corpo de exemplo do evento (o Zapier usa para mostrar os campos).</summary>
    [HttpGet("amostra/{entidade}/{evento}")]
    public async Task<ActionResult> Amostra(string entidade, string evento, CancellationToken ct)
        => Ok(await servico.AmostraAsync(entidade, evento, ct));
}

/// <summary>
/// Webhook público de conversões do RD Station. A autorização é a posse do token da conexão (256 bits aleatórios);
/// token errado ou conexão desligada responde 404. Tem limite de taxa e de tamanho (256 KB).
/// </summary>
[AllowAnonymous]
[Route("api/publico/rd-station")]
public class RdStationPublicoController(IRdStationPublicoServico servico) : ControllerBase
{
    private ObjectResult Erro(int status, string mensagem) => StatusCode(status, new { erro = mensagem, status });

    [HttpPost("{token}")]
    [RequestSizeLimit(262144)]
    public async Task<ActionResult> Receber(string token, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        JsonElement corpo;
        try
        {
            using var doc = await JsonDocument.ParseAsync(Request.Body, new JsonDocumentOptions { MaxDepth = 16 }, ct);
            corpo = doc.RootElement.Clone();
        }
        catch (JsonException) { return Erro(400, "JSON inválido."); }

        var r = await servico.ReceberAsync(token, corpo, ObterIp(), ct);
        switch (r.Resultado)
        {
            case ResultadoEntradaRd.Ok:
                return Ok(new { recebido = true, criados = r.Criados, duplicados = r.Duplicados, avisos = r.Avisos ?? [] });
            case ResultadoEntradaRd.NaoEncontrado:
                return Erro(404, "Conexão não encontrada.");
            case ResultadoEntradaRd.LimiteExcedido:
                Response.Headers["Retry-After"] = "60";
                return Erro(429, "Muitos envios em pouco tempo. Tente novamente em instantes.");
            default:
                return StatusCode(422, new { erro = r.Erro ?? "Envio inválido.", avisos = r.Avisos ?? [], status = 422 });
        }
    }

    private string ObterIp()
    {
        var xff = Request.Headers["X-Forwarded-For"].ToString().Split(',', StringSplitOptions.TrimEntries).FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(xff)) return xff.Length > 45 ? xff[..45] : xff;
        return HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";
    }
}
