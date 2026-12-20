namespace AST.Comercial.Application.Dtos;

/// <summary>
/// Corpo de criação de usuário. A senha chega em texto só aqui, é hasheada (BCrypt) e nunca devolvida.
/// Perfil/Tipo aceitam o nome do enum ("Gerente") ou o número.
/// </summary>
public class NovoUsuarioRequest
{
    public string? Nome { get; set; }
    public string? Email { get; set; }
    public string? Senha { get; set; }
    public string? Perfil { get; set; }
    /// <summary>Perfil de acesso (cadastro). Tem prioridade sobre <see cref="Perfil"/>.</summary>
    public long? PerfilAcessoId { get; set; }
    public string? Tipo { get; set; }
    public long? CargoId { get; set; }
    public long? DepartamentoId { get; set; }
    public string? FotoUrl { get; set; }
    public string? DescricaoIntegracao { get; set; }
    /// <summary>Só para usuário de integração: usar cliente/contato existente (mesmo CNPJ/CPF ou e-mail) ao criar.</summary>
    public bool DeduplicarCriacao { get; set; }
}
