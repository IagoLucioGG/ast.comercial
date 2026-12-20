namespace AST.Comercial.Domain.Entidades;

public class Funil : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;
    public string? Descricao { get; set; }
    public int Ordem { get; set; }

    /// <summary>Se verdadeiro, um negócio não pode voltar para etapa de ordem menor.</summary>
    public bool ProibirRetornoEtapa { get; set; }

    /// <summary>Se verdadeiro, um negócio só avança para a etapa imediatamente seguinte (sem pular).</summary>
    public bool ExigirTodasEtapas { get; set; }

    // Exigências para marcar um negócio deste funil como ganho (úteis quando a venda é integrada a um ERP).
    /// <summary>Exige contato principal definido no negócio.</summary>
    public bool ExigirContatoAoGanhar { get; set; }

    /// <summary>Exige ao menos um produto no negócio.</summary>
    public bool ExigirItensAoGanhar { get; set; }

    /// <summary>Exige CNPJ/CPF válido e endereço completo no cliente.</summary>
    public bool ExigirDadosClienteAoGanhar { get; set; }

    /// <summary>Exige informar o motivo ao perder um negócio deste funil.</summary>
    public bool ExigirMotivoAoPerder { get; set; }

    /// <summary>Só permite ganhar negócios que estão na última etapa do funil.</summary>
    public bool GanharSomenteUltimaEtapa { get; set; }

    /// <summary>Se falso, negócios deste funil não podem ser ganhos (tela, API e automações).</summary>
    public bool PodeGanhar { get; set; } = true;

    /// <summary>Se falso, negócios deste funil não podem ser perdidos (tela, API e automações).</summary>
    public bool PodePerder { get; set; } = true;

    /// <summary>Se falso, não se criam propostas ligadas a negócios deste funil.</summary>
    public bool PodeGerarPropostas { get; set; } = true;

    /// <summary>Se falso, negócios deste funil não podem ser mesclados com outros.</summary>
    public bool PodeMesclarNegocios { get; set; } = true;

    /// <summary>Visualização em quadro (kanban) disponível na tela de negócios. Ao menos uma das duas fica marcada.</summary>
    public bool PermiteKanban { get; set; } = true;

    /// <summary>Visualização em tabela disponível na tela de negócios.</summary>
    public bool PermiteTabela { get; set; } = true;

    // Quem pode ver o funil e os negócios dele. As três listas vazias = todos veem.
    // Fora da lista, a pessoa continua vendo os negócios em que é responsável ou colaboradora.
    // O administrador sempre vê.
    public List<long> UsuariosPermitidos { get; set; } = [];
    public List<long> EquipesPermitidas { get; set; } = [];
    public List<long> PerfisPermitidos { get; set; } = [];

    /// <summary>Para quais funis os negócios deste funil podem ser remanejados.</summary>
    public ModoRemanejamento Remanejamento { get; set; } = ModoRemanejamento.Todos;

    /// <summary>Funis de destino permitidos quando <see cref="Remanejamento"/> é Lista.</summary>
    public List<long> FunisDestino { get; set; } = [];

    /// <summary>Formulário (de Negócio) da aba Dados dos negócios deste funil. Vazio = formulário padrão de Negócio.</summary>
    public long? FormularioId { get; set; }

    /// <summary>Formulário rápido: campos a mais no "Novo negócio" deste funil (além de título, cliente, valor e etapa).</summary>
    public long? FormularioRapidoId { get; set; }

    /// <summary>Restringe quem vê o funil (alguma das listas preenchida)?</summary>
    public bool TemRestricaoDeAcesso() => UsuariosPermitidos.Count + EquipesPermitidas.Count + PerfisPermitidos.Count > 0;

    /// <summary>
    /// Status de andamento (tipo Aberto) que este funil usa, na ordem em que aparecem. Vazio = sem configuração:
    /// o funil aceita todos os status. Os status de Ganho e Perdido valem em qualquer funil e não entram na lista.
    /// </summary>
    public List<long> StatusNegocioIds { get; set; } = [];
    /// <summary>Status de andamento padrão ao criar ou reabrir negócios do funil (um dos de <see cref="StatusNegocioIds"/>).</summary>
    public long? StatusNegocioPadraoId { get; set; }
    public ICollection<EtapaFunil> Etapas { get; set; } = [];
    public ICollection<Negocio> Negocios { get; set; } = [];
    public ICollection<ValorCampo> OutrasPropriedades { get; set; } = [];
}

public enum ModoRemanejamento
{
    /// <summary>Pode ir para qualquer funil.</summary>
    Todos = 0,
    /// <summary>Não pode sair deste funil.</summary>
    Nenhum = 1,
    /// <summary>Só para os funis em <see cref="Funil.FunisDestino"/>.</summary>
    Lista = 2,
}




