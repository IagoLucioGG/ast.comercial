namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Visualização salva (aba com filtros) — genérica para qualquer entidade.
/// Funciona como "views" personalizadas: cada usuário ou empresa pode criar abas
/// com filtros pré-aplicados, colunas visíveis e ordenação.
/// </summary>
public class VisualizacaoSalva : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;

    /// <summary>
    /// Tela/entidade a que a aba pertence (ex.: "Cliente", "Pedido", "Campo"). Texto livre: toda grade pode ter abas,
    /// inclusive as que não são uma entidade de campos personalizados.
    /// </summary>
    public string EntidadeAlvo { get; set; } = string.Empty;

    /// <summary>
    /// Expressão OData $filter salva (ex: "Perfil eq 'Administrador' and Ativo eq true")
    /// </summary>
    public string? Filtro { get; set; }

    /// <summary>
    /// Colunas visíveis separadas por vírgula (ex: "Nome,Email,Perfil,UltimoAcesso")
    /// </summary>
    public string? Colunas { get; set; }

    /// <summary>
    /// Expressão OData $orderby (ex: "Nome asc")
    /// </summary>
    public string? Ordenacao { get; set; }

    /// <summary>
    /// Itens por página desta visualização
    /// </summary>
    public int ItensPorPagina { get; set; } = 20;

    /// <summary>
    /// Visibilidade: null = todos da empresa, preenchido = apenas esses usuários (IDs separados por vírgula)
    /// </summary>
    public string? UsuariosVisiveis { get; set; }

    /// <summary>
    /// Equipes que veem a aba (IDs separados por vírgula). Com usuários e equipes vazios, todos da empresa veem.
    /// </summary>
    public string? EquipesVisiveis { get; set; }

    /// <summary>
    /// Só o dono (e o administrador) altera ou exclui a aba; quem só a vê não muda filtro, colunas nem nome.
    /// </summary>
    public bool SomenteDonoEdita { get; set; }

    /// <summary>
    /// Usuário que criou a visualização (o dono)
    /// </summary>
    public long? CriadoPorId { get; set; }

    /// <summary>
    /// Ordem de exibição nas abas
    /// </summary>
    public int Ordem { get; set; }

    /// <summary>
    /// Se é a aba padrão da entidade (todos os registros, sem filtro)
    /// </summary>
    public bool Padrao { get; set; }
}
