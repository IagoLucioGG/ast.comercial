using AST.Comercial.Application.Clientes;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

/// <summary>
/// Consulta de CNPJ para pré-preencher o cadastro de cliente. Exige usuário autenticado e Ver em Clientes (MapaPermissaoRotas).
/// </summary>
[ApiController]
[Route("api/cnpj")]
public class CnpjController(ICnpjConsulta consulta) : ControllerBase
{
    [HttpGet("{cnpj}")]
    public async Task<ActionResult<DadosCnpjDto>> Consultar(string cnpj, CancellationToken ct)
    {
        if (!CnpjUtil.EhValido(cnpj))
            return BadRequest(new { erro = "CNPJ inválido. Informe 14 dígitos com os dígitos verificadores corretos.", status = 400 });

        try
        {
            var dados = await consulta.ConsultarAsync(CnpjUtil.SomenteDigitos(cnpj), ct);
            return dados is null
                ? NotFound(new { erro = "CNPJ não encontrado na base da Receita.", status = 404 })
                : Ok(dados);
        }
        catch (ConsultaCnpjIndisponivelException)
        {
            return StatusCode(StatusCodes.Status502BadGateway,
                new { erro = "Não foi possível consultar o CNPJ agora. Preencha os dados manualmente ou tente de novo em instantes.", status = 502 });
        }
    }
}
