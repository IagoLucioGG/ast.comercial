using System.Text.Json;

namespace AST.Comercial.Application.Dtos;

/// <summary>Campo escolhido no formulário externo. Chave: "Cliente.Nome" (campo do sistema) ou "Campo.123" (personalizado).</summary>
public class CampoFormularioExternoEntradaDto
{
    public string Chave { get; set; } = string.Empty;
    public string? Rotulo { get; set; }
    public bool Obrigatorio { get; set; }
}

/// <summary>Cadastro e edição do formulário externo (admin).</summary>
public class FormularioExternoEntradaDto
{
    public string? Nome { get; set; }
    public string? Titulo { get; set; }
    public string? Introducao { get; set; }
    public string? MensagemAgradecimento { get; set; }
    public string? UrlRedirecionamento { get; set; }
    public long FunilId { get; set; }
    public long EtapaId { get; set; }
    /// <summary>Responsável fixo. Ignorado quando há usuários no rodízio.</summary>
    public long? ResponsavelId { get; set; }
    public List<long>? UsuariosRodizio { get; set; }
    public long? EtiquetaId { get; set; }
    /// <summary>UsarExistente ou CriarNovo.</summary>
    public string? Duplicados { get; set; }
    public bool? Habilitado { get; set; }
    /// <summary>Campos na ordem em que aparecem.</summary>
    public List<CampoFormularioExternoEntradaDto>? Campos { get; set; }
}

public record CampoFormularioExternoDto(string Chave, string Entidade, string Nome, string Rotulo, string Tipo, bool Obrigatorio, bool ObrigatorioNoSistema);

public class FormularioExternoDto
{
    public long Id { get; set; }
    public string Nome { get; set; } = string.Empty;
    /// <summary>Segredo do link público: /f/{token}.</summary>
    public string Token { get; set; } = string.Empty;
    public bool Habilitado { get; set; }
    public string Titulo { get; set; } = string.Empty;
    public string? Introducao { get; set; }
    public string? MensagemAgradecimento { get; set; }
    public string? UrlRedirecionamento { get; set; }
    public long FunilId { get; set; }
    public long EtapaId { get; set; }
    public long? ResponsavelId { get; set; }
    public List<long> UsuariosRodizio { get; set; } = [];
    public long? EtiquetaId { get; set; }
    public string Duplicados { get; set; } = "UsarExistente";
    public List<CampoFormularioExternoDto> Campos { get; set; } = [];
    public int TotalEnvios { get; set; }
    public DateTime? UltimoEnvioEm { get; set; }
    public DateTime CriadoEm { get; set; }
}

/// <summary>Lista e detalhe do admin: o endereço base do sistema para montar o link e o iframe.</summary>
public record FormulariosExternosListaDto(string? UrlBase, IReadOnlyList<FormularioExternoDto> Itens);

/// <summary>Campo que pode ser escolhido no formulário externo.</summary>
public record CampoDisponivelFormularioExternoDto(string Chave, string Entidade, string Nome, string Tipo, bool Personalizado, bool ObrigatorioNoSistema, bool Fixo);

public record EnvioFormularioExternoDto(long Id, DateTime Em, long ClienteId, string ClienteNome, bool ClienteNovo, long? PessoaContatoId, long NegocioId, string NegocioTitulo);

// ---------------------------------------------------------------- público (anônimo)

public record OpcaoFormularioExternoPublicoDto(long Id, string Rotulo);

public class CampoFormularioExternoPublicoDto
{
    public string Chave { get; set; } = string.Empty;
    public string Rotulo { get; set; } = string.Empty;
    public bool Obrigatorio { get; set; }
    /// <summary>Texto, TextoLongo, Email, Telefone, Numero, Decimal, Moeda, Percentagem, Data, DataHora, Booleano, Lista, MultiLista, Cpf, Cnpj, Cep, Endereco.</summary>
    public string Tipo { get; set; } = "Texto";
    public string? Mascara { get; set; }
    public int? TamanhoMaximo { get; set; }
    public string? Descricao { get; set; }
    public bool ExibirComoInterruptor { get; set; }
    public List<OpcaoFormularioExternoPublicoDto> Opcoes { get; set; } = [];
}

/// <summary>O que a página pública precisa. Nunca inclui ids internos.</summary>
public class FormularioExternoPublicoDto
{
    public string Titulo { get; set; } = string.Empty;
    public string? Introducao { get; set; }
    public string? EmpresaNome { get; set; }
    public string? EmpresaLogoUrl { get; set; }
    public List<CampoFormularioExternoPublicoDto> Campos { get; set; } = [];
}

public class EnvioFormularioExternoEntradaDto
{
    /// <summary>Respostas por chave do campo (a chave vem da definição pública).</summary>
    public Dictionary<string, JsonElement>? Valores { get; set; }
    /// <summary>Armadilha para robôs: pessoas não veem nem preenchem este campo.</summary>
    public string? Website { get; set; }
}

public record ErroCampoFormularioExterno(string? Chave, string Mensagem);

public record RespostaEnvioFormularioExternoDto(bool Ok, string? Mensagem, string? UrlRedirecionamento);

public enum ResultadoEnvioFormularioExterno { Ok, NaoEncontrado, LimiteExcedido, Invalido }

public record EnvioFormularioExternoResultado(
    ResultadoEnvioFormularioExterno Resultado, RespostaEnvioFormularioExternoDto? Resposta = null, IReadOnlyList<ErroCampoFormularioExterno>? Erros = null);
