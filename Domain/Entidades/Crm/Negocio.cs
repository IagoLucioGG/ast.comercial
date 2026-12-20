namespace AST.Comercial.Domain.Entidades;

public class Negocio : EntidadeBase
{
    public string Titulo { get; set; } = string.Empty;
    public decimal? Valor { get; set; }
    public DateTime? FechadoEm { get; set; }
    public DateTime? PrevisaoFechamento { get; set; }

    public long ClienteId { get; set; }
    public Cliente Cliente { get; set; } = null!;

    public long? PessoaContatoId { get; set; }
    public PessoaContato? PessoaContato { get; set; }

    public long FunilId { get; set; }
    public Funil Funil { get; set; } = null!;

    public long EtapaId { get; set; }
    public EtapaFunil Etapa { get; set; } = null!;

    /// <summary>
    /// Quando o negócio entrou na etapa atual (UTC). O AppDbContext preenche ao criar e a cada mudança de etapa
    /// (tela, OData, automação, remanejamento); o prazo da etapa (DiasParaExpirar) conta a partir daqui.
    /// </summary>
    public DateTime EtapaDesde { get; set; }

    /// <summary>Quando o aviso "Vencido" (prazo da etapa) saiu para a entrada atual na etapa. Vale se for posterior a <see cref="EtapaDesde"/>.</summary>
    public DateTime? PrazoEtapaNotificadoEm { get; set; }

    public long? StatusId { get; set; }
    public StatusNegocio? Status { get; set; }

    public long? MotivoPerdaId { get; set; }
    public MotivoPerda? MotivoPerda { get; set; }

    public long? MoedaId { get; set; }

    /// <summary>Usuário responsável pelo negócio (preenchido com o usuário do token ao criar, se não informado).</summary>
    public long? ResponsavelId { get; set; }
    public Usuario? Responsavel { get; set; }

    /// <summary>
    /// Situação na regra de aprovação (fluxo de aprovação de negócio). Nulo = não passou por aprovação.
    /// Só o fluxo muda (solicitar, aprovar, rejeitar); mudar valor, cliente, responsável, funil, moeda ou itens reabre.
    /// </summary>
    public StatusAprovacaoProposta? StatusAprovacao { get; set; }

    public ICollection<Atividade> Atividades { get; set; } = [];
    public ICollection<Proposta> Propostas { get; set; } = [];
    public ICollection<ValorCampo> OutrasPropriedades { get; set; } = [];
    public ICollection<ItemNegocio> Itens { get; set; } = [];
    public ICollection<RespostaChecklistNegocio> RespostasChecklist { get; set; } = [];

    /// <summary>Colaboradores (fora do OData; gerenciados em api/negocios/{id}/colaboradores).</summary>
    public ICollection<ColaboradorNegocio> Colaboradores { get; set; } = [];
}
