using System.Text.Json;
using AST.Comercial.Application;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

public record SalvarValoresCampoRequest(Dictionary<string, JsonElement>? Valores);

/// <summary>Busca de itens de um campo: texto digitado e o que está em edição (a fórmula do filtro de itens enxerga).</summary>
public record BuscarOpcoesCampoRequest(string? Busca, Dictionary<string, JsonElement>? Nativos, Dictionary<string, JsonElement>? Personalizados);

/// <summary>
/// Valores dos campos personalizados de um registro.
/// GET  api/valores-campo/{entidade}/{id}  → { "campoId": valor }
/// PUT  api/valores-campo/{entidade}/{id}  → corpo { "valores": { "campoId": valor } }; valor vazio limpa o campo.
/// POST api/valores-campo/{entidade}/{id}/{campoId}/arquivos        → envia um arquivo (multipart, parte "arquivo") para um campo Anexo.
/// GET  api/valores-campo/{entidade}/{id}/{campoId}/arquivos/{arq}  → baixa o arquivo (attachment, nome original).
/// DELETE api/valores-campo/{entidade}/{id}/{campoId}/arquivos/{arq} → remove o arquivo.
/// POST api/valores-campo/{entidade}/{id}/{campoId}/opcoes          → itens do campo Lista/MultiLista/Referência (com o filtro de itens).
/// </summary>
[ApiController]
[Route("api/valores-campo/{entidade}/{registroId:long}")]
public class ValoresCampoRegistroController(IValorCampoRegistroServico servico, IAnexoCampoServico anexos) : ControllerBase
{
    /// <summary>Teto do corpo do envio (o limite de cada campo é conferido pelo serviço, até 25 MB).</summary>
    private const long TetoEnvioBytes = 26L * 1024 * 1024;

    [HttpPost("{campoId:long}/arquivos")]
    [RequestSizeLimit(TetoEnvioBytes + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = TetoEnvioBytes + 1024 * 1024)]
    public async Task<ActionResult<ArquivoCampoDto>> EnviarArquivo(string entidade, long registroId, long campoId, IFormFile? arquivo, CancellationToken ct)
    {
        var alvo = Entidade(entidade);
        if (arquivo is null || arquivo.Length == 0) throw new RegraNegocioException("Escolha um arquivo para enviar.");
        if (arquivo.Length > TetoEnvioBytes) throw new RegraNegocioException($"O arquivo passa do limite de {Application.Campos.ValidadorArquivo.TamanhoLimiteMb} MB.");
        await using var memoria = new MemoryStream((int)arquivo.Length);
        await using (var origem = arquivo.OpenReadStream()) await origem.CopyToAsync(memoria, ct);
        return Created(string.Empty, await anexos.EnviarAsync(alvo, registroId, campoId, NomeDoArquivo(arquivo), memoria, ct));
    }

    /// <summary>Nome original com acentos: prefere o filename* (UTF-8) do cabeçalho multipart.</summary>
    private static string NomeDoArquivo(IFormFile arquivo)
    {
        try
        {
            var cd = Microsoft.Net.Http.Headers.ContentDispositionHeaderValue.Parse(arquivo.ContentDisposition);
            var nome = cd.FileNameStar.HasValue ? cd.FileNameStar.Value : cd.FileName.Value;
            if (!string.IsNullOrWhiteSpace(nome)) return nome!.Trim('"');
        }
        catch (FormatException) { }
        return arquivo.FileName;
    }

    [HttpGet("{campoId:long}/arquivos/{arquivoId:long}")]
    public async Task<IActionResult> BaixarArquivo(string entidade, long registroId, long campoId, long arquivoId, CancellationToken ct)
    {
        var baixado = await anexos.BaixarAsync(Entidade(entidade), registroId, campoId, arquivoId, ct);
        if (baixado is null) return NotFound(new { erro = "Arquivo não encontrado.", status = 404 });
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        // fileDownloadName faz o Content-Disposition ser attachment, com o nome original (codificado para acentos).
        return File(baixado.Conteudo, baixado.Tipo, baixado.Nome);
    }

    [HttpDelete("{campoId:long}/arquivos/{arquivoId:long}")]
    public async Task<IActionResult> RemoverArquivo(string entidade, long registroId, long campoId, long arquivoId, CancellationToken ct)
        => await anexos.RemoverAsync(Entidade(entidade), registroId, campoId, arquivoId, ct) ? NoContent() : NotFound(new { erro = "Arquivo não encontrado.", status = 404 });

    [HttpPost("{campoId:long}/opcoes")]
    public async Task<ActionResult> Opcoes(string entidade, long registroId, long campoId, [FromBody] BuscarOpcoesCampoRequest? corpo, CancellationToken ct)
    {
        var personalizados = (corpo?.Personalizados ?? [])
            .Where(kv => long.TryParse(kv.Key, out _))
            .ToDictionary(kv => long.Parse(kv.Key), kv => (object?)kv.Value);
        var edicao = new Infrastructure.Formulas.ValoresEmEdicao(corpo?.Nativos?.ToDictionary(kv => kv.Key, kv => (object?)kv.Value), personalizados);
        var itens = await servico.BuscarOpcoesAsync(Entidade(entidade), registroId, campoId, corpo?.Busca, edicao, ct);
        return Ok(itens.Select(i => new { id = i.Id, nome = i.Nome }));
    }

    [HttpGet]
    public async Task<ActionResult> Obter(string entidade, long registroId, CancellationToken ct)
    {
        var alvo = Entidade(entidade);
        return Ok(await servico.ObterAsync(alvo, registroId, ct));
    }

    [HttpPut]
    public async Task<ActionResult> Salvar(string entidade, long registroId, [FromBody] SalvarValoresCampoRequest corpo, CancellationToken ct)
    {
        var alvo = Entidade(entidade);
        var valores = new Dictionary<long, JsonElement>();
        foreach (var (chave, valor) in corpo.Valores ?? [])
        {
            if (!long.TryParse(chave, out var campoId))
                throw new RegraNegocioException($"Identificador de campo inválido: {chave}.");
            valores[campoId] = valor;
        }
        await servico.SalvarAsync(alvo, registroId, valores, ct);
        return NoContent();
    }

    private static EntidadeAlvo Entidade(string nome)
        => Enum.TryParse<EntidadeAlvo>(nome, ignoreCase: true, out var alvo)
            ? alvo
            : throw new RegraNegocioException($"Entidade desconhecida: {nome}.");
}
