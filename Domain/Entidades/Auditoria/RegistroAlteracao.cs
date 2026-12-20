namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Log de modificação - registra toda alteração feita em qualquer entidade.
/// Armazena o snapshot antes e depois da alteração (igual Ploomes).
/// </summary>
public class RegistroAlteracao
{
    public long Id { get; set; }

    /// <summary>Empresa (tenant) dona do registro. Nulo em linhas antigas que não puderam ser atribuídas com segurança.</summary>
    public long? EmpresaId { get; set; }
    /// <summary>Id do usuário que fez a alteração (nulo quando foi o sistema/automação/link público).</summary>
    public long? UsuarioId { get; set; }
    /// <summary>Nome do usuário no momento da alteração.</summary>
    public string? UsuarioNome { get; set; }
    public string Usuario { get; set; } = string.Empty;
    public string Acao { get; set; } = string.Empty;
    public EntidadeAlvo EntidadeAlvo { get; set; }
    public long RegistroId { get; set; }
    public string? Titulo { get; set; }
    /// <summary>
    /// Negócio a que o registro se refere (o próprio negócio, suas atividades, propostas, valores de campo e interações).
    /// Base do "não lido". Nulo nas linhas anteriores ao recurso e nas que não são de negócio.
    /// </summary>
    public long? NegocioId { get; set; }
    /// <summary>Tipo do registro de interação (ação CriarRegistroInteracao das automações). Nulo nas demais linhas do histórico.</summary>
    public long? TipoInteracaoId { get; set; }
    public TipoInteracao? TipoInteracao { get; set; }
    public DateTime DataHora { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// JSON com o estado completo do registro ANTES da alteração
    /// </summary>
    public string? DadosAntes { get; set; }

    /// <summary>
    /// JSON com o estado completo do registro DEPOIS da alteração
    /// </summary>
    public string? DadosDepois { get; set; }
}




