using System.Text;
using AST.Comercial.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

/// <summary>Minha conta &gt; "Assinar minha agenda": link pessoal secreto (.ics), que o usuário gera e revoga.</summary>
[Route("api/minha-agenda")]
public class MinhaAgendaController(IAgendaServico servico) : ControllerBase
{
    private static void Proteger(HttpResponse r) => r.Headers.CacheControl = "no-store";

    [HttpGet]
    public async Task<ActionResult> Obter(CancellationToken ct) { Proteger(Response); return Ok(await servico.ObterAsync(ct)); }

    [HttpPost]
    public async Task<ActionResult> Gerar(CancellationToken ct) { Proteger(Response); return Ok(await servico.GerarAsync(ct)); }

    [HttpDelete]
    public async Task<ActionResult> Revogar(CancellationToken ct) { Proteger(Response); return await servico.RevogarAsync(ct) ? NoContent() : NotFound(new { erro = "Você não tem link de agenda.", status = 404 }); }
}

/// <summary>.ics de uma atividade (botão "Adicionar à agenda"). Vale a permissão de ver atividades e o escopo do usuário.</summary>
[Route("api/atividades/{id:long}/ics")]
public class AtividadeIcsController(IAgendaServico servico) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> Baixar(long id, CancellationToken ct)
    {
        var ics = await servico.CalendarioDaAtividadeAsync(id, ct);
        if (ics is null) return NotFound(new { erro = "Atividade não encontrada.", status = 404 });
        return File(Encoding.UTF8.GetBytes(ics), "text/calendar; charset=utf-8", $"atividade-{id}.ics");
    }
}

/// <summary>
/// Feed .ics público. A autorização é a posse do token (256 bits aleatórios); revogado ou desconhecido responde 404.
/// Google Agenda e Outlook assinam a URL e a releem de tempos em tempos.
/// </summary>
[AllowAnonymous]
[Route("api/publico/agenda")]
public class AgendaPublicaController(IAgendaServico servico) : ControllerBase
{
    [HttpGet("{arquivo}")]
    public async Task<ActionResult> Feed(string arquivo, CancellationToken ct)
    {
        var token = arquivo.EndsWith(".ics", StringComparison.OrdinalIgnoreCase) ? arquivo[..^4] : arquivo;
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var ics = await servico.CalendarioPorTokenAsync(token, ct);
        if (ics is null)
        {
            Response.Headers.CacheControl = "no-store";
            return NotFound(new { erro = "Agenda não encontrada.", status = 404 });
        }
        Response.Headers.CacheControl = "private, max-age=300";
        return File(Encoding.UTF8.GetBytes(ics), "text/calendar; charset=utf-8");
    }
}
