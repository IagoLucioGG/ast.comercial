namespace AST.Comercial.Domain.Entidades;

/// <summary>Quem está gravando ou lendo: usuário, equipes, perfil de acesso e se é administrador ou integração.</summary>
public sealed record QuemAcessa(long? UsuarioId, long[] Equipes, long? PerfilId, bool Administrador, bool Integracao = false);

/// <summary>
/// Permissão por campo (como na Ploomes): "visível para", "editável por" e "obrigatório para", cada um com
/// usuários, equipes e perfis. Lista vazia = todos. Administrador sempre vê e edita; a obrigatoriedade vale para
/// ele só se a lista estiver vazia ou o incluir. Sem usuário (serviços de fundo) não há restrição nem exigência.
/// </summary>
public static class PermissoesCampo
{
    private static bool Inclui(List<long> usuarios, List<long> equipes, List<long> perfis, QuemAcessa q)
        => usuarios.Count + equipes.Count + perfis.Count == 0
           || (q.UsuarioId is { } u && usuarios.Contains(u))
           || equipes.Any(q.Equipes.Contains)
           || (q.PerfilId is { } p && perfis.Contains(p));

    public static bool TemRestricao(Campo c)
        => c.VisivelParaUsuarios.Count + c.VisivelParaEquipes.Count + c.VisivelParaPerfis.Count
         + c.EditavelPorUsuarios.Count + c.EditavelPorEquipes.Count + c.EditavelPorPerfis.Count
         + c.ObrigatorioParaUsuarios.Count + c.ObrigatorioParaEquipes.Count + c.ObrigatorioParaPerfis.Count > 0;

    /// <summary>Campo do sistema não tem "visível para" (esconder seria só na tela; o valor sai no cadastro).</summary>
    public static bool PodeVer(Campo c, QuemAcessa? q)
        => q is null || q.Administrador || c.Nativo || Inclui(c.VisivelParaUsuarios, c.VisivelParaEquipes, c.VisivelParaPerfis, q);

    public static bool PodeEditar(Campo c, QuemAcessa? q)
        => PodeVer(c, q) && (q is null || q.Administrador || Inclui(c.EditavelPorUsuarios, c.EditavelPorEquipes, c.EditavelPorPerfis, q));

    public static bool SecaoTemRestricao(SecaoFormulario s)
        => s.VisivelParaUsuarios.Count + s.VisivelParaEquipes.Count + s.VisivelParaPerfis.Count > 0;

    /// <summary>Seção do formulário: "visível para" vazio = todos; administrador sempre vê.</summary>
    public static bool PodeVerSecao(SecaoFormulario s, QuemAcessa? q)
        => q is null || q.Administrador || Inclui(s.VisivelParaUsuarios, s.VisivelParaEquipes, s.VisivelParaPerfis, q);

    /// <summary>Se o campo for obrigatório (fixo ou por fórmula), a exigência vale para este usuário?</summary>
    public static bool ExigidoPara(Campo c, QuemAcessa? q)
        => q is not null && !q.Integracao && Inclui(c.ObrigatorioParaUsuarios, c.ObrigatorioParaEquipes, c.ObrigatorioParaPerfis, q);
}
