using AST.Comercial.Application.Servicos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

public sealed record PoliticaSuporteEntradaDto(string? Politica);

/// <summary>
/// Acesso do suporte da plataforma à conta.
/// Administrador da empresa: GET|POST api/suporte/liberacoes, POST api/suporte/liberacoes/{id}/revogar, GET api/suporte/eventos, GET|PUT api/suporte/politica.
/// Plataforma (anônimo, protegido pela chave do servidor): POST api/suporte/entrar.
/// </summary>
[ApiController]
[Route("api/suporte")]
public class SuporteController(SuporteServico servico) : ControllerBase
{
    private ObjectResult Erro(int status, string mensagem) => StatusCode(status, new { erro = mensagem, status });

    [HttpGet("liberacoes")]
    public async Task<ActionResult> Listar(CancellationToken ct) => Ok(await servico.ListarAsync(ct));

    [HttpPost("liberacoes")]
    public async Task<ActionResult> Liberar([FromBody] LiberarSuporteEntradaDto? corpo, CancellationToken ct)
        => corpo is null ? Erro(400, "Corpo da requisição inválido.") : Ok(await servico.LiberarAsync(corpo, ct));

    [HttpPost("liberacoes/{id:long}/revogar")]
    public async Task<ActionResult> Revogar(long id, CancellationToken ct)
    {
        var r = await servico.RevogarAsync(id, ct);
        return r is null ? Erro(404, "Liberação não encontrada.") : Ok(r);
    }

    [HttpGet("eventos")]
    public async Task<ActionResult> Eventos([FromQuery] long? liberacaoId, [FromQuery] int top = 100, CancellationToken ct = default)
        => Ok(await servico.EventosAsync(liberacaoId, top, ct));

    [HttpGet("politica")]
    public async Task<ActionResult> Politica(CancellationToken ct) => Ok(new { politica = await servico.ObterPoliticaAsync(ct) });

    [HttpPut("politica")]
    public async Task<ActionResult> SalvarPolitica([FromBody] PoliticaSuporteEntradaDto? corpo, CancellationToken ct)
        => Ok(new { politica = await servico.SalvarPoliticaAsync(corpo?.Politica, ct) });

    /// <summary>Entrada do suporte da plataforma. Sem a chave da plataforma configurada no servidor, a rota não existe.</summary>
    [AllowAnonymous]
    [HttpPost("entrar")]
    public async Task<ActionResult> Entrar([FromBody] EntradaSuporteDto? corpo, CancellationToken ct)
    {
        if (!servico.EntradaHabilitada) return Erro(404, "Rota não encontrada.");
        Response.Headers.CacheControl = "no-store";
        if (corpo is null) return Erro(400, "Corpo da requisição inválido.");
        var sessao = await servico.EntrarAsync(corpo, ct);
        if (sessao is null)
        {
            await Task.Delay(Random.Shared.Next(200, 500), ct);
            return Erro(401, "Credenciais inválidas.");
        }
        return Ok(sessao);
    }
}
