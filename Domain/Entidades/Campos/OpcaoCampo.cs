namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Opção disponível para campos do tipo Lista ou MultiLista
/// </summary>
public class OpcaoCampo : EntidadeBase
{
    public string Valor { get; set; } = string.Empty;
    public string Rotulo { get; set; } = string.Empty;
    public int Ordem { get; set; }
    public string? Cor { get; set; }

    /// <summary>
    /// Opção inativada: não pode ser escolhida de novo, mas os valores que já a usam continuam mostrados.
    /// (Excluir uma opção em uso inativa; sem uso, apaga.)
    /// </summary>
    public bool Inativa { get; set; }

    /// <summary>Campo ligado a uma lista de opções: o item da lista de onde esta opção foi copiada.</summary>
    public long? ItemListaOpcoesId { get; set; }

    public long CampoId { get; set; }
    public Campo Campo { get; set; } = null!;
}

/// <summary>Lista de opções reutilizável (Configurações &gt; Campos &gt; Listas de opções), usada por campos Lista e MultiLista.</summary>
public class ListaOpcoes : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;
    public string? Descricao { get; set; }
    public ICollection<ItemListaOpcoes> Itens { get; set; } = [];
}

/// <summary>Item de uma lista de opções. <see cref="Inativo"/>: em uso, só deixa de poder ser escolhido.</summary>
public class ItemListaOpcoes : EntidadeBase
{
    public long ListaOpcoesId { get; set; }
    public ListaOpcoes ListaOpcoes { get; set; } = null!;
    public string Rotulo { get; set; } = string.Empty;
    public int Ordem { get; set; }
    public string? Cor { get; set; }
    public bool Inativo { get; set; }
}

/// <summary>
/// Arquivo de um campo Anexo. Os bytes ficam no <c>IArmazenamentoArquivos</c> (chave em <see cref="ChaveArmazenamento"/>);
/// a ligação com o registro está no <c>ValorCampo.OpcoesValorIds</c> do campo (ids destes arquivos).
/// </summary>
public class ArquivoCampo : EntidadeBase
{
    public long CampoId { get; set; }
    public Campo Campo { get; set; } = null!;
    public string NomeOriginal { get; set; } = string.Empty;
    public string TipoConteudo { get; set; } = string.Empty;
    public long Tamanho { get; set; }
    public string ChaveArmazenamento { get; set; } = string.Empty;
    public long? EnviadoPorUsuarioId { get; set; }
}




