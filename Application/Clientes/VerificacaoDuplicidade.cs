namespace AST.Comercial.Application.Clientes;

/// <summary>Como o serviço de clientes trata cadastros repetidos.</summary>
public enum VerificacaoDuplicidade
{
    /// <summary>Não verifica (importações e rotinas internas, que têm o próprio controle).</summary>
    Nenhuma = 0,

    /// <summary>CNPJ/CPF repetido bloqueia (422); nome repetido pede confirmação (409).</summary>
    Verificar = 1,

    /// <summary>O usuário já confirmou o aviso de nome repetido. CNPJ/CPF repetido continua bloqueando.</summary>
    Confirmada = 2,
}
