namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Perfil de acesso da empresa (cadastro): define a matriz de permissões dos usuários que o usam.
/// Toda empresa nasce com os 4 perfis padrão (um por <see cref="PerfilUsuario"/>); o administrador
/// pode criar outros copiando um existente. O perfil marcado como Administrador tem acesso total
/// e não pode ser restringido nem excluído.
/// </summary>
public class PerfilAcesso : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;
    public string? Descricao { get; set; }
    public int Ordem { get; set; }

    /// <summary>Acesso total, sem matriz (o perfil Administrador).</summary>
    public bool Administrador { get; set; }

    /// <summary>
    /// Tipo base do perfil. Nos perfis padrão é o próprio tipo; nos criados, é o do perfil copiado.
    /// Mantém o <see cref="Usuario.Perfil"/> coerente para o código que só distingue administrador dos demais.
    /// </summary>
    public PerfilUsuario Base { get; set; } = PerfilUsuario.Vendedor;

    /// <summary>Perfil padrão criado pelo sistema.</summary>
    public bool Padrao { get; set; }

    // Permissões gerais do perfil (valem em qualquer entidade). Todas ligadas por padrão. O Administrador sempre tem tudo.
    /// <summary>Exportar as grades para CSV.</summary>
    public bool PodeExportar { get; set; } = true;
    /// <summary>Importar planilhas.</summary>
    public bool PodeImportar { get; set; } = true;
    /// <summary>Ver atividades de todos os usuários. Desligada, o escopo de atividades nunca passa de Equipe.</summary>
    public bool VerAtividadesDeTodos { get; set; } = true;
    /// <summary>Criar, editar e excluir marcadores (etiquetas).</summary>
    public bool PodeConfigurarEtiquetas { get; set; } = true;
    /// <summary>Criar abas e alterar colunas das grades.</summary>
    public bool PodeConfigurarGrades { get; set; } = true;

    /// <summary>
    /// Os escopos Equipe e Próprios de clientes e contatos passam a incluir também os ligados a negócios
    /// (visíveis ao usuário) cujo responsável ou colaborador está nesse escopo. Desligada por padrão.
    /// </summary>
    public bool ClientesDeNegociosDaEquipe { get; set; }

    /// <summary>Módulos desligados para o perfil (chaves separadas por vírgula; ver <c>ModulosSistema</c>). Vazio = todos ligados.</summary>
    public string ModulosDesativados { get; set; } = string.Empty;
}
