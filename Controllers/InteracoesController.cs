using AST.Comercial.Application.Servicos;
using AST.Comercial.Domain.Entidades;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

public record InteracaoRequest(long? TipoInteracaoId, DateTime? DataHora, string? Texto);

/// <summary>
/// Registrar interação à mão na linha do tempo (cliente, contato e negócio).
/// POST   api/{clientes|contatos|negocios}/{id}/interacoes
/// PUT    api/{clientes|contatos|negocios}/{id}/interacoes/{interacaoId}
/// DELETE api/{clientes|contatos|negocios}/{id}/interacoes/{interacaoId}
/// A permissão é a de editar o registro (MapaPermissaoRotas); editar e excluir, só o autor ou administrador (no serviço).
/// </summary>
[ApiController]
[Route("api/{recurso:regex(^(clientes|contatos|negocios)$)}/{registroId:long}/interacoes")]
public class InteracoesController(InteracaoRegistroServico servico) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<InteracaoDto>> Criar(string recurso, long registroId, [FromBody] InteracaoRequest corpo, CancellationToken ct)
        => Created(string.Empty, await servico.CriarAsync(Entidade(recurso), registroId, corpo.TipoInteracaoId, corpo.DataHora, corpo.Texto, ct));

    [HttpPut("{interacaoId:long}")]
    public async Task<ActionResult<InteracaoDto>> Editar(string recurso, long registroId, long interacaoId, [FromBody] InteracaoRequest corpo, CancellationToken ct)
        => Ok(await servico.EditarAsync(Entidade(recurso), registroId, interacaoId, corpo.TipoInteracaoId, corpo.DataHora, corpo.Texto, ct));

    [HttpDelete("{interacaoId:long}")]
    public async Task<IActionResult> Excluir(string recurso, long registroId, long interacaoId, CancellationToken ct)
    {
        await servico.ExcluirAsync(Entidade(recurso), registroId, interacaoId, ct);
        return NoContent();
    }

    private static EntidadeAlvo Entidade(string recurso) => recurso.ToLowerInvariant() switch
    {
        "clientes" => EntidadeAlvo.Cliente,
        "contatos" => EntidadeAlvo.PessoaContato,
        _ => EntidadeAlvo.Negocio,
    };
}
