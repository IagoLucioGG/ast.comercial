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

    public ICollection<EtapaFunil> Etapas { get; set; } = [];
    public ICollection<Negocio> Negocios { get; set; } = [];
    public ICollection<ValorCampo> OutrasPropriedades { get; set; } = [];
}




