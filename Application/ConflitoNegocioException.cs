namespace AST.Comercial.Application;

/// <summary>
/// Conflito que o usuário pode confirmar e repetir (ex.: já existe um cliente com este nome).
/// Mapeada para HTTP 409 pelo TratamentoErrosMiddleware. A mensagem é exibida ao usuário.
/// </summary>
public class ConflitoNegocioException(string mensagem) : Exception(mensagem);
