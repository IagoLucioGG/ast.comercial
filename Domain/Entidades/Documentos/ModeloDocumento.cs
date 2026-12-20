namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Modelo/Template de documento (proposta comercial, contrato, etc.)
/// Contém HTML com placeholders dinâmicos usando sintaxe $entidade.campo.
/// 
/// Placeholders:
///   $proposta.Valor, $cliente.Nome, $item.Adesao, $bloco.TotalAdesao
/// 
/// Condicionais (controla visibilidade no PDF):
///   &lt;span data-if="$proposta.TotalImplantacao > 0"&gt;...&lt;/span&gt;
/// 
/// Loops:
///   &lt;tbody data-each="$proposta.Itens"&gt;...&lt;/tbody&gt;
///   &lt;tbody data-each="$proposta.Itens" data-filter="GrupoProduto eq 'Software'"&gt;...&lt;/tbody&gt;
/// </summary>
public class ModeloDocumento : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;
    public string? Descricao { get; set; }
    public EntidadeAlvo EntidadeAlvo { get; set; } = EntidadeAlvo.Proposta;
    /// <summary>Tipo de registro que usa o modelo (Proposta ou Documento). Padrão, lista e escolha são por tipo.</summary>
    public TipoProposta Tipo { get; set; } = TipoProposta.Proposta;
    /// <summary>Formulário (da entidade Proposta) que a proposta usa com este modelo. Vazio = formulário padrão.</summary>
    public long? FormularioId { get; set; }
    public bool Padrao { get; set; }
    public int Ordem { get; set; }

    /// <summary>Equipe única (antigo). Substituído por <see cref="EquipesPermitidas"/>; a migração copiou o valor.</summary>
    public long? EquipeId { get; set; }
    public Equipe? Equipe { get; set; }

    /// <summary>Equipes que usam o modelo (vazio = todos). Administrador usa todos.</summary>
    public List<long> EquipesPermitidas { get; set; } = [];

    /// <summary>Funis em que o modelo pode ser usado (vazio = todos); proposta sem negócio não tem funil e aceita todos.</summary>
    public List<long> FunisPermitidos { get; set; } = [];

    /// <summary>Funis em que este é o modelo padrão (um modelo por funil; vale antes do padrão da empresa).</summary>
    public List<long> FunisPadrao { get; set; } = [];

    public ICollection<SecaoModelo> Secoes { get; set; } = [];

    /// <summary>Cabeçalho e rodapé (HTML com os mesmos campos das seções).</summary>
    public string? CabecalhoHtml { get; set; }
    public string? RodapeHtml { get; set; }

    /// <summary>Margens da página A4, em milímetros (nulo = 15).</summary>
    public int? MargemSuperior { get; set; }
    public int? MargemInferior { get; set; }
    public int? MargemLateral { get; set; }

    /// <summary>Cada seção começa em página nova na impressão e no PDF.</summary>
    public bool QuebraEntreSecoes { get; set; } = true;

    /// <summary>Altura reservada no PDF para o cabeçalho e o rodapé (repetidos em toda página), em mm (nulo = 20).</summary>
    public int? AlturaCabecalho { get; set; }
    public int? AlturaRodape { get; set; }

    /// <summary>"Página 1 de 3" no rodapé do PDF.</summary>
    public bool NumerarPaginas { get; set; } = true;
}

/// <summary>
/// Seção/aba dentro de um modelo de documento.
/// Cada seção é uma "página" ou bloco do template (Capa, Produtos, Condições, etc.)
/// </summary>
public class SecaoModelo : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;
    public int Ordem { get; set; }

    /// <summary>
    /// Conteúdo HTML do template com placeholders $entidade.campo
    /// </summary>
    public string ConteudoHtml { get; set; } = string.Empty;

    public long ModeloDocumentoId { get; set; }
    public ModeloDocumento ModeloDocumento { get; set; } = null!;
}
