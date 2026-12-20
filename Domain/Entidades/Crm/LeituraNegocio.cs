namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Última vez que o usuário abriu o negócio. <see cref="UltimoRegistroId"/> é o maior id do histórico do negócio
/// naquele momento: o que entrou depois, feito por outra pessoa, é "não lido". Não é auditada (só marca leitura).
/// </summary>
public class LeituraNegocio
{
    public long UsuarioId { get; set; }
    public long NegocioId { get; set; }
    public DateTime AbertoEm { get; set; } = DateTime.UtcNow;
    public long UltimoRegistroId { get; set; }
}

/// <summary>Campos que o card do kanban pode exibir.</summary>
public static class CamposCardFunil
{
    public const int Maximo = 6;
    public const string PrefixoCampo = "campo:";

    /// <summary>Chaves dos campos do sistema, na ordem do card padrão.</summary>
    public static readonly string[] DoSistema =
    [
        "cliente", "responsavel", "saude", "valor", "diasEtapa", "etiquetas",
        "previsao", "proximaAtividade", "criadoEm",
    ];

    /// <summary>Card padrão: reproduz o card de antes da configuração.</summary>
    public static readonly string[] Padrao = ["cliente", "responsavel", "saude", "valor", "diasEtapa", "etiquetas"];

    /// <summary>Id do campo personalizado de uma chave "campo:{id}"; nulo se não for dessa forma.</summary>
    public static long? IdDoCampo(string chave)
        => chave.StartsWith(PrefixoCampo, StringComparison.Ordinal) && long.TryParse(chave.AsSpan(PrefixoCampo.Length), out var id) && id > 0 ? id : null;
}
