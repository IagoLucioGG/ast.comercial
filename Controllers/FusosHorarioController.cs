using AST.Comercial.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace AST.Comercial.Controllers;

/// <summary>Lista de fusos da tela de Configurações da empresa (Brasil e principais do mundo), com a hora atual de cada um.</summary>
[ApiController]
[Route("api/fusos-horario")]
public class FusosHorarioController(IFusoHorarioServico servico) : ControllerBase
{
    [HttpGet]
    public ActionResult<IReadOnlyList<FusoOpcaoDto>> Listar() => Ok(servico.Opcoes());
}
