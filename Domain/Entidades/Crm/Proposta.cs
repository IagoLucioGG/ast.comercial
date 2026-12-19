namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Proposta/Cotação (equivalente ao Quote da Ploomes).
/// Pode ser um template (IsTemplate=true) ou uma proposta real vinculada a um negócio.
/// </summary>
public class Proposta : EntidadeBase
{
    public string? Titulo { get; set; }
    public string? Descricao { get; set; }
    public string? Observacoes { get; set; }

    /// <summary>Proposta comercial ou documento (ex.: contrato). Cada tipo tem a sua sequência de números.</summary>
    public TipoProposta Tipo { get; set; } = TipoProposta.Proposta;

    /// <summary>Prefixo do código gravado na criação (PRO, DOC...): mudar o prefixo da empresa não muda o de quem já existe.</summary>
    public string? Prefixo { get; set; }

    /// <summary>Número sequencial por empresa e tipo, gerado pelo servidor; as revisões compartilham o número.</summary>
    public int? Numero { get; set; }
    public int? Revisao { get; set; }
    public bool UltimaRevisao { get; set; } = true;
    public long? UltimaRevisaoId { get; set; }
    public bool IsTemplate { get; set; }
    public DateTime Data { get; set; } = DateTime.UtcNow;
    public DateTime? DataExpiracao { get; set; }

    // Valores
    public decimal? Valor { get; set; }
    public decimal? Desconto { get; set; }
    public decimal? CustoFrete { get; set; }
    public string? ModalFrete { get; set; }
    public int? NumeroParcelas { get; set; }
    public string? PrazoEntrega { get; set; }
    public string? FormaPagamento { get; set; }
    public long? MoedaId { get; set; }

    // Aprovação
    public StatusAprovacaoProposta? StatusAprovacao { get; set; }
    public long? AprovadorId { get; set; }

    // Documento gerado
    public string? CodigoFonteHeader { get; set; }
    public int? AlturaHeader { get; set; }
    public string? CodigoFonteFooter { get; set; }
    public int? AlturaFooter { get; set; }
    public string? CodigoFonteBody { get; set; }
    public string? CodigoFontePreview { get; set; }
    public string? CodigoFonteCapa { get; set; }
    /// <summary>
    /// Quando o documento foi gerado do modelo (Gerar documento ou Compartilhar). Com valor, <see cref="CodigoFontePreview"/>
    /// guarda a página pronta (cabeçalho, seções, rodapé e margens) que o cliente vê no link.
    /// </summary>
    public DateTime? DocumentoGeradoEm { get; set; }
    /// <summary>Quantas vezes o cliente abriu o link (aberturas repetidas em 30 min contam uma vez).</summary>
    public int AberturasExternas { get; set; }

    /// <summary>Assinatura desenhada no aceite (imagem PNG em data URL).</summary>
    public string? AssinaturaAceite { get; set; }
    /// <summary>SHA-256 do documento que o cliente viu ao aceitar (prova do conteúdo aceito).</summary>
    public string? AceiteDocumentoHash { get; set; }
    /// <summary>Navegador de quem aceitou ou recusou.</summary>
    public string? AceiteNavegador { get; set; }

    /// <summary>Quando o aviso "vence em breve" foi disparado (nulo = ainda não; volta a nulo se a validade mudar).</summary>
    public DateTime? AvisoVencimentoEm { get; set; }
    /// <summary>Quando o evento "Proposta expirada" foi disparado.</summary>
    public DateTime? ExpiracaoNotificadaEm { get; set; }
    public bool TemCapa { get; set; }
    public bool TemPaginacao { get; set; }
    public int? MargemSuperior { get; set; }
    public int? MargemInferior { get; set; }
    public int? MargemLateral { get; set; }
    public string? NomeArquivo { get; set; }
    public string? UrlDocumento { get; set; }

    // Compartilhamento
    public string? Chave { get; set; }
    public bool Compartilhada { get; set; }
    public DateTime? DataCompartilhamento { get; set; }
    public bool AceitaExternamente { get; set; }
    public bool NotificacoesExternas { get; set; }
    public DateTime? UltimaAberturaExterna { get; set; }

    // Resposta pública (aceite/recusa pelo link compartilhado)
    public StatusRespostaProposta StatusResposta { get; set; } = StatusRespostaProposta.Aguardando;
    public DateTime? RespondidaEm { get; set; }
    public string? RespondidaIp { get; set; }
    public string? RespondidaPorNome { get; set; }
    public string? RespondidaPorEmail { get; set; }
    public string? MotivoRecusa { get; set; }

    // Relacionamentos
    public long? ClienteId { get; set; }
    public Cliente? Cliente { get; set; }

    public long? NegocioId { get; set; }
    public Negocio? Negocio { get; set; }

    /// <summary>Destinatário: contato do cliente que recebe a proposta.</summary>
    public long? PessoaContatoId { get; set; }
    public PessoaContato? PessoaContato { get; set; }

    /// <summary>Modelo de documento usado para gerar a proposta.</summary>
    public long? ModeloDocumentoId { get; set; }
    public ModeloDocumento? ModeloDocumento { get; set; }

    public long? ResponsavelId { get; set; }
    public long? TemplateId { get; set; }
    public long? CriadorId { get; set; }
    public long? AtualizadorId { get; set; }

    public ICollection<ItemProposta> Produtos { get; set; } = [];
    public ICollection<SecaoProposta> Secoes { get; set; } = [];
    public ICollection<ParcelaProposta> Parcelas { get; set; } = [];
    public ICollection<ValorCampo> OutrasPropriedades { get; set; } = [];
}

public enum TipoProposta
{
    Proposta = 0,
    /// <summary>Documento gerado por modelo (contrato, termo...): produtos e parcelas são opcionais.</summary>
    Documento = 1
}

/// <summary>Código exibido: PRO-252-1 (prefixo, número, revisão).</summary>
public static class CodigoProposta
{
    public static string PrefixoPadrao(TipoProposta tipo) => tipo == TipoProposta.Documento ? "DOC" : "PRO";

    public static string De(Proposta p) => Montar(p.Prefixo, p.Tipo, p.Numero ?? (int)p.Id, p.Revisao);

    public static string Montar(string? prefixo, TipoProposta tipo, long numero, int? revisao)
        => $"{(string.IsNullOrWhiteSpace(prefixo) ? PrefixoPadrao(tipo) : prefixo)}-{numero}-{revisao ?? 1}";
}

/// <summary>Sequência de números de proposta/documento por empresa e tipo, com o prefixo atual.</summary>
public class NumeracaoProposta : EntidadeBase
{
    public TipoProposta Tipo { get; set; }
    public string Prefixo { get; set; } = "PRO";
    /// <summary>Último número entregue (o próximo é este + 1).</summary>
    public int UltimoNumero { get; set; }
}

public enum StatusRespostaProposta
{
    Aguardando = 0,
    Aceita = 1,
    Recusada = 2
}

public enum StatusAprovacaoProposta
{
    Pendente = 0,
    Aprovada = 1,
    Rejeitada = 2,
    EmRevisao = 3
}
