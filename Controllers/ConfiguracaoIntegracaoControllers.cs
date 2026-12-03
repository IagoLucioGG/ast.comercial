using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.AspNetCore.OData.Query;
using Microsoft.AspNetCore.OData.Routing.Controllers;

namespace AST.Comercial.Controllers;

// Configuração das integrações (fluxos, mapeamentos e etapas) como entity sets próprios.
// As rotas antigas Integracoes@Fluxos/@Mapeamentos/@Etapas continuam para leitura, mas o corpo
// do POST/PATCH nelas é lido como Integracao (caminho OData), e o Delta chegava vazio.

public class FluxosIntegracaoController(IIntegracaoServico servico) : ODataController
{
    [EnableQuery]
    public IQueryable<FluxoIntegracao> Get() => servico.ObterFluxos();

    public async Task<ActionResult> Post([FromBody] Delta<FluxoIntegracao> delta, CancellationToken ct)
        => Created(await servico.CriarFluxoAsync(delta, ct));

    public async Task<ActionResult> Patch(long key, [FromBody] Delta<FluxoIntegracao> delta, CancellationToken ct)
    {
        var resultado = await servico.AtualizarFluxoAsync(key, delta, ct);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    public async Task<ActionResult> Delete(long key, CancellationToken ct)
        => await servico.RemoverFluxoAsync(key, ct) ? NoContent() : NotFound();
}

public class MapeamentosIntegracaoController(IIntegracaoServico servico) : ODataController
{
    [EnableQuery]
    public IQueryable<MapeamentoCampoIntegracao> Get() => servico.ObterMapeamentos();

    public async Task<ActionResult> Post([FromBody] Delta<MapeamentoCampoIntegracao> delta, CancellationToken ct)
        => Created(await servico.CriarMapeamentoAsync(delta, ct));

    public async Task<ActionResult> Patch(long key, [FromBody] Delta<MapeamentoCampoIntegracao> delta, CancellationToken ct)
    {
        var resultado = await servico.AtualizarMapeamentoAsync(key, delta, ct);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    public async Task<ActionResult> Delete(long key, CancellationToken ct)
        => await servico.RemoverMapeamentoAsync(key, ct) ? NoContent() : NotFound();
}

public class EtapasFluxoIntegracaoController(IIntegracaoServico servico) : ODataController
{
    [EnableQuery]
    public IQueryable<EtapaFluxoIntegracao> Get() => servico.ObterEtapas();

    public async Task<ActionResult> Post([FromBody] Delta<EtapaFluxoIntegracao> delta, CancellationToken ct)
        => Created(await servico.CriarEtapaAsync(delta, ct));

    public async Task<ActionResult> Patch(long key, [FromBody] Delta<EtapaFluxoIntegracao> delta, CancellationToken ct)
    {
        var resultado = await servico.AtualizarEtapaAsync(key, delta, ct);
        return resultado is null ? NotFound() : Ok(resultado);
    }

    public async Task<ActionResult> Delete(long key, CancellationToken ct)
        => await servico.RemoverEtapaAsync(key, ct) ? NoContent() : NotFound();
}
