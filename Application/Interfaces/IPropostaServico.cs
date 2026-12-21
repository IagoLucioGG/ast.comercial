using AST.Comercial.Application.Dtos;
using AST.Comercial.Domain.Entidades;
using Microsoft.AspNetCore.OData.Deltas;

namespace AST.Comercial.Application.Interfaces;

public interface IPropostaServico
{
    IQueryable<Proposta> ObterTodos();
    Task<Proposta?> ObterPorIdAsync(long id, CancellationToken ct = default);
    Task<Proposta> CriarAsync(Delta<Proposta> delta, CancellationToken ct = default);
    Task<Proposta?> AtualizarAsync(long id, Delta<Proposta> delta, CancellationToken ct = default);
    Task<bool> RemoverAsync(long id, CancellationToken ct = default);
    Task AprovarAsync(long id, string? comentario, CancellationToken ct = default);
    Task RejeitarAsync(long id, string? comentario, CancellationToken ct = default);
    Task<SolicitacaoAprovacaoDto> SolicitarAprovacaoAsync(long id, string? observacao, CancellationToken ct = default);
    Task<CompartilhamentoPropostaDto?> CompartilharAsync(long id, CancellationToken ct = default);
    Task<Proposta?> RecalcularAsync(long id, CancellationToken ct = default);
    /// <summary>Visão pública; registra a abertura (com o código do envio, se veio de um envio).</summary>
    Task<PropostaPublicaDto?> ObterPublicaAsync(string chave, string? tokenEnvio = null, string? navegador = null, string? ip = null, CancellationToken ct = default);
    Task<ResultadoEnvioPropostaDto?> EnviarEmailAsync(long id, EnviarEmailPropostaRequest requisicao, CancellationToken ct = default);
    Task<ResultadoEnvioPropostaDto?> RegistrarEnvioAsync(long id, RegistrarEnvioPropostaRequest requisicao, CancellationToken ct = default);
    Task<EnviosPropostaDto?> ListarEnviosAsync(long id, CancellationToken ct = default);
    /// <summary>PDF de teste da proposta com o modelo escolhido (não grava).</summary>
    Task<ArquivoPdf?> PdfComModeloAsync(long id, long modeloId, CancellationToken ct = default);
    /// <summary>Reenvia um e-mail que falhou (novo envio com os mesmos dados).</summary>
    Task<ResultadoEnvioPropostaDto?> ReenviarAsync(long id, long envioId, string? origem, CancellationToken ct = default);
    Task<RespostaPublicaResultado> AceitarPublicaAsync(string chave, string? nome, string? email, string? ip, CancellationToken ct = default);
    Task<RespostaPublicaResultado> RecusarPublicaAsync(string chave, string? motivo, string? ip, CancellationToken ct = default);
    /// <summary>Aceite com assinatura desenhada (PNG) e o navegador de quem aceitou.</summary>
    Task<RespostaPublicaResultado> AceitarPublicaAsync(string chave, string? nome, string? email, string? assinatura, string? ip, string? navegador, CancellationToken ct = default);
    Task<RespostaPublicaResultado> RecusarPublicaAsync(string chave, string? motivo, string? ip, string? navegador, CancellationToken ct = default);

    /// <summary>Cópia com número novo (itens, seções, parcelas, documento e campos), sem aprovação nem resposta.</summary>
    Task<Proposta> DuplicarAsync(long id, long? negocioId, CancellationToken ct = default);
    /// <summary>Pré-visualização com o modelo (ou o documento salvo); null se a proposta não existe.</summary>
    Task<DocumentoPropostaDto?> RenderizarDocumentoAsync(long id, long? modeloId, bool salvo, CancellationToken ct = default);
    /// <summary>Gera o documento com o modelo e grava na proposta.</summary>
    Task<DocumentoPropostaDto?> GerarDocumentoAsync(long id, long? modeloId, CancellationToken ct = default);
    /// <summary>PDF do documento (salvo ou, sem ele, gerado com o modelo); null se a proposta não existe.</summary>
    Task<ArquivoPdf?> PdfAsync(long id, CancellationToken ct = default);
    /// <summary>PDF do documento compartilhado, pelo link público.</summary>
    Task<ArquivoPdf?> PdfPublicoAsync(string chave, CancellationToken ct = default);
    /// <summary>PDF atual para assinatura eletrônica (mesmas regras do envio, documento gerado de novo); null se a proposta não existe.</summary>
    Task<ArquivoPdf?> PdfParaAssinaturaAsync(long id, CancellationToken ct = default);
    /// <summary>Aceite/recusa vindos da assinatura eletrônica, pelo mesmo caminho do aceite do link; false se já foi respondida.</summary>
    Task<bool> RegistrarRespostaExternaAsync(long propostaId, bool aceitar, string? nome, string? email, string? motivo, string origem, string? hashDocumento, CancellationToken ct = default);
    /// <summary>Cria a revisão seguinte (mesmo número) a partir da revisão atual.</summary>
    Task<Proposta> RevisarAsync(long id, CancellationToken ct = default);
    /// <summary>Revisões do mesmo número; null se a proposta não existe.</summary>
    Task<List<RevisaoPropostaDto>?> ListarRevisoesAsync(long id, CancellationToken ct = default);
    Task<List<NumeracaoPropostaDto>> ListarNumeracaoAsync(CancellationToken ct = default);
    Task<NumeracaoPropostaDto> DefinirNumeracaoAsync(NumeracaoPropostaDto entrada, CancellationToken ct = default);

    IQueryable<ItemProposta> ObterProdutos();
    Task<ItemProposta> CriarProdutoAsync(Delta<ItemProposta> delta, CancellationToken ct = default);
    Task<ItemProposta?> AtualizarProdutoAsync(long id, Delta<ItemProposta> delta, CancellationToken ct = default);
    Task<bool> RemoverProdutoAsync(long id, CancellationToken ct = default);
    /// <summary>Item que é kit: cria com as partes escolhidas (preço do kit ou soma das partes).</summary>
    Task<ItemProposta> CriarKitAsync(AST.Comercial.Application.Servicos.NovoItemKitProposta dados, CancellationToken ct = default);
    Task<ItemProposta?> DefinirPartesKitAsync(long id, IReadOnlyCollection<long> partes, CancellationToken ct = default);
    Task<List<AST.Comercial.Application.Produtos.ParteItemDto>> ObterPartesKitAsync(long propostaId, CancellationToken ct = default);

    IQueryable<SecaoProposta> ObterSecoes();
    Task<SecaoProposta> CriarSecaoAsync(Delta<SecaoProposta> delta, CancellationToken ct = default);
    Task<SecaoProposta?> AtualizarSecaoAsync(long id, Delta<SecaoProposta> delta, CancellationToken ct = default);
    Task<bool> RemoverSecaoAsync(long id, CancellationToken ct = default);

    IQueryable<ParcelaProposta> ObterParcelas();
    Task<ParcelaProposta> CriarParcelaAsync(Delta<ParcelaProposta> delta, CancellationToken ct = default);
    Task<ParcelaProposta?> AtualizarParcelaAsync(long id, Delta<ParcelaProposta> delta, CancellationToken ct = default);
    Task<bool> RemoverParcelaAsync(long id, CancellationToken ct = default);
}

