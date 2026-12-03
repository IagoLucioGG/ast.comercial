using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AST.Comercial.Infrastructure.Integracoes;

/// <summary>
/// Implementação que verifica fluxos de saída com EventoGatilho correspondente
/// e executa o ExecutorFluxoSaida para cada um.
/// </summary>
public class IntegracaoEventoPublicador(AppDbContext db, ExecutorFluxoSaida executor, ILogger<IntegracaoEventoPublicador> logger) : IIntegracaoEventoPublicador
{
    public async Task PublicarEventoSaidaAsync(string eventoGatilho, EntidadeAlvo entidade, long registroId, long empresaId, CancellationToken ct = default)
    {
        var fluxos = await db.FluxosIntegracao
            .Include(f => f.Integracao)
            .Where(f => f.Ativo
                && f.Direcao == DirecaoFluxo.Saida
                && f.EventoGatilho == eventoGatilho
                && f.EntidadeAlvo == entidade
                && f.EmpresaId == empresaId
                && f.Integracao.Ativo
                && f.Integracao.Status == StatusIntegracao.Ligado)
            .ToListAsync(ct);

        if (fluxos.Count == 0) return;

        var carregado = await CarregarDadosRegistroAsync(entidade, registroId, ct);
        if (carregado is null) return;

        foreach (var fluxo in fluxos)
        {
            try
            {
                await executor.ExecutarAsync(fluxo, carregado.Dados, carregado.Itens, ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Erro ao executar fluxo de saída {FluxoId} para evento {Evento}", fluxo.Id, eventoGatilho);
                db.LogsIntegracao.Add(new LogIntegracao
                {
                    EmpresaId = empresaId,
                    IntegracaoId = fluxo.IntegracaoId,
                    FluxoIntegracaoId = fluxo.Id,
                    Direcao = DirecaoFluxo.Saida,
                    Sucesso = false,
                    Erro = ex.Message,
                    RegistroId = registroId,
                    EntidadeAlvo = entidade
                });
                await db.SaveChangesAsync(ct);
            }
        }
    }

    /// <summary>Dados do registro e, para negócios, a lista de itens (produtos) para mapeamentos "itens[*]".</summary>
    private sealed record DadosCarregados(Dictionary<string, object?> Dados, List<Dictionary<string, object?>>? Itens = null);

    private async Task<DadosCarregados?> CarregarDadosRegistroAsync(EntidadeAlvo entidade, long registroId, CancellationToken ct)
    {
        return entidade switch
        {
            EntidadeAlvo.Cliente => await CarregarClienteAsync(registroId, ct),
            EntidadeAlvo.Negocio => await CarregarNegocioAsync(registroId, ct),
            EntidadeAlvo.Produto => await CarregarProdutoAsync(registroId, ct),
            _ => null
        };
    }

    private async Task<DadosCarregados?> CarregarClienteAsync(long id, CancellationToken ct)
    {
        var cliente = await db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cliente is null) return null;
        return new DadosCarregados(PayloadNegocio.DadosDoCliente(cliente, await CarregarCamposAsync(EntidadeAlvo.Cliente, id, ct)));
    }

    /// <summary>
    /// Negócio completo para o ERP: cliente (com dados fiscais e endereço), contato, responsável, moeda,
    /// itens e campos personalizados. As consultas usam IgnoreQueryFilters só onde o registro pode estar inativo
    /// (sempre restritas à empresa do negócio).
    /// </summary>
    private async Task<DadosCarregados?> CarregarNegocioAsync(long id, CancellationToken ct)
    {
        var negocio = await db.Negocios.AsNoTracking().FirstOrDefaultAsync(n => n.Id == id, ct);
        if (negocio is null) return null;
        var empresa = negocio.EmpresaId;

        var cliente = await db.Clientes.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == negocio.ClienteId && c.EmpresaId == empresa, ct);
        if (cliente is null) return null;

        var contato = negocio.PessoaContatoId is null ? null
            : await db.PessoasContato.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(c => c.Id == negocio.PessoaContatoId && c.EmpresaId == empresa, ct);
        var responsavel = negocio.ResponsavelId is null ? null
            : await db.Usuarios.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(u => u.Id == negocio.ResponsavelId && u.EmpresaId == empresa, ct);
        var moeda = negocio.MoedaId is null ? null
            : await db.Moedas.IgnoreQueryFilters().AsNoTracking()
                .FirstOrDefaultAsync(m => m.Id == negocio.MoedaId && (m.EmpresaId == 0 || m.EmpresaId == empresa), ct);

        var funil = await db.Funis.IgnoreQueryFilters().AsNoTracking().Where(f => f.Id == negocio.FunilId && f.EmpresaId == empresa).Select(f => f.Nome).FirstOrDefaultAsync(ct);
        var etapa = await db.EtapasFunil.IgnoreQueryFilters().AsNoTracking().Where(e => e.Id == negocio.EtapaId && e.EmpresaId == empresa).Select(e => e.Nome).FirstOrDefaultAsync(ct);
        var status = negocio.StatusId is null ? null
            : await db.StatusNegocios.IgnoreQueryFilters().AsNoTracking().Where(s => s.Id == negocio.StatusId && s.EmpresaId == empresa).Select(s => s.Nome).FirstOrDefaultAsync(ct);

        var itens = await db.ItensNegocio.AsNoTracking().Include(i => i.Produto).Where(i => i.NegocioId == id).ToListAsync(ct);

        var (dados, itensDados) = PayloadNegocio.Montar(new EntradaPayloadNegocio(
            negocio, cliente, contato, responsavel, moeda, funil, etapa, status, itens,
            await CarregarCamposAsync(EntidadeAlvo.Negocio, id, ct),
            await CarregarCamposAsync(EntidadeAlvo.Cliente, cliente.Id, ct),
            contato is null ? new Dictionary<string, object?>() : await CarregarCamposAsync(EntidadeAlvo.PessoaContato, contato.Id, ct)));
        return new DadosCarregados(dados, itensDados);
    }

    /// <summary>Valores dos campos personalizados do registro, por chave do campo (ex.: Cliente_3fe1...).</summary>
    private async Task<Dictionary<string, object?>> CarregarCamposAsync(EntidadeAlvo entidade, long registroId, CancellationToken ct)
    {
        var valores = await db.ValoresCampo.AsNoTracking().Include(v => v.Campo)
            .Where(v => v.EntidadeAlvo == entidade && v.RegistroId == registroId).ToListAsync(ct);
        var resultado = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var v in valores) resultado[v.Campo.Chave] = PayloadNegocio.ValorDoCampo(v, v.Campo.Tipo);
        return resultado;
    }

    private async Task<DadosCarregados?> CarregarProdutoAsync(long id, CancellationToken ct)
    {
        var produto = await db.Produtos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id, ct);
        if (produto is null) return null;

        return new DadosCarregados(new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["Id"] = produto.Id,
            ["Nome"] = produto.Nome,
            ["Codigo"] = produto.Codigo,
            ["Preco"] = produto.Preco,
            ["ChaveExterna"] = produto.ChaveExterna
        });
    }
}
