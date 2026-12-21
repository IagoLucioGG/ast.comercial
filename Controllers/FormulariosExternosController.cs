using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

/// <summary>Administração dos formulários externos (Configurações). A permissão é a de formulários (MapaPermissaoRotas).</summary>
[Route("api/formularios-externos")]
public class FormulariosExternosController(IFormularioExternoServico servico) : ControllerBase
{
    private ObjectResult Erro(int status, string mensagem) => StatusCode(status, new { erro = mensagem, status });

    [HttpGet]
    public async Task<ActionResult> Listar(CancellationToken ct) => Ok(await servico.ListarAsync(ct));

    [HttpGet("campos-disponiveis")]
    public async Task<ActionResult> CamposDisponiveis(CancellationToken ct) => Ok(await servico.CamposDisponiveisAsync(ct));

    [HttpGet("{id:long}")]
    public async Task<ActionResult> Obter(long id, CancellationToken ct)
        => await servico.ObterAsync(id, ct) is { } dto ? Ok(dto) : Erro(404, "Formulário não encontrado.");

    [HttpPost]
    public async Task<ActionResult> Criar([FromBody] FormularioExternoEntradaDto? corpo, CancellationToken ct)
    {
        if (corpo is null) return Erro(400, "Corpo da requisição inválido.");
        var dto = await servico.CriarAsync(corpo, ct);
        return Created($"/api/formularios-externos/{dto.Id}", dto);
    }

    [HttpPut("{id:long}")]
    public async Task<ActionResult> Atualizar(long id, [FromBody] FormularioExternoEntradaDto? corpo, CancellationToken ct)
    {
        if (corpo is null) return Erro(400, "Corpo da requisição inválido.");
        return await servico.AtualizarAsync(id, corpo, ct) is { } dto ? Ok(dto) : Erro(404, "Formulário não encontrado.");
    }

    [HttpPost("{id:long}/ativar")]
    public async Task<ActionResult> Ativar(long id, CancellationToken ct)
        => await servico.DefinirHabilitadoAsync(id, true, ct) is { } dto ? Ok(dto) : Erro(404, "Formulário não encontrado.");

    [HttpPost("{id:long}/desativar")]
    public async Task<ActionResult> Desativar(long id, CancellationToken ct)
        => await servico.DefinirHabilitadoAsync(id, false, ct) is { } dto ? Ok(dto) : Erro(404, "Formulário não encontrado.");

    [HttpDelete("{id:long}")]
    public async Task<ActionResult> Remover(long id, CancellationToken ct)
        => await servico.RemoverAsync(id, ct) ? NoContent() : Erro(404, "Formulário não encontrado.");

    [HttpGet("{id:long}/envios")]
    public async Task<ActionResult> Envios(long id, [FromQuery] int top = 50, CancellationToken ct = default)
        => await servico.EnviosAsync(id, top, ct) is { } lista ? Ok(lista) : Erro(404, "Formulário não encontrado.");
}

/// <summary>
/// Página pública (anônima) de um formulário externo. A autorização é a posse do token (256 bits aleatórios).
/// Anônimo precisa de [AllowAnonymous] por causa do AuthorizeFilter global. O envio tem limite por IP e por formulário.
/// </summary>
[AllowAnonymous]
[Route("api/publico/formularios")]
public class FormularioExternoPublicoController(IFormularioExternoPublicoServico servico) : ControllerBase
{
    private ObjectResult Erro(int status, string mensagem) => StatusCode(status, new { erro = mensagem, status });

    private void ProtegerCache()
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers["Referrer-Policy"] = "no-referrer";
    }

    [HttpGet("{token}")]
    public async Task<ActionResult> Obter(string token, CancellationToken ct)
    {
        ProtegerCache();
        var dto = await servico.ObterAsync(token, ct);
        return dto is null ? Erro(404, "Formulário não encontrado.") : Ok(dto);
    }

    [HttpPost("{token}/enviar")]
    [RequestSizeLimit(131072)]
    public async Task<ActionResult> Enviar(string token, [FromBody] EnvioFormularioExternoEntradaDto? corpo, CancellationToken ct)
    {
        ProtegerCache();
        if (corpo is null) return Erro(400, "Corpo da requisição inválido.");
        var r = await servico.EnviarAsync(token, corpo, ObterIp(), ct);
        switch (r.Resultado)
        {
            case ResultadoEnvioFormularioExterno.Ok:
                return Ok(r.Resposta);
            case ResultadoEnvioFormularioExterno.NaoEncontrado:
                return Erro(404, "Formulário não encontrado.");
            case ResultadoEnvioFormularioExterno.LimiteExcedido:
                Response.Headers["Retry-After"] = "600";
                return Erro(429, "Muitos envios em pouco tempo. Tente novamente em alguns minutos.");
            default:
                var erros = r.Erros ?? [];
                return StatusCode(422, new { erro = erros.FirstOrDefault()?.Mensagem ?? "Confira os campos.", erros, status = 422 });
        }
    }

    /// <summary>IP do visitante: primeiro valor de X-Forwarded-For (proxy do servidor) ou o endereço da conexão.</summary>
    private string ObterIp()
    {
        var xff = Request.Headers["X-Forwarded-For"].ToString().Split(',', StringSplitOptions.TrimEntries).FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(xff)) return xff.Length > 45 ? xff[..45] : xff;
        return HttpContext.Connection.RemoteIpAddress?.ToString() ?? "desconhecido";
    }
}

