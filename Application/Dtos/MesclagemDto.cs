namespace AST.Comercial.Application.Dtos;

/// <summary>Registro que entra na mesclagem (ou em um grupo de possíveis duplicados).</summary>
public sealed record RegistroMesclagemDto(long Id, string Titulo, string? Detalhe);

/// <summary>
/// Um campo na tela lado a lado. Chave: nome do campo do sistema (ex.: "Email") ou "campo:{id}" para personalizado.
/// Padrao: "mantem" ou "remove" (fica o que sai quando o que fica está vazio).
/// </summary>
public sealed record CampoMesclagemDto(string Chave, string Rotulo, string Grupo, string? ValorMantem, string? ValorRemove, bool Diferente, string Padrao);

/// <summary>Quantidade de vínculos de um tipo (movidos para o registro que fica).</summary>
public sealed record VinculoMesclagemDto(string Rotulo, int Quantidade);

public sealed record ComparacaoMesclagemDto(
    string Tipo, RegistroMesclagemDto Mantem, RegistroMesclagemDto Remove,
    IReadOnlyList<CampoMesclagemDto> Campos, IReadOnlyList<VinculoMesclagemDto> Vinculos);

/// <param name="Escolhas">Chave do campo → "mantem" ou "remove". Campo ausente = fica o valor de quem fica.</param>
public sealed record MesclarRequest(long MantemId, long RemoveId, Dictionary<string, string>? Escolhas);

public sealed record ResultadoMesclagemDto(long MantemId, long RemoveId, IReadOnlyList<VinculoMesclagemDto> Movidos);

public sealed record GrupoDuplicadoDto(string Criterio, string Chave, IReadOnlyList<RegistroMesclagemDto> Registros);

public sealed record PaginaDuplicadosDto(string Criterio, int Total, int Pagina, int Tamanho, IReadOnlyList<GrupoDuplicadoDto> Grupos);
