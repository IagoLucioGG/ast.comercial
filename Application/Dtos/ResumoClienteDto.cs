namespace AST.Comercial.Application.Dtos;

/// <summary>
/// Resumo comercial do cliente para a lista e o cabeçalho: negócios abertos (quantidade e soma do valor, sem converter
/// moeda), quando foi a última atividade concluída e quando vence a próxima em aberto. Respeita a visibilidade do usuário.
/// </summary>
public sealed record ResumoClienteDto(long Id, int NegociosAbertos, decimal ValorAberto, DateTime? UltimaAtividade, DateTime? ProximaAtividade);
