using AST.Comercial.Domain.Entidades;

namespace AST.Comercial.Application.Interfaces;

/// <summary>Permissão efetiva de um perfil sobre uma entidade do catálogo.</summary>
/// <param name="Escopo">Quais registros vê.</param>
/// <param name="EscopoEditar">Quais registros pode editar (dentro dos que vê).</param>
/// <param name="EscopoExcluir">Quais registros pode excluir (dentro dos que vê).</param>
/// <param name="GanharPerder">Negócios: pode ganhar e perder.</param>
/// <param name="Reabrir">Negócios: pode reabrir.</param>
/// <param name="Remanejar">Negócios: pode mover para outro funil.</param>
/// <param name="Mesclar">Clientes, contatos e negócios: pode mesclar dois registros duplicados.</param>
public sealed record PermissaoEfetiva(
    bool Ver, bool Criar, bool Editar, bool Excluir, EscopoVisibilidade Escopo,
    EscopoVisibilidade EscopoEditar = EscopoVisibilidade.Todos, EscopoVisibilidade EscopoExcluir = EscopoVisibilidade.Todos,
    bool GanharPerder = true, bool Reabrir = true, bool Remanejar = true, bool Mesclar = false)
{
    public static readonly PermissaoEfetiva Nenhuma = new(false, false, false, false, EscopoVisibilidade.Todos, GanharPerder: false, Reabrir: false, Remanejar: false);
    public static readonly PermissaoEfetiva Total = new(true, true, true, true, EscopoVisibilidade.Todos, Mesclar: true);
}

/// <summary>Permissões gerais do perfil, que valem em qualquer entidade.</summary>
public enum PermissaoGeral { Exportar, Importar, VerAtividadesDeTodos, ConfigurarEtiquetas, ConfigurarGrades }

/// <summary>Permissões gerais do perfil de acesso. Todas ligadas por padrão (o Administrador sempre tem tudo).</summary>
public sealed record PermissoesGerais(
    bool Exportar = true, bool Importar = true, bool VerAtividadesDeTodos = true,
    bool ConfigurarEtiquetas = true, bool ConfigurarGrades = true, bool ClientesDeNegociosDaEquipe = false)
{
    public static readonly PermissoesGerais Todas = new();

    /// <summary>Sem "ver atividades de todos", o escopo Todos vira Equipe (Equipe e Próprios continuam como estão).</summary>
    public static EscopoVisibilidade LimitarEscopoAtividade(EscopoVisibilidade escopo)
        => escopo == EscopoVisibilidade.Todos ? EscopoVisibilidade.Equipe : escopo;

    public bool Tem(PermissaoGeral g) => g switch
    {
        PermissaoGeral.Exportar => Exportar,
        PermissaoGeral.Importar => Importar,
        PermissaoGeral.VerAtividadesDeTodos => VerAtividadesDeTodos,
        PermissaoGeral.ConfigurarEtiquetas => ConfigurarEtiquetas,
        PermissaoGeral.ConfigurarGrades => ConfigurarGrades,
        _ => false,
    };
}

/// <summary>Dados do usuário autenticado que a autorização precisa (lidos do banco, não da claim do JWT).</summary>
/// <param name="Perfil">Tipo base (Administrador quando o perfil de acesso é de administrador).</param>
/// <param name="PerfilAcessoId">Perfil de acesso que define a matriz.</param>
/// <param name="FunisOcultos">Funis restritos que o usuário não está autorizado a ver.</param>
/// <param name="ModulosDesativados">Módulos desligados no perfil de acesso (o Administrador nunca tem).</param>
/// <param name="CompanheirosDeEquipe">Ids dos usuários que compartilham alguma equipe com o usuário (inclui ele mesmo quando está em equipe).</param>
public sealed record ContextoUsuario(
    long Id, long EmpresaId, string Nome, PerfilUsuario Perfil, TipoUsuario Tipo, long[] CompanheirosDeEquipe,
    long? PerfilAcessoId = null, string? PerfilNome = null, long[]? FunisOcultos = null, long[]? Equipes = null,
    PermissoesGerais? Gerais = null, string[]? ModulosDesativados = null);

public interface IPermissaoServico
{
    /// <summary>Matriz (entidade → permissão) do perfil de acesso. Em cache; chave ausente = sem permissão.</summary>
    Task<IReadOnlyDictionary<string, PermissaoEfetiva>> ObterMatrizAsync(long empresaId, long perfilAcessoId, CancellationToken ct = default);

    /// <summary>Usuário ativo da empresa (perfil, tipo e colegas de equipe). Nulo se não existe ou está inativo. Em cache curto.</summary>
    Task<ContextoUsuario?> ObterContextoUsuarioAsync(long empresaId, long usuarioId, CancellationToken ct = default);

    /// <summary>Descarta o cache de matrizes e usuários da empresa (ao salvar permissões ou perfis).</summary>
    void InvalidarEmpresa(long empresaId);
}
