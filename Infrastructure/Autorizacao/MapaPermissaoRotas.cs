using System.Text.RegularExpressions;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Autorizacao;
using Microsoft.AspNetCore.Http;

namespace AST.Comercial.Infrastructure.Autorizacao;

/// <summary>GanharPerder e Reabrir valem só para Negócios (ações próprias, separadas de Editar).</summary>
public enum AcaoPermissao { Ver, Criar, Editar, Excluir, GanharPerder, Reabrir, Mesclar }

public enum TipoRegra
{
    /// <summary>Qualquer usuário autenticado (ou rota não controlada pela matriz).</summary>
    Livre,
    /// <summary>Somente perfil Administrador.</summary>
    SomenteAdministrador,
    /// <summary>Exige a ação sobre a entidade (ou, na leitura, sobre alguma das alternativas).</summary>
    Entidade,
    /// <summary>Escrita de dados auxiliares de registros (valores de campos, etiquetas aplicadas): exige criar/editar em alguma entidade comercial de registro.</summary>
    EdicaoComercial,
    /// <summary>Leitura que exige Ver em qualquer entidade comercial (ex.: histórico de alterações).</summary>
    VerComercialQualquer,
    /// <summary>Rota de odata/* ou api/* que a matriz não conhece: só Administrador (falha fechada).</summary>
    NaoMapeada
}

public sealed record RegraRota(
    TipoRegra Tipo, AcaoPermissao Acao = AcaoPermissao.Ver, string? Entidade = null, string[]? LeituraAlternativa = null,
    PermissaoGeral? Geral = null)
{
    // Geral: permissão geral do perfil exigida além da regra do tipo (ex.: importar planilha, configurar etiquetas).
    public static readonly RegraRota Livre = new(TipoRegra.Livre);
}

/// <summary>
/// Converte (método HTTP, caminho) em uma regra de permissão. Pura, sem acesso a banco.
/// Mapa completo e exceções documentados em mapeamento/analise/11-permissoes-onda3.md.
/// </summary>
public static partial class MapaPermissaoRotas
{
    /// <param name="Entidade">Chave do catálogo.</param>
    /// <param name="LeituraAlt">Outras entidades cujo "Ver" também libera a leitura (dados que a tela de outra entidade precisa).</param>
    /// <param name="LeituraLivre">Leitura aberta a qualquer autenticado (dados de referência que formulários precisam).</param>
    /// <param name="Filho">Registro filho: qualquer escrita conta como "Editar" na entidade pai.</param>
    /// <param name="EscritaComercial">Escrita liberada a quem edita/cria alguma entidade comercial.</param>
    private sealed record Conjunto(
        string Entidade, string[]? LeituraAlt = null, bool LeituraLivre = false, bool Filho = false, bool EscritaComercial = false);

    private static readonly string[] AltNegocio = [CatalogoEntidades.Negocio];
    private static readonly string[] AltProposta = [CatalogoEntidades.Proposta];
    private static readonly string[] AltPreco = [CatalogoEntidades.Produto, CatalogoEntidades.Proposta, CatalogoEntidades.Negocio];

    /// <summary>EntitySets OData (e recursos api/*) → conjunto de regras. Chave em minúsculas.</summary>
    private static readonly Dictionary<string, Conjunto> Conjuntos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["clientes"] = new(CatalogoEntidades.Cliente),
        ["pessoascontato"] = new(CatalogoEntidades.PessoaContato),
        ["contatos"] = new(CatalogoEntidades.PessoaContato),
        ["negocios"] = new(CatalogoEntidades.Negocio),
        ["atividades"] = new(CatalogoEntidades.Atividade),
        ["propostas"] = new(CatalogoEntidades.Proposta),
        ["produtos"] = new(CatalogoEntidades.Produto),
        ["pedidos"] = new(CatalogoEntidades.Pedido),
        ["itenspedido"] = new(CatalogoEntidades.Pedido, Filho: true),
        ["etapaspedido"] = new(CatalogoEntidades.CadastroAuxiliar, LeituraLivre: true),
        ["itensnegocio"] = new(CatalogoEntidades.Negocio, Filho: true),
        ["respostaschecklistnegocio"] = new(CatalogoEntidades.Negocio, Filho: true),
        ["itensproposta"] = new(CatalogoEntidades.Proposta, Filho: true),
        ["secoesproposta"] = new(CatalogoEntidades.Proposta, Filho: true),
        ["parcelasproposta"] = new(CatalogoEntidades.Proposta, Filho: true),
        ["listaspreco"] = new(CatalogoEntidades.ListaPreco, AltPreco),
        ["listas-preco"] = new(CatalogoEntidades.ListaPreco, AltPreco),
        ["itenslistapreco"] = new(CatalogoEntidades.ListaPreco, AltPreco, Filho: true),
        ["metas"] = new(CatalogoEntidades.Meta),
        ["paineisrelatorio"] = new(CatalogoEntidades.PainelRelatorio),
        ["graficosrelatorio"] = new(CatalogoEntidades.PainelRelatorio, Filho: true),
        ["relatorios"] = new(CatalogoEntidades.PainelRelatorio),
        ["paineis"] = new(CatalogoEntidades.PainelRelatorio),
        ["importacoes"] = new(CatalogoEntidades.Importacao),
        ["importacao"] = new(CatalogoEntidades.Importacao),
        ["etiquetas"] = new(CatalogoEntidades.Etiqueta),
        ["etiquetasregistro"] = new(CatalogoEntidades.Etiqueta, EscritaComercial: true),
        ["funis"] = new(CatalogoEntidades.Funil, AltNegocio),
        ["etapasfunil"] = new(CatalogoEntidades.Funil, AltNegocio, Filho: true),
        ["checklistsetapa"] = new(CatalogoEntidades.Funil, AltNegocio, Filho: true),
        ["itenschecklistetapa"] = new(CatalogoEntidades.Funil, AltNegocio, Filho: true),
        ["automacoes"] = new(CatalogoEntidades.Automacao),
        ["filtrosautomacao"] = new(CatalogoEntidades.Automacao, Filho: true),
        ["acoesautomacao"] = new(CatalogoEntidades.Automacao, Filho: true),
        ["execucoesautomacao"] = new(CatalogoEntidades.Automacao, Filho: true),
        ["filaautomacao"] = new(CatalogoEntidades.Automacao, Filho: true),
        ["integracoes"] = new(CatalogoEntidades.Integracao),
        ["logsintegracao"] = new(CatalogoEntidades.Integracao, Filho: true),
        ["fluxosintegracao"] = new(CatalogoEntidades.Integracao, Filho: true),
        ["mapeamentosintegracao"] = new(CatalogoEntidades.Integracao, Filho: true),
        ["etapasfluxointegracao"] = new(CatalogoEntidades.Integracao, Filho: true),
        ["usuarios"] = new(CatalogoEntidades.Usuario),
        ["equipes"] = new(CatalogoEntidades.Equipe),
        ["membrosequipe"] = new(CatalogoEntidades.Equipe, Filho: true),
        ["departamentos"] = new(CatalogoEntidades.Departamento),
        ["cargos"] = new(CatalogoEntidades.Cargo),
        ["campos"] = new(CatalogoEntidades.Campo, LeituraLivre: true),
        ["opcoescampo"] = new(CatalogoEntidades.Campo, LeituraLivre: true, Filho: true),
        ["listas-opcoes"] = new(CatalogoEntidades.Campo, LeituraLivre: true),
        ["regrascampo"] = new(CatalogoEntidades.Campo, LeituraLivre: true, Filho: true),
        ["configuracoescampo"] = new(CatalogoEntidades.Campo, LeituraLivre: true, Filho: true),
        ["valorescampo"] = new(CatalogoEntidades.Campo, LeituraLivre: true, EscritaComercial: true),
        ["valores-campo"] = new(CatalogoEntidades.Campo, LeituraLivre: true, EscritaComercial: true),
        ["formularios"] = new(CatalogoEntidades.Formulario, LeituraLivre: true),
        ["secoesformulario"] = new(CatalogoEntidades.Formulario, LeituraLivre: true, Filho: true),
        ["camposformulario"] = new(CatalogoEntidades.Formulario, LeituraLivre: true, Filho: true),
        ["formularios-externos"] = new(CatalogoEntidades.Formulario),
        ["modelosdocumento"] = new(CatalogoEntidades.ModeloDocumento, AltProposta),
        ["secoesmodelo"] = new(CatalogoEntidades.ModeloDocumento, AltProposta, Filho: true),
        ["fluxosaprovacao"] = new(CatalogoEntidades.FluxoAprovacao),
        ["fluxos-aprovacao"] = new(CatalogoEntidades.FluxoAprovacao),
        ["empresas"] = new(CatalogoEntidades.Empresa),
        ["statusnegocios"] = new(CatalogoEntidades.CadastroAuxiliar, LeituraLivre: true),
        ["statusclientes"] = new(CatalogoEntidades.CadastroAuxiliar, LeituraLivre: true),
        ["tiposatividade"] = new(CatalogoEntidades.CadastroAuxiliar, LeituraLivre: true),
        ["tiposinteracao"] = new(CatalogoEntidades.CadastroAuxiliar, LeituraLivre: true),
        ["motivosperda"] = new(CatalogoEntidades.CadastroAuxiliar, LeituraLivre: true),
        ["origenscontato"] = new(CatalogoEntidades.CadastroAuxiliar, LeituraLivre: true),
        ["ramosatividade"] = new(CatalogoEntidades.CadastroAuxiliar, LeituraLivre: true),
        ["portesempresa"] = new(CatalogoEntidades.CadastroAuxiliar, LeituraLivre: true),
        ["familiasproduto"] = new(CatalogoEntidades.CadastroAuxiliar, LeituraLivre: true),
        ["gruposproduto"] = new(CatalogoEntidades.CadastroAuxiliar, LeituraLivre: true),
        ["moedas"] = new(CatalogoEntidades.CadastroAuxiliar, LeituraLivre: true),
        ["localidades"] = new(CatalogoEntidades.CadastroAuxiliar, LeituraLivre: true),
        ["admincadastros"] = new(CatalogoEntidades.CadastroAuxiliar),
    };

    private static readonly Dictionary<string, string> ConjuntosMesclagem = new(StringComparer.OrdinalIgnoreCase)
    {
        ["clientes"] = CatalogoEntidades.Cliente,
        ["contatos"] = CatalogoEntidades.PessoaContato,
        ["negocios"] = CatalogoEntidades.Negocio,
    };

    /// <summary>Rotas "Conjunto@Sub" que são cadastros auxiliares (leitura livre; escrita = CadastroAuxiliar com a ação do verbo).</summary>
    private static readonly HashSet<string> SubCadastrosAuxiliares = new(StringComparer.OrdinalIgnoreCase)
    {
        "clientes@origens", "clientes@status", "clientes@statusclientes", "clientes@ramosatividade", "clientes@portes",
        "negocios@status", "negocios@motivosperda", "atividades@tipos",
        "produtos@familias", "produtos@grupos",
    };

    /// <summary>Entidades comerciais "de registro" usadas pela regra EdicaoComercial.</summary>
    public static readonly string[] EntidadesDeRegistro =
    [
        CatalogoEntidades.Cliente, CatalogoEntidades.PessoaContato, CatalogoEntidades.Negocio,
        CatalogoEntidades.Atividade, CatalogoEntidades.Proposta, CatalogoEntidades.Produto
    ];

    private static readonly HashSet<string> PostsDeLeitura = new(StringComparer.OrdinalIgnoreCase)
    {
        "consulta", "consultar", "dados", "executar", "preview", "previa", "agregar", "query"
    };

    private static readonly HashSet<string> CamposUsuarioPublicos = new(StringComparer.OrdinalIgnoreCase)
    {
        "Id", "Nome", "Ativo", "FotoUrl"
    };

    private static readonly string[] CamposUsuarioProibidosNoFiltro = ["email", "perfil", "tipo", "token", "senha", "ultimoacesso"];

    [GeneratedRegex(@"\((\d+)\)")]
    private static partial Regex ChaveNumerica();

    public static RegraRota Resolver(string metodo, PathString caminho, IQueryCollection query, long? usuarioId)
    {
        var seg = (caminho.Value ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (seg.Length == 0) return RegraRota.Livre;

        if (seg[0].Equals("odata", StringComparison.OrdinalIgnoreCase)) return ResolverOData(metodo, seg, query, usuarioId);
        if (seg[0].Equals("api", StringComparison.OrdinalIgnoreCase)) return ResolverApi(metodo, seg);
        return RegraRota.Livre; // fora de odata/* e api/* a matriz não atua
    }

    /// <summary>Rota do módulo Pedidos: odata/Pedidos*, ItensPedido*, EtapasPedido* e api/pedidos*.</summary>
    public static bool EhRotaDePedidos(PathString caminho)
    {
        var seg = (caminho.Value ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (seg.Length < 2) return false;
        if (!seg[0].Equals("odata", StringComparison.OrdinalIgnoreCase) && !seg[0].Equals("api", StringComparison.OrdinalIgnoreCase)) return false;

        var nome = seg[1];
        var fim = nome.IndexOfAny(['(', '@']);
        if (fim >= 0) nome = nome[..fim];
        return nome.Equals("Pedidos", StringComparison.OrdinalIgnoreCase)
            || nome.Equals("ItensPedido", StringComparison.OrdinalIgnoreCase)
            || nome.Equals("EtapasPedido", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Módulo (chave de <see cref="ModulosSistema"/>) a que a rota pertence, ou nulo quando não é de módulo.
    /// Módulo desligado na empresa ou no perfil: 403 antes da matriz. Cadastros auxiliares (tipos de atividade) ficam de fora.
    /// </summary>
    public static string? ModuloDaRota(string metodo, PathString caminho)
    {
        if (metodo.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase)) return null;
        var seg = (caminho.Value ?? "").Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (seg.Length < 2) return null;
        if (!seg[0].Equals("odata", StringComparison.OrdinalIgnoreCase) && !seg[0].Equals("api", StringComparison.OrdinalIgnoreCase)) return null;

        var nome = seg[1];
        var fim = nome.IndexOf('(');
        if (fim >= 0) nome = nome[..fim];
        string? sub = null;
        var arroba = nome.IndexOf('@');
        if (arroba >= 0) { sub = nome[(arroba + 1)..]; nome = nome[..arroba]; }
        var acao = seg.Length > 2 ? seg[2] : null;
        var pedeAprovacao = acao is not null && (acao.Equals("SolicitarAprovacao", StringComparison.OrdinalIgnoreCase)
            || acao.Equals("Aprovar", StringComparison.OrdinalIgnoreCase) || acao.Equals("Rejeitar", StringComparison.OrdinalIgnoreCase));

        switch (nome.ToLowerInvariant())
        {
            case "atividades":
                return string.Equals(sub, "Tipos", StringComparison.OrdinalIgnoreCase) ? null : ModulosSistema.Atividades;
            case "propostas":
                return pedeAprovacao ? ModulosSistema.Aprovacoes : ModulosSistema.Propostas;
            case "negocios":
                return pedeAprovacao ? ModulosSistema.Aprovacoes : null;
            case "itensproposta" or "secoesproposta" or "parcelasproposta" or "numeracao-propostas":
                return ModulosSistema.Propostas;
            case "pedidos" or "itenspedido" or "etapaspedido":
                return ModulosSistema.Pedidos;
            case "produtos" or "listaspreco" or "listas-preco" or "itenslistapreco":
                return ModulosSistema.Produtos;
            case "metas":
                return ModulosSistema.Metas;
            case "paineisrelatorio" or "graficosrelatorio" or "relatorios" or "paineis":
                return ModulosSistema.Relatorios;
            case "aprovacoes" or "fluxosaprovacao" or "fluxos-aprovacao" or "solicitacoesaprovacao":
                return ModulosSistema.Aprovacoes;
            case "ast":
                return ModulosSistema.Ast;
            default:
                return null;
        }
    }

    private static AcaoPermissao? AcaoDoVerbo(string metodo) => metodo.ToUpperInvariant() switch
    {
        "GET" or "HEAD" => AcaoPermissao.Ver,
        "POST" => AcaoPermissao.Criar,
        "PUT" or "PATCH" or "MERGE" => AcaoPermissao.Editar,
        "DELETE" => AcaoPermissao.Excluir,
        _ => null
    };

    // ---------------------------------------------------------------- OData
    private static RegraRota ResolverOData(string metodo, string[] seg, IQueryCollection query, long? usuarioId)
    {
        if (metodo.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase)) return RegraRota.Livre;
        if (seg.Length == 1) return RegraRota.Livre; // /odata (índice)

        var primeiro = seg[1];
        if (primeiro.StartsWith('$'))
            return primeiro.Equals("$metadata", StringComparison.OrdinalIgnoreCase) ? RegraRota.Livre : new RegraRota(TipoRegra.NaoMapeada);

        var posParen = primeiro.IndexOf('(');
        var nomeCompleto = posParen >= 0 ? primeiro[..posParen] : primeiro;
        var posArroba = nomeCompleto.IndexOf('@');
        var conjuntoNome = posArroba >= 0 ? nomeCompleto[..posArroba] : nomeCompleto;
        var sub = posArroba >= 0 ? nomeCompleto[(posArroba + 1)..] : null;
        var extras = seg.Skip(2).ToArray();

        var acaoBase = AcaoDoVerbo(metodo);
        if (acaoBase is null) return new RegraRota(TipoRegra.NaoMapeada);
        var acao = acaoBase.Value;

        // POST em ação/navegação depois da chave (Negocios(1)/Ganhar, Funis(2)/Etapas): é edição do registro,
        // exceto Renderizar (somente leitura, aceita POST ou GET).
        var ehPostDeAcao = acao == AcaoPermissao.Criar && extras.Length > 0;
        if (ehPostDeAcao)
            acao = extras[0].StartsWith("Renderizar", StringComparison.OrdinalIgnoreCase) ? AcaoPermissao.Ver : AcaoPermissao.Editar;

        // Ganhar/Perder e Reabrir negócio têm permissão própria.
        if (ehPostDeAcao && sub is null && conjuntoNome.Equals("Negocios", StringComparison.OrdinalIgnoreCase))
        {
            if (extras[0].Equals("Ganhar", StringComparison.OrdinalIgnoreCase) || extras[0].Equals("Perder", StringComparison.OrdinalIgnoreCase))
                return new RegraRota(TipoRegra.Entidade, AcaoPermissao.GanharPerder, CatalogoEntidades.Negocio);
            if (extras[0].Equals("Reabrir", StringComparison.OrdinalIgnoreCase))
                return new RegraRota(TipoRegra.Entidade, AcaoPermissao.Reabrir, CatalogoEntidades.Negocio);
        }

        // Visualizações salvas: preferências do próprio usuário.
        // Criar, alterar e excluir abas e colunas exige a permissão geral "Criar abas e alterar colunas das grades".
        if (conjuntoNome.Equals("Visualizacoes", StringComparison.OrdinalIgnoreCase))
            return acao == AcaoPermissao.Ver ? RegraRota.Livre : new RegraRota(TipoRegra.Livre, Geral: PermissaoGeral.ConfigurarGrades);
        // Solicitações de aprovação: o serviço confere se o usuário é o aprovador do nível.
        if (conjuntoNome.Equals("SolicitacoesAprovacao", StringComparison.OrdinalIgnoreCase)) return RegraRota.Livre;
        if (conjuntoNome.Equals("FluxosAprovacao", StringComparison.OrdinalIgnoreCase) && sub is not null &&
            (sub.Equals("Solicitacoes", StringComparison.OrdinalIgnoreCase)))
            return RegraRota.Livre;
        if (conjuntoNome.Equals("PermissoesPerfil", StringComparison.OrdinalIgnoreCase)) return new RegraRota(TipoRegra.SomenteAdministrador);
        if (conjuntoNome.Equals("RegistrosAlteracao", StringComparison.OrdinalIgnoreCase))
            return acao == AcaoPermissao.Ver ? new RegraRota(TipoRegra.VerComercialQualquer) : new RegraRota(TipoRegra.NaoMapeada);

        if (!Conjuntos.TryGetValue(conjuntoNome, out var conjunto))
            return new RegraRota(TipoRegra.NaoMapeada);

        // Usuários: lista de seleção (só Id/Nome/Ativo/FotoUrl) é aberta; trocar a própria senha também.
        if (conjuntoNome.Equals("Usuarios", StringComparison.OrdinalIgnoreCase))
        {
            if (acao == AcaoPermissao.Ver && sub is null && extras.Length == 0 && EhListaDeSelecaoDeUsuarios(query))
                return RegraRota.Livre;
            // Redefinir o MFA de alguém é ato do administrador.
            if (ehPostDeAcao && extras[0].Equals("RedefinirMfa", StringComparison.OrdinalIgnoreCase))
                return new RegraRota(TipoRegra.SomenteAdministrador);
            if (ehPostDeAcao && extras[0].Equals("AlterarSenha", StringComparison.OrdinalIgnoreCase) &&
                usuarioId is not null && ChaveDe(primeiro) == usuarioId)
                return RegraRota.Livre;
        }

        var ehAuxiliar = sub is not null && SubCadastrosAuxiliares.Contains($"{conjuntoNome}@{sub}");
        // Campos@Valores lê e grava ValorCampo cru: sem escopo do registro, sem validação e sem permissão por campo.
        // As telas usam api/valores-campo; a rota crua fica só para o administrador.
        if (conjuntoNome.Equals("Campos", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(sub, "Valores", StringComparison.OrdinalIgnoreCase))
            return new RegraRota(TipoRegra.SomenteAdministrador);
        if (ehAuxiliar)
            conjunto = new Conjunto(CatalogoEntidades.CadastroAuxiliar, LeituraLivre: true);
        else if (sub is not null)
            conjunto = conjunto with { Filho = true }; // Conjunto@Algo: dado filho/derivado do conjunto

        return ComGeral(Aplicar(acao, conjunto), conjuntoNome, metodo);
    }

    /// <summary>Importar planilhas e configurar etiquetas (marcadores) exigem, na escrita, a permissão geral do perfil.</summary>
    private static RegraRota ComGeral(RegraRota regra, string conjuntoNome, string metodo)
    {
        if (AcaoDoVerbo(metodo) is null or AcaoPermissao.Ver) return regra;
        if (conjuntoNome.Equals("importacoes", StringComparison.OrdinalIgnoreCase) || conjuntoNome.Equals("importacao", StringComparison.OrdinalIgnoreCase))
            return regra with { Geral = PermissaoGeral.Importar };
        if (conjuntoNome.Equals("etiquetas", StringComparison.OrdinalIgnoreCase))
            return regra with { Geral = PermissaoGeral.ConfigurarEtiquetas };
        return regra;
    }

    private static long? ChaveDe(string segmento)
    {
        var m = ChaveNumerica().Match(segmento);
        return m.Success && long.TryParse(m.Groups[1].Value, out var id) ? id : null;
    }

    /// <summary>
    /// $select só com Id, Nome, Ativo, FotoUrl, sem $expand/$apply e sem filtrar/ordenar por dado sensível.
    /// Existe porque as telas usam a lista de usuários para escolher o responsável.
    /// </summary>
    private static bool EhListaDeSelecaoDeUsuarios(IQueryCollection query)
    {
        if (!query.TryGetValue("$select", out var select) || string.IsNullOrWhiteSpace(select.ToString())) return false;
        if (query.ContainsKey("$expand") || query.ContainsKey("$apply")) return false;

        var campos = select.ToString().Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (campos.Length == 0 || !campos.All(CamposUsuarioPublicos.Contains)) return false;

        foreach (var chave in new[] { "$filter", "$orderby" })
        {
            if (!query.TryGetValue(chave, out var valor)) continue;
            var texto = valor.ToString().ToLowerInvariant();
            if (CamposUsuarioProibidosNoFiltro.Any(texto.Contains)) return false;
        }
        return true;
    }

    private static RegraRota Aplicar(AcaoPermissao acao, Conjunto c)
    {
        if (acao == AcaoPermissao.Ver)
        {
            if (c.LeituraLivre) return RegraRota.Livre;
            return new RegraRota(TipoRegra.Entidade, AcaoPermissao.Ver, c.Entidade, c.LeituraAlt);
        }

        if (c.EscritaComercial) return new RegraRota(TipoRegra.EdicaoComercial, acao);
        if (c.Filho) acao = AcaoPermissao.Editar;
        return new RegraRota(TipoRegra.Entidade, acao, c.Entidade);
    }

    // ------------------------------------------------------------------ API
    private static RegraRota ResolverApi(string metodo, string[] seg)
    {
        if (metodo.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase)) return RegraRota.Livre;
        if (seg.Length < 2) return RegraRota.Livre;

        var recurso = seg[1].ToLowerInvariant();
        // Marcar o negócio como lido (api/negocios/{id}/lido) só grava a leitura do próprio usuário: basta poder ver negócios.
        if (recurso == "negocios" && seg.Length == 4 && seg[3].Equals("lido", StringComparison.OrdinalIgnoreCase)
            && metodo.Equals("POST", StringComparison.OrdinalIgnoreCase))
            return new RegraRota(TipoRegra.Entidade, AcaoPermissao.Ver, CatalogoEntidades.Negocio);
        switch (recurso)
        {
            // Aparência: todos leem (o app se veste com a marca); só o Administrador altera.
            case "aparencia":
                return metodo.Equals("GET", StringComparison.OrdinalIgnoreCase) ? RegraRota.Livre : new RegraRota(TipoRegra.SomenteAdministrador);
            // Acesso do suporte e e-mails enviados: Administrador (a entrada do suporte é anônima e protegida pela chave da plataforma).
            case "suporte":
            case "emails-enviados":
                return new RegraRota(TipoRegra.SomenteAdministrador);
            case "mfa":          // MFA do próprio usuário (o controller só mexe no usuário logado)
            case "autenticacao": // login/refresh são anônimos; logout só precisa estar autenticado
            case "publico":      // anônimo
            case "permissoes":   // o controller decide (matriz e PUT = Administrador; catálogo e "minhas" = qualquer usuário)
            case "aprovacoes":   // caixa de aprovações: o serviço confere o aprovador
            case "idioma-conta": // idioma da conta (pt-BR, en-US, es) para a tela escolher o título dos campos
            case "fusos-horario": // lista de fusos para a tela de Configurações (dado público, sem registros)
            case "hooks":        // REST hooks (Zapier etc.): o serviço confere ver a entidade e o escopo; cada um cancela só os seus
            case "minha-agenda": // link .ics do próprio usuário
            case "ast":          // copiloto: consulta só pelo escopo do usuário; configuração = Administrador (no controller)
                return RegraRota.Livre;
            // Consulta de CNPJ (BrasilAPI) para o cadastro de cliente: exige poder ver clientes.
            case "cnpj":
                return metodo.Equals("GET", StringComparison.OrdinalIgnoreCase)
                    ? new RegraRota(TipoRegra.Entidade, AcaoPermissao.Ver, CatalogoEntidades.Cliente)
                    : new RegraRota(TipoRegra.NaoMapeada);
            case "importar-modelo-ploomes":
            case "assinatura-eletronica": // credenciais do provedor de assinatura: só o administrador
            case "lgpd": // exportar e anonimizar dados pessoais de cliente PF e contato
                return new RegraRota(TipoRegra.SomenteAdministrador);
            // Mesclar duplicados (api/mesclagem/{clientes|contatos|negocios}/...): comparar, varrer e mesclar exigem "Mesclar" na entidade.
            case "mesclagem":
                return seg.Length > 2 && ConjuntosMesclagem.TryGetValue(seg[2], out var entidadeMesclagem)
                    ? new RegraRota(TipoRegra.Entidade, AcaoPermissao.Mesclar, entidadeMesclagem)
                    : new RegraRota(TipoRegra.NaoMapeada);
            // Prefixo e próximo número das propostas: todos leem (a tela mostra o código); só o administrador muda.
            // Catálogo de campos do editor de modelos (só nomes e tipos, sem dados): qualquer usuário.
            // Modelos que o usuário pode usar (filtrados por equipe e funil no controller): qualquer usuário.
            case "modelos-documento":
                return metodo.Equals("GET", StringComparison.OrdinalIgnoreCase) ? RegraRota.Livre : new RegraRota(TipoRegra.SomenteAdministrador);
            case "campos-documento":
                return metodo.Equals("GET", StringComparison.OrdinalIgnoreCase) ? RegraRota.Livre : new RegraRota(TipoRegra.SomenteAdministrador);
            case "numeracao-propostas":
                return metodo.Equals("GET", StringComparison.OrdinalIgnoreCase) ? RegraRota.Livre : new RegraRota(TipoRegra.SomenteAdministrador);
            // Estado dos campos (ocultos/obrigatórios/bloqueados) de um registro: quem o enxerga pode consultar
            // (o controller só responde para registro visível pelos filtros globais). Testar fórmulas = só Administrador.
            case "formulas":
                // POST em estado só avalia (não grava): também livre para quem vê o registro.
                return seg.Length > 2 && seg[2].Equals("estado", StringComparison.OrdinalIgnoreCase)
                       && (metodo.Equals("GET", StringComparison.OrdinalIgnoreCase) || metodo.Equals("POST", StringComparison.OrdinalIgnoreCase))
                    ? RegraRota.Livre
                    : new RegraRota(TipoRegra.SomenteAdministrador);
        }

        if (!Conjuntos.TryGetValue(recurso, out var conjunto))
            return new RegraRota(TipoRegra.NaoMapeada);

        var acaoBase = AcaoDoVerbo(metodo);
        if (acaoBase is null) return new RegraRota(TipoRegra.NaoMapeada);
        var acao = acaoBase.Value;
        var extras = seg.Skip(2).ToArray();

        if (acao == AcaoPermissao.Criar && extras.Length > 0)
        {
            // POST de consulta é leitura só em relatórios; em api/importacoes/executar grava dados (= Criar).
            if (PostsDeLeitura.Contains(extras[^1]) && conjunto.Entidade == CatalogoEntidades.PainelRelatorio) acao = AcaoPermissao.Ver;
            else if (extras.Any(e => long.TryParse(e, out _))) acao = AcaoPermissao.Editar; // api/x/{id}/ativar, .../copiar-precos-base
        }

        // api/negocios/{id}/checklist, api/produtos/{id}/precos, api/funis/{id}/checklist-progresso: subrecurso do registro
        if (extras.Length > 1 && long.TryParse(extras[0], out _) && acao != AcaoPermissao.Ver)
            acao = AcaoPermissao.Editar;

        // Carteira do usuário (api/usuarios/{id}/carteira): só quem edita usuários vê as quantidades.
        if (recurso == "usuarios" && acao == AcaoPermissao.Ver && extras.Length > 1 && extras[1].Equals("carteira", StringComparison.OrdinalIgnoreCase))
            return new RegraRota(TipoRegra.Entidade, AcaoPermissao.Editar, CatalogoEntidades.Usuario);

        return ComGeral(Aplicar(acao, conjunto), recurso, metodo);
    }
}
