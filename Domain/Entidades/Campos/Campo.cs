using System.Text.Json;

namespace AST.Comercial.Domain.Entidades;

/// <summary>
/// Campo personalizado (equivalente ao Field da Ploomes).
/// Define a estrutura de um campo customizável para qualquer entidade.
/// </summary>
public class Campo : EntidadeBase
{
    public string Nome { get; set; } = string.Empty;

    /// <summary>
    /// Chave única gerada automaticamente: EntidadeAlvo_GUID (ex: Negocio_3FE11CCBD3A74EBFA3022D4FEB8100DC)
    /// </summary>
    public string Chave { get; set; } = string.Empty;

    public void GerarChave()
    {
        Chave = $"{EntidadeAlvo}_{Guid.NewGuid():N}";
    }

    /// <summary>
    /// Chave legível a partir do nome ("Comissão de venda" → Negocio_ComissaoDeVenda), única entre as já usadas.
    /// Fica fixa depois de criada: renomear o campo não muda a chave nem quebra fórmulas.
    /// </summary>
    public void GerarChaveLegivel(IReadOnlySet<string> chavesExistentes)
    {
        var semAcento = new string(Nome.Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark)
            .ToArray());
        var partes = System.Text.RegularExpressions.Regex.Split(semAcento, "[^A-Za-z0-9]+").Where(p => p.Length > 0);
        var base_ = string.Concat(partes.Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
        if (base_.Length == 0) { GerarChave(); return; }
        if (char.IsDigit(base_[0])) base_ = "Campo" + base_;
        if (base_.Length > 60) base_ = base_[..60];

        var candidata = $"{EntidadeAlvo}_{base_}";
        for (var n = 2; chavesExistentes.Contains(candidata); n++) candidata = $"{EntidadeAlvo}_{base_}{n}";
        Chave = candidata;
    }

    /// <summary>Nome do campo personalizado nas fórmulas: <c>$campos.Apelido</c> (a chave sem o prefixo da entidade).</summary>
    public string ObterApelido() => ContextoFormula.Apelido(Chave, EntidadeAlvo);
    public string? Descricao { get; set; }
    public TipoCampo Tipo { get; set; }
    public EntidadeAlvo EntidadeAlvo { get; set; }

    // Configurações de exibição
    public int Ordem { get; set; }
    public bool Obrigatorio { get; set; }
    public bool Visivel { get; set; } = true;
    public bool SomenteLeitura { get; set; }

    /// <summary>
    /// Campo nativo da entidade (não pode ser excluído nem ter tipo alterado)
    /// </summary>
    public bool Nativo { get; set; }

    /// <summary>
    /// Vários valores no mesmo campo. Vale para Texto, E-mail, Telefone, Número e Anexo (a lista fica em
    /// <c>ValorCampo.ValorTextoGrande</c> como JSON) e é sempre verdadeiro em MultiLista (ver CampoServico.NormalizarTipo).
    /// Nos demais tipos é desligado.
    /// </summary>
    public bool PermiteMultiplosValores { get; set; }

    /// <summary>Anexo: tamanho máximo de cada arquivo em MB. Vazio = 10 MB.</summary>
    public int? ArquivoTamanhoMaximoMb { get; set; }

    /// <summary>Anexo: extensões aceitas (sem ponto, minúsculas). Vazio = todas as extensões conhecidas e não executáveis.</summary>
    public List<string> ArquivoTiposPermitidos { get; set; } = [];

    /// <summary>Lista/MultiLista: lista de opções compartilhada (Configurações &gt; Campos &gt; Listas de opções). Vazio = opções próprias.</summary>
    public long? ListaOpcoesId { get; set; }

    /// <summary>
    /// Limitar itens (Lista, MultiLista e Referência): condições simples, todas precisam valer para o item aparecer.
    /// Cada uma: { "campo": "Ativo", "operador": "Igual", "valor": true }. O campo é propriedade do item ou apelido de campo personalizado (Referência).
    /// </summary>
    public string? FiltroItens { get; set; }

    /// <summary>Limitar itens por fórmula: <c>$item</c> é o candidato e <c>$registro</c>/<c>$campos</c> o registro que está sendo editado.</summary>
    public string? FormulaFiltroItens { get; set; }

    /// <summary>Campo do tipo Referencia: cadastro escolhido (Cliente, PessoaContato, Negocio, Produto ou Usuario).</summary>
    public EntidadeAlvo? EntidadeReferencia { get; set; }

    /// <summary>Campo de Produto: só vale para produtos destes grupos (GrupoProduto). Vazio = todos os grupos.</summary>
    public List<long> ValeParaGruposProduto { get; set; } = [];
    /// <summary>Campo Referência a Produto: só oferece produtos destes grupos. Vazio = todos.</summary>
    public List<long> GruposProdutoReferencia { get; set; } = [];
    /// <summary>Campo de Produto: aparece como filtro na busca e na seleção de produtos.</summary>
    public bool UsarComoFiltroProduto { get; set; }
    // Permissão por campo (ver PermissoesCampo). Cada lista vazia = todos.
    public List<long> VisivelParaUsuarios { get; set; } = [];
    public List<long> VisivelParaEquipes { get; set; } = [];
    public List<long> VisivelParaPerfis { get; set; } = [];
    public List<long> EditavelPorUsuarios { get; set; } = [];
    public List<long> EditavelPorEquipes { get; set; } = [];
    public List<long> EditavelPorPerfis { get; set; } = [];
    public List<long> ObrigatorioParaUsuarios { get; set; } = [];
    public List<long> ObrigatorioParaEquipes { get; set; } = [];
    public List<long> ObrigatorioParaPerfis { get; set; } = [];

    /// <summary>Cadastros que um campo de referência pode apontar.</summary>
    public static readonly EntidadeAlvo[] EntidadesReferenciaveis =
        [EntidadeAlvo.Cliente, EntidadeAlvo.PessoaContato, EntidadeAlvo.Negocio, EntidadeAlvo.Produto, EntidadeAlvo.Usuario];

    // Valor padrão (JSON)
    public JsonElement? ValorPadrao { get; set; }

    // Opções para campos do tipo Lista/MultiLista
    public ICollection<OpcaoCampo> Opcoes { get; set; } = [];

    // Regras de visibilidade/obrigatoriedade condicional
    public ICollection<RegraCampo> Regras { get; set; } = [];

    // Fórmula JavaScript segura (ex: retorna valor calculado)
    public string? Formula { get; set; }

    // Fórmulas condicionais JS
    public string? FormulaVisibilidade { get; set; }
    public string? FormulaObrigatoriedade { get; set; }
    public string? FormulaSomenteLeitura { get; set; }

    // Validações customizadas
    public int? TamanhoMinimo { get; set; }
    public int? TamanhoMaximo { get; set; }
    public decimal? ValorMinimo { get; set; }
    public decimal? ValorMaximo { get; set; }
    /// <summary>
    /// Máscara de preenchimento (campo Texto): <c>9</c> dígito, <c>A</c> letra, <c>*</c> qualquer caractere;
    /// <c>#</c> também vale como dígito; o resto é literal (ex.: AAA-9999).
    /// </summary>
    public string? Mascara { get; set; }

    /// <summary>Campo chave: dois registros da mesma entidade (e empresa) não podem ter o mesmo valor.</summary>
    public bool ValorUnico { get; set; }

    /// <summary>Campo Booleano: a tela mostra um interruptor em vez de caixa de seleção.</summary>
    public bool ExibirComoInterruptor { get; set; }

    /// <summary>Dado pessoal (LGPD): entra na exportação, é anonimizado a pedido e tem o valor antigo mascarado na auditoria para quem não é administrador.</summary>
    public bool DadoPessoal { get; set; }

    /// <summary>Título do campo em inglês (en-US) e espanhol (es); opcionais. Vale quando o idioma da conta é esse; o <see cref="Nome"/> (pt-BR) é a reserva.</summary>
    public string? RotuloEnUs { get; set; }
    public string? RotuloEs { get; set; }

    /// <summary>
    /// Data relativa: de onde conta. <c>criacao</c> (criação do registro) ou o apelido de outro campo de data/data e hora da mesma entidade.
    /// O campo guarda a configuração e a <see cref="Formula"/> é gerada a partir dela (ver DataRelativaCampo).
    /// </summary>
    public string? DataRelativaBase { get; set; }
    /// <summary>Data relativa: quantidade a somar (negativa subtrai) na <see cref="DataRelativaUnidade"/>.</summary>
    public int? DataRelativaQuantidade { get; set; }
    /// <summary>Data relativa: <c>dias</c>, <c>semanas</c> ou <c>meses</c>.</summary>
    public string? DataRelativaUnidade { get; set; }

    /// <summary>Consentimento: texto do termo exibido a quem marca. Cada mudança de texto sobe a <see cref="ConsentimentoVersao"/>.</summary>
    public string? ConsentimentoTexto { get; set; }
    /// <summary>Consentimento: versão atual do termo (começa em 1 quando há texto).</summary>
    public int ConsentimentoVersao { get; set; }

    // Vinculação a etapa específica do funil (se aplicável)
    public long? EtapaFunilId { get; set; }
    public EtapaFunil? EtapaFunil { get; set; }
}

/// <summary>
/// Tipo do campo personalizado
/// </summary>
public enum TipoCampo
{
    Texto = 0,
    TextoLongo = 1,
    Numero = 2,
    Decimal = 3,
    Moeda = 4,
    Data = 5,
    DataHora = 6,
    Booleano = 7,
    Lista = 8,
    MultiLista = 9,
    Email = 10,
    Telefone = 11,
    Endereco = 12,
    Cpf = 13,
    Cnpj = 14,
    Cep = 15,
    Percentagem = 16,
    Imagem = 17,
    Html = 18,
    /// <summary>Aponta para um registro de outro cadastro (ver <see cref="Campo.EntidadeReferencia"/>).</summary>
    Referencia = 19,
    /// <summary>Um ou mais arquivos (ver <see cref="Campo.ArquivoTamanhoMaximoMb"/>); guardados em <see cref="ArquivoCampo"/>.</summary>
    Anexo = 20,
    /// <summary>Horas e minutos, guardado em minutos inteiros (<c>ValorCampo.ValorInteiro</c>); soma em metas e relatórios.</summary>
    Duracao = 21,
    /// <summary>Cor <c>#RRGGBB</c> (maiúsculas) em <c>ValorCampo.ValorTexto</c>.</summary>
    Cor = 22,
    /// <summary>Data calculada a partir de outra (criação do registro ou outro campo de data); somente leitura, vira fórmula.</summary>
    DataRelativa = 23,
    /// <summary>Aceite de um termo versionado, com data/hora, origem e quem marcou; revogação fica registrada (<see cref="ConsentimentoCampo"/>).</summary>
    Consentimento = 24,
    /// <summary>Desenho da assinatura (PNG) guardado no armazenamento de arquivos, com data e quem assinou.</summary>
    Assinatura = 25
}

/// <summary>
/// Entidade à qual o campo está vinculado
/// </summary>
public enum EntidadeAlvo
{
    Cliente = 0,
    Negocio = 1,
    Funil = 2,
    EtapaFunil = 3,
    Atividade = 4,
    Produto = 5,
    Empresa = 6,
    Usuario = 7,
    Equipe = 8,
    Departamento = 9,
    Cargo = 10,
    Proposta = 11,
    ItemProposta = 12,
    SecaoProposta = 13,
    ParcelaProposta = 14,
    PessoaContato = 15
}




