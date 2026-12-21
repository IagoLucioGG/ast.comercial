namespace AST.Comercial.Application.Dtos;

/// <summary>Ponto da série diária de uma meta. Acumulado é nulo nos dias futuros.</summary>
public record PontoMetaDto(DateTime Data, decimal? Acumulado, decimal AlvoLinear);

/// <summary>Posição de um usuário no ranking de uma meta de equipe/empresa.</summary>
public record RankingMetaDto(long UsuarioId, string Nome, decimal Realizado);

/// <summary>Progresso calculado de uma meta a partir dos dados reais.</summary>
public record ProgressoMetaDto(
    long Id,
    string Nome,
    string Metrica,
    string Escopo, // usuario | equipe | empresa
    decimal Alvo,
    decimal Realizado,
    decimal Percentual,
    decimal? Projecao,
    decimal? PercentualProjetado,
    bool NoRitmo,
    long? MoedaId,
    string? MoedaSimbolo,
    string? MoedaCodigo,
    long? UsuarioId,
    string? UsuarioNome,
    long? EquipeId,
    string? EquipeNome,
    long? FunilId,
    string? FunilNome,
    DateTime Inicio,
    DateTime Fim,
    int DiasTotais,
    int DiasDecorridos,
    IReadOnlyList<PontoMetaDto> Serie,
    IReadOnlyList<RankingMetaDto> Ranking,
    string? Cor = null,
    string? Entidade = null,
    string? Agregacao = null,
    string? CampoValor = null,
    string? CampoData = null,
    string? FiltrosJson = null);

/// <summary>Definição de uma meta personalizada para a prévia do realizado (nada é salvo).</summary>
public class PreviaMetaDto
{
    public string? Nome { get; set; }
    public decimal? Alvo { get; set; }
    public long? MoedaId { get; set; }
    public long? UsuarioId { get; set; }
    public long? EquipeId { get; set; }
    public long? FunilId { get; set; }
    public DateTime Inicio { get; set; }
    public DateTime Fim { get; set; }
    public string? Entidade { get; set; }
    public string? Agregacao { get; set; }
    public string? CampoValor { get; set; }
    public string? CampoData { get; set; }
    public string? FiltrosJson { get; set; }
    public string? Cor { get; set; }
}

/// <summary>Campos que uma meta personalizada pode usar numa entidade (valor, data do período e filtros).</summary>
public class CatalogoMetaEntidadeDto : EntidadeCatalogoDto
{
    public bool AceitaFunil { get; set; }
}
