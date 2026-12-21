namespace AST.Comercial.Application.Dtos;

/// <summary>Resposta de POST odata/Propostas({id})/Compartilhar.</summary>
public record CompartilhamentoPropostaDto(string Chave, string Url);

/// <summary>Visão pública (anônima) de uma proposta compartilhada. Nunca inclui ids internos.</summary>
public class PropostaPublicaDto
{
    public int? Numero { get; set; }
    /// <summary>Código exibido ao cliente (PRO-252-1).</summary>
    public string? Codigo { get; set; }
    /// <summary>Proposta ou Documento.</summary>
    public string Tipo { get; set; } = "Proposta";
    public string? Titulo { get; set; }
    public string? EmpresaNome { get; set; }
    /// <summary>Logo da empresa (só http/https; o front confere de novo).</summary>
    public string? EmpresaLogoUrl { get; set; }
    /// <summary>Quem atende o cliente: responsável da proposta (ou quem a criou).</summary>
    public string? ResponsavelNome { get; set; }
    public string? ResponsavelEmail { get; set; }
    public string? ClienteNome { get; set; }
    public decimal? Valor { get; set; }
    public string? Moeda { get; set; }
    public DateTime? ValidadeAte { get; set; }
    public string Status { get; set; } = "Aguardando";
    public List<ItemPropostaPublicoDto> Itens { get; set; } = [];
    public List<ParcelaPropostaPublicaDto> Parcelas { get; set; } = [];
    public string? DocumentoHtml { get; set; }
    public bool PodeResponder { get; set; }
    /// <summary>Preenchido quando este link é de uma revisão antiga: código da revisão que a substituiu.</summary>
    public string? SubstituidaPor { get; set; }
    /// <summary>O prazo (validade) terminou sem resposta: o cliente vê, mas não responde.</summary>
    public bool Vencida { get; set; }
    /// <summary>Depois do aceite: quem aceitou, quando e a assinatura.</summary>
    public string? AceitaPor { get; set; }
    public DateTime? AceitaEm { get; set; }
    public string? Assinatura { get; set; }
}

public class ItemPropostaPublicoDto
{
    public string? Descricao { get; set; }
    public double? Quantidade { get; set; }
    public decimal? PrecoUnitario { get; set; }
    public double? Desconto { get; set; }
    public decimal? Total { get; set; }
    /// <summary>Kit: partes escolhidas ("2× Monitor"); vazio nos outros itens.</summary>
    public List<string> Partes { get; set; } = [];
}

public class ParcelaPropostaPublicaDto
{
    public int Numero { get; set; }
    public DateTime? Vencimento { get; set; }
    public decimal? Valor { get; set; }
}

public class AceitePropostaEntradaDto
{
    public string? Nome { get; set; }
    public string? Email { get; set; }
    /// <summary>Assinatura desenhada: data:image/png;base64,...</summary>
    public string? Assinatura { get; set; }
}

public class RecusaPropostaEntradaDto
{
    public string? Motivo { get; set; }
}

public enum ResultadoRespostaPublica
{
    Ok,
    NaoEncontrada,
    JaRespondida,
    NaoAceitaResposta,
    Invalida
}

public record RespostaPublicaResultado(ResultadoRespostaPublica Resultado, string? Status = null, string? Mensagem = null);

/// <summary>Numeração de um tipo de proposta: prefixo e próximo número (Configurações → Propostas e vendas).</summary>
public sealed record NumeracaoPropostaDto(string Tipo, string Prefixo, int ProximoNumero);

/// <summary>Corpo de Duplicar: negócio de destino (opcional; sem ele, fica no mesmo negócio).</summary>
public sealed record DuplicarPropostaRequest(long? NegocioId);
/// <summary>Uma revisão da proposta (aba Revisões). <c>Atual</c> = a revisão que vale.</summary>
public sealed record RevisaoPropostaDto(
    long Id, int Revisao, string Codigo, string? Titulo, decimal? Valor, long? MoedaId, string? StatusAprovacao,
    string StatusResposta, bool Compartilhada, DateTime CriadoEm, string? ResponsavelNome, bool Atual);
/// <summary>Documento da proposta: página HTML, avisos do modelo, modelo usado e quando foi gravado.</summary>
public sealed record DocumentoPropostaDto(string? Html, IReadOnlyList<string> Avisos, long? ModeloId, DateTime? GeradoEm, bool Desatualizado);

/// <summary>Corpo de Gerar/Renderizar documento: modelo (opcional) e, na pré-visualização, se quer o documento salvo.</summary>
public sealed record DocumentoPropostaRequest(long? ModeloId, bool Salvo = false);
/// <summary>PDF gerado: conteúdo e nome sugerido para download.</summary>
public sealed record ArquivoPdf(byte[] Conteudo, string NomeArquivo);
/// <summary>Enviar por e-mail: destinatários, assunto, mensagem e se anexa o PDF. Origem = endereço da tela (para o link).</summary>
public sealed record EnviarEmailPropostaRequest(List<string>? Para, List<string>? Copia, string? Assunto, string? Mensagem, bool AnexarPdf, string? Origem);

/// <summary>Registrar envio por WhatsApp (celular) ou link copiado.</summary>
public sealed record RegistrarEnvioPropostaRequest(string? Canal, string? Destinatario, string? Mensagem, string? Origem);

/// <summary>Reenviar um e-mail que falhou. Origem = endereço da tela (para o link).</summary>
public sealed record ReenviarPropostaRequest(long EnvioId, string? Origem);

/// <summary>Resultado do envio: link com o código do envio e, no WhatsApp, o endereço wa.me pronto.</summary>
public sealed record ResultadoEnvioPropostaDto(long EnvioId, string Link, string Situacao, string? Erro, string? WhatsApp);

public sealed record EnvioPropostaDto(
    long Id, string Canal, string? Destinatarios, string? Copia, string? Assunto, bool ComPdf, string Situacao, string? Erro,
    string? UsuarioNome, DateTime CriadoEm, int Aberturas, DateTime? PrimeiraAberturaEm, DateTime? UltimaAberturaEm);

public sealed record AberturaPropostaDto(DateTime Em, string? Navegador, string? Canal);

/// <summary>Envios da proposta e aberturas do link (total, última e as mais recentes).</summary>
public sealed record EnviosPropostaDto(List<EnvioPropostaDto> Envios, int Aberturas, DateTime? UltimaAbertura, List<AberturaPropostaDto> UltimasAberturas);
