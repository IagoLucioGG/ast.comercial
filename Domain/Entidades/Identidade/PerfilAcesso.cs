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
}
