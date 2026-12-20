namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Chave externa (ERP, integração) de um registro que saiu numa mesclagem. Guardada para que um evento
/// externo com essa chave encontre o registro que ficou, em vez de recriar o que foi mesclado.
/// </summary>
public class ChaveExternaMesclada : EntidadeBase
{
    /// <summary>Cliente, PessoaContato ou Negocio.</summary>
    public EntidadeAlvo EntidadeAlvo { get; set; }

    /// <summary>Chave que o registro removido tinha no sistema externo.</summary>
    public string ChaveOrigem { get; set; } = string.Empty;

    /// <summary>Registro que ficou e passa a responder por essa chave.</summary>
    public long RegistroMantidoId { get; set; }

    /// <summary>Registro que foi inativado na mesclagem.</summary>
    public long RegistroRemovidoId { get; set; }
}
