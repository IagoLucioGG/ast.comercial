using AST.Comercial.Application.Ast;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

/// <summary>
/// Ast, o copiloto de IA. Status, briefing e perguntas servem a qualquer usuário autenticado
/// (os dados consultados passam pelos filtros de visibilidade dele). A configuração é só do Administrador.
/// </summary>
[ApiController]
[Route("api/ast")]
public class AstController(AppDbContext db, IAssistenteAst ast, IBriefingServico briefing) : ControllerBase
{
    [HttpGet("status")]
    public async Task<ActionResult<StatusAstDto>> Status(CancellationToken ct) => Ok(await ast.StatusAsync(ct));

    /// <summary>Briefing do dia calculado sobre os dados (não usa o modelo). escopo: meus | equipe | todos.</summary>
    [HttpGet("briefing")]
    public async Task<ActionResult<BriefingDto>> Briefing([FromQuery] string? escopo, CancellationToken ct)
        => Ok(await briefing.ObterAsync(escopo, ct));

    [HttpPost("perguntar")]
    public async Task<ActionResult<RespostaAstDto>> Perguntar([FromBody] PerguntaAstDto corpo, CancellationToken ct)
    {
        try { return Ok(await ast.PerguntarAsync(corpo, ct)); }
        catch (FalhaLlmException ex) { return Erro(502, ex.Message); }
    }

    [HttpGet("configuracao")]
    public async Task<ActionResult<ConfiguracaoIaDto>> ObterConfiguracao(CancellationToken ct)
    {
        if (!Administrador) return SemPermissao();
        return Ok(await ast.ObterConfiguracaoAsync(ct));
    }

    [HttpPut("configuracao")]
    public async Task<ActionResult<ConfiguracaoIaDto>> SalvarConfiguracao([FromBody] SalvarConfiguracaoIaDto corpo, CancellationToken ct)
    {
        if (!Administrador) return SemPermissao();
        return Ok(await ast.SalvarConfiguracaoAsync(corpo, ct));
    }

    [HttpPost("configuracao/testar")]
    public async Task<ActionResult> Testar(CancellationToken ct)
    {
        if (!Administrador) return SemPermissao();
        try { return Ok(new { resposta = await ast.TestarAsync(ct) }); }
        catch (FalhaLlmException ex) { return Erro(502, ex.Message); }
    }

    private bool Administrador => db.PerfilAtual == PerfilUsuario.Administrador;

    private ObjectResult SemPermissao() => Erro(403, "Somente o administrador configura o Ast.");

    private ObjectResult Erro(int status, string mensagem) => StatusCode(status, new { erro = mensagem, status });
}
