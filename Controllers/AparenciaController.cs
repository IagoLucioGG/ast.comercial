using AST.Comercial.Application;
using AST.Comercial.Application.Servicos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

/// <summary>
/// Aparência da empresa (white label).
/// GET api/aparencia (qualquer usuário: o app se veste com a marca) · PUT api/aparencia (nome e cores, Administrador)
/// POST|DELETE api/aparencia/logo e /favicon (Administrador; multipart, parte "arquivo").
/// </summary>
[ApiController]
[Route("api/aparencia")]
public class AparenciaController(AparenciaServico servico) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> Obter(CancellationToken ct) => Ok(await servico.ObterAsync(ct));

    [HttpPut]
    public async Task<ActionResult> Salvar([FromBody] AparenciaEntradaDto? corpo, CancellationToken ct)
        => corpo is null ? BadRequest(new { erro = "Corpo da requisição inválido.", status = 400 }) : Ok(await servico.SalvarAsync(corpo, ct));

    [HttpPost("logo")]
    [RequestSizeLimit(1024 * 1024)]
    public Task<ActionResult> EnviarLogo(IFormFile? arquivo, CancellationToken ct) => EnviarAsync(false, arquivo, ct);

    [HttpPost("favicon")]
    [RequestSizeLimit(1024 * 1024)]
    public Task<ActionResult> EnviarFavicon(IFormFile? arquivo, CancellationToken ct) => EnviarAsync(true, arquivo, ct);

    [HttpDelete("logo")]
    public async Task<ActionResult> RemoverLogo(CancellationToken ct) => Ok(await servico.RemoverImagemAsync(false, ct));

    [HttpDelete("favicon")]
    public async Task<ActionResult> RemoverFavicon(CancellationToken ct) => Ok(await servico.RemoverImagemAsync(true, ct));

    private async Task<ActionResult> EnviarAsync(bool favicon, IFormFile? arquivo, CancellationToken ct)
    {
        if (arquivo is null || arquivo.Length == 0) throw new RegraNegocioException("Escolha um arquivo para enviar.");
        if (arquivo.Length > 600 * 1024) throw new RegraNegocioException("A imagem é grande demais.");
        await using var memoria = new MemoryStream((int)arquivo.Length);
        await using (var origem = arquivo.OpenReadStream()) await origem.CopyToAsync(memoria, ct);
        return Ok(await servico.EnviarImagemAsync(favicon, memoria.ToArray(), ct));
    }
}

/// <summary>
/// Marca para as páginas públicas. Anônimo: a posse do token da página (proposta ou formulário externo) autoriza,
/// e a resposta só traz nome, cores e endereços das imagens.
/// </summary>
[AllowAnonymous]
[ApiController]
[Route("api/publico/marca")]
public class MarcaPublicaController(AparenciaServico servico) : ControllerBase
{
    private ObjectResult Erro(int status, string mensagem) => StatusCode(status, new { erro = mensagem, status });

    [HttpGet("proposta/{chave}")]
    public async Task<ActionResult> Proposta(string chave, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var marca = await servico.PorPropostaAsync(chave, ct);
        return marca is null ? Erro(404, "Página não encontrada.") : Ok(marca);
    }

    [HttpGet("formulario/{token}")]
    public async Task<ActionResult> Formulario(string token, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var marca = await servico.PorFormularioAsync(token, ct);
        return marca is null ? Erro(404, "Página não encontrada.") : Ok(marca);
    }

    [HttpGet("{marcaToken}/logo")]
    public Task<ActionResult> Logo(string marcaToken, CancellationToken ct) => ImagemAsync(marcaToken, false, ct);

    [HttpGet("{marcaToken}/favicon")]
    public Task<ActionResult> Favicon(string marcaToken, CancellationToken ct) => ImagemAsync(marcaToken, true, ct);

    private async Task<ActionResult> ImagemAsync(string marcaToken, bool favicon, CancellationToken ct)
    {
        var imagem = await servico.AbrirImagemAsync(marcaToken, favicon, ct);
        if (imagem is null) return Erro(404, "Imagem não encontrada.");
        // SVG nunca executa nada: sem script, sem recursos externos, isolado (mesmo aberto direto na barra de endereço).
        Response.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; sandbox";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers.CacheControl = "public, max-age=3600";
        return File(imagem.Conteudo, imagem.Tipo);
    }
}
