using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace AST.Comercial.Infrastructure.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    /// <summary>
    /// Usuário atual (definido pelo middleware/controller antes de salvar)
    /// </summary>
    public string UsuarioAtual { get; set; } = "Sistema";

    /// <summary>Id do usuário autenticado (claim "sub"). Nulo para sistema/automação/link público.</summary>
    public long? UsuarioIdAtual { get; set; }

    /// <summary>Nome do usuário autenticado (claim "nome"). Nulo quando não há usuário humano.</summary>
    public string? UsuarioNomeAtual { get; set; }

    /// <summary>
    /// Empresa do usuário logado (define o tenant para filtro global)
    /// </summary>
    public long EmpresaIdAtual { get; set; }

    // ---- Visibilidade por escopo (preenchida pelo TenantMiddleware) ----
    // Padrão = sem restrição: serviços de fundo (automações, polling) criam o próprio contexto e só têm tenant.

    /// <summary>Perfil do usuário da requisição. Nulo = sem usuário (anônimo/serviço de fundo).</summary>
    public PerfilUsuario? PerfilAtual { get; set; }

    /// <summary>Perfil de acesso do usuário da requisição (define a matriz de permissões).</summary>
    public long? PerfilAcessoIdAtual { get; set; }

    /// <summary>Permissões gerais do perfil da requisição (exportar, importar, etiquetas, grades). Padrão: tudo liberado.</summary>
    public PermissoesGerais PermissoesGeraisAtual { get; set; } = PermissoesGerais.Todas;

    /// <summary>Módulos desligados no perfil do usuário da requisição (a empresa é conferida à parte). Vazio = todos ligados.</summary>
    public string[] ModulosDesativadosAtual { get; set; } = [];

    /// <summary>
    /// O perfil inclui, em clientes e contatos, os ligados a negócios cujo responsável ou colaborador está no escopo
    /// (lida pelos filtros globais de Cliente e PessoaContato).
    /// </summary>
    public bool IncluirClientesDeNegocios => PermissoesGeraisAtual.ClientesDeNegociosDaEquipe;
    /// <summary>Escopo de visibilidade do usuário sobre Negócios (ResponsavelId).</summary>
    public EscopoVisibilidade EscopoNegocio { get; set; } = EscopoVisibilidade.Todos;

    /// <summary>Escopo de visibilidade do usuário sobre Atividades (ResponsavelId).</summary>
    public EscopoVisibilidade EscopoAtividade { get; set; } = EscopoVisibilidade.Todos;

    /// <summary>Escopo de visibilidade sobre Clientes (ResponsavelId; sem responsável = visível).</summary>
    public EscopoVisibilidade EscopoCliente { get; set; } = EscopoVisibilidade.Todos;

    /// <summary>Escopo de visibilidade sobre Contatos (pelo responsável do cliente; sem responsável = visível).</summary>
    public EscopoVisibilidade EscopoContato { get; set; } = EscopoVisibilidade.Todos;

    /// <summary>Escopo de visibilidade sobre Propostas (ResponsavelId; sem responsável = visível).</summary>
    public EscopoVisibilidade EscopoProposta { get; set; } = EscopoVisibilidade.Todos;

    /// <summary>Escopos de edição e exclusão por chave do catálogo (aplicados ao salvar). Vazio = sem restrição.</summary>
    public Dictionary<string, (EscopoVisibilidade Editar, EscopoVisibilidade Excluir)> EscoposEscrita { get; set; } = [];

    /// <summary>Usuários que compartilham equipe com o usuário atual (para o escopo Equipe).</summary>
    public long[] UsuariosDaEquipeAtual { get; set; } = [];

    /// <summary>
    /// Funis com acesso restrito que o usuário não pode ver: os negócios deles somem, exceto aqueles em que o
    /// usuário é responsável ou colaborador. Vazio = sem restrição (administrador, serviços de fundo).
    /// </summary>
    public long[] FunisOcultosAtual { get; set; } = [];

    /// <summary>Equipes do usuário da requisição (permissão por campo).</summary>
    public long[] EquipesAtual { get; set; } = [];

    /// <summary>Requisição de um usuário de integração (chave de API): obrigatoriedade de campos não se aplica.</summary>
    public bool IntegracaoAtual { get; set; }

    /// <summary>Chave de API (Integrações prontas) usada na requisição, se foi ela que autenticou.</summary>
    public long? ChaveApiIdAtual { get; set; }

    /// <summary>Quem acessa, para a permissão por campo. Nulo = sem usuário (serviço de fundo, link público).</summary>
    public QuemAcessa? QuemAcessaAtual => PerfilAtual is null ? null
        : new QuemAcessa(UsuarioIdAtual, EquipesAtual, PerfilAcessoIdAtual, PerfilAtual == PerfilUsuario.Administrador, IntegracaoAtual);

    // Propriedades lidas pelos filtros globais (o EF as avalia por consulta, como EmpresaIdAtual).
    public bool RestringirFunis => FunisOcultosAtual.Length > 0;
    public bool RestringirNegocios => EscopoNegocio != EscopoVisibilidade.Todos;
    public bool RestringirAtividades => EscopoAtividade != EscopoVisibilidade.Todos;
    public bool RestringirClientes => EscopoCliente != EscopoVisibilidade.Todos;
    public bool RestringirContatos => EscopoContato != EscopoVisibilidade.Todos;
    public bool RestringirPropostas => EscopoProposta != EscopoVisibilidade.Todos;
    public long?[] ResponsaveisVisiveisNegocios => ResponsaveisPara(EscopoNegocio);
    public long?[] ResponsaveisVisiveisAtividades => ResponsaveisPara(EscopoAtividade);
    public long?[] ResponsaveisVisiveisClientes => ResponsaveisPara(EscopoCliente);
    public long?[] ResponsaveisVisiveisContatos => ResponsaveisPara(EscopoContato);
    public long?[] ResponsaveisVisiveisPropostas => ResponsaveisPara(EscopoProposta);

    /// <summary>Responsáveis que um escopo alcança (vazio quando o escopo é Todos).</summary>
    public long?[] ResponsaveisPara(EscopoVisibilidade escopo)
    {
        if (UsuarioIdAtual is not { } eu) return [];
        return escopo switch
        {
            EscopoVisibilidade.Proprios => [eu],
            EscopoVisibilidade.Equipe => [eu, .. UsuariosDaEquipeAtual.Select(id => (long?)id)],
            _ => []
        };
    }

    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<ColaboradorNegocio> ColaboradoresNegocio => Set<ColaboradorNegocio>();
    public DbSet<ColaboradorCliente> ColaboradoresCliente => Set<ColaboradorCliente>();
    public DbSet<LeituraNegocio> LeiturasNegocio => Set<LeituraNegocio>();
    public DbSet<PessoaContato> PessoasContato => Set<PessoaContato>();
    public DbSet<Negocio> Negocios => Set<Negocio>();
    public DbSet<Funil> Funis => Set<Funil>();
    public DbSet<EtapaFunil> EtapasFunil => Set<EtapaFunil>();
    public DbSet<Atividade> Atividades => Set<Atividade>();
    public DbSet<Produto> Produtos => Set<Produto>();
    public DbSet<Proposta> Propostas => Set<Proposta>();
    public DbSet<ItemProposta> ItensProposta => Set<ItemProposta>();
    public DbSet<SecaoProposta> SecoesProposta => Set<SecaoProposta>();
    public DbSet<ParcelaProposta> ParcelasProposta => Set<ParcelaProposta>();
    public DbSet<NumeracaoProposta> NumeracoesProposta => Set<NumeracaoProposta>();
    public DbSet<EnvioProposta> EnviosProposta => Set<EnvioProposta>();
    public DbSet<AberturaProposta> AberturasProposta => Set<AberturaProposta>();
    public DbSet<ConfiguracaoAssinatura> ConfiguracoesAssinatura => Set<ConfiguracaoAssinatura>();
    public DbSet<EnvelopeAssinatura> EnvelopesAssinatura => Set<EnvelopeAssinatura>();
    public DbSet<SignatarioAssinatura> SignatariosAssinatura => Set<SignatarioAssinatura>();
    public DbSet<StatusNegocio> StatusNegocios => Set<StatusNegocio>();
    public DbSet<StatusCliente> StatusClientes => Set<StatusCliente>();
    public DbSet<TipoAtividade> TiposAtividade => Set<TipoAtividade>();
    public DbSet<TipoInteracao> TiposInteracao => Set<TipoInteracao>();
    public DbSet<MotivoPerda> MotivosPerda => Set<MotivoPerda>();
    public DbSet<OrigemContato> OrigensContato => Set<OrigemContato>();
    public DbSet<RamoAtividade> RamosAtividade => Set<RamoAtividade>();
    public DbSet<PorteEmpresa> PortesEmpresa => Set<PorteEmpresa>();
    public DbSet<FamiliaProduto> FamiliasProduto => Set<FamiliaProduto>();
    public DbSet<GrupoProduto> GruposProduto => Set<GrupoProduto>();
    public DbSet<GrupoParteKit> GruposParteKit => Set<GrupoParteKit>();
    public DbSet<ParteKit> PartesKit => Set<ParteKit>();
    public DbSet<ParteItem> PartesItem => Set<ParteItem>();
    public DbSet<Moeda> Moedas => Set<Moeda>();
    public DbSet<ConfiguracaoIa> ConfiguracoesIa => Set<ConfiguracaoIa>();
    public DbSet<PerfilAcesso> PerfisAcesso => Set<PerfilAcesso>();
    public DbSet<Etiqueta> Etiquetas => Set<Etiqueta>();
    public DbSet<EtiquetaRegistro> EtiquetasRegistro => Set<EtiquetaRegistro>();
    public DbSet<ChaveExternaMesclada> ChavesExternasMescladas => Set<ChaveExternaMesclada>();
    public DbSet<Localidade> Localidades => Set<Localidade>();
    public DbSet<FluxoAprovacao> FluxosAprovacao => Set<FluxoAprovacao>();
    public DbSet<FiltroFluxoAprovacao> FiltrosFluxoAprovacao => Set<FiltroFluxoAprovacao>();
    public DbSet<NivelAprovacao> NiveisAprovacao => Set<NivelAprovacao>();
    public DbSet<AprovadorNivel> AprovadoresNivel => Set<AprovadorNivel>();
    public DbSet<SolicitacaoAprovacao> SolicitacoesAprovacao => Set<SolicitacaoAprovacao>();
    public DbSet<Integracao> Integracoes => Set<Integracao>();
    public DbSet<MapeamentoCampoIntegracao> MapeamentosIntegracao => Set<MapeamentoCampoIntegracao>();
    public DbSet<FluxoIntegracao> FluxosIntegracao => Set<FluxoIntegracao>();
    public DbSet<LogIntegracao> LogsIntegracao => Set<LogIntegracao>();
    public DbSet<EtapaFluxoIntegracao> EtapasFluxoIntegracao => Set<EtapaFluxoIntegracao>();
    public DbSet<Automacao> Automacoes => Set<Automacao>();
    public DbSet<FiltroAutomacao> FiltrosAutomacao => Set<FiltroAutomacao>();
    public DbSet<AcaoAutomacao> AcoesAutomacao => Set<AcaoAutomacao>();
    public DbSet<ExecucaoAutomacao> ExecucoesAutomacao => Set<ExecucaoAutomacao>();
    public DbSet<FilaAutomacao> FilaAutomacao => Set<FilaAutomacao>();
    public DbSet<Campo> Campos => Set<Campo>();
    public DbSet<OpcaoCampo> OpcoesCampo => Set<OpcaoCampo>();
    public DbSet<RegraCampo> RegrasCampo => Set<RegraCampo>();
    public DbSet<ValorCampo> ValoresCampo => Set<ValorCampo>();
    public DbSet<ConfiguracaoCampo> ConfiguracoesCampo => Set<ConfiguracaoCampo>();
    public DbSet<ListaOpcoes> ListasOpcoes => Set<ListaOpcoes>();
    public DbSet<ItemListaOpcoes> ItensListaOpcoes => Set<ItemListaOpcoes>();
    public DbSet<ArquivoCampo> ArquivosCampo => Set<ArquivoCampo>();
    public DbSet<ConsentimentoCampo> ConsentimentosCampo => Set<ConsentimentoCampo>();
    public DbSet<Formulario> Formularios => Set<Formulario>();
    public DbSet<FormularioExterno> FormulariosExternos => Set<FormularioExterno>();
    public DbSet<CampoFormularioExterno> CamposFormularioExterno => Set<CampoFormularioExterno>();
    public DbSet<EnvioFormularioExterno> EnviosFormularioExterno => Set<EnvioFormularioExterno>();
    public DbSet<ConexaoRdStation> ConexoesRdStation => Set<ConexaoRdStation>();
    public DbSet<EventoLeadRdStation> EventosLeadRdStation => Set<EventoLeadRdStation>();
    public DbSet<ChaveApi> ChavesApi => Set<ChaveApi>();
    public DbSet<AssinaturaHook> AssinaturasHook => Set<AssinaturaHook>();
    public DbSet<EntregaHook> EntregasHook => Set<EntregaHook>();
    public DbSet<TokenAgenda> TokensAgenda => Set<TokenAgenda>();
    public DbSet<SecaoFormulario> SecoesFormulario => Set<SecaoFormulario>();
    public DbSet<CampoFormulario> CamposFormulario => Set<CampoFormulario>();
    public DbSet<ModeloDocumento> ModelosDocumento => Set<ModeloDocumento>();
    public DbSet<SecaoModelo> SecoesModelo => Set<SecaoModelo>();
    public DbSet<RegistroAlteracao> RegistrosAlteracao => Set<RegistroAlteracao>();
    public DbSet<Empresa> Empresas => Set<Empresa>();
    public DbSet<RegistroEmail> RegistrosEmail => Set<RegistroEmail>();
    public DbSet<LiberacaoSuporte> LiberacoesSuporte => Set<LiberacaoSuporte>();
    public DbSet<EventoSuporte> EventosSuporte => Set<EventoSuporte>();
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<TokenAcesso> TokensAcesso => Set<TokenAcesso>();
    public DbSet<HistoricoSenha> HistoricosSenha => Set<HistoricoSenha>();
    public DbSet<CodigoRecuperacaoMfa> CodigosRecuperacaoMfa => Set<CodigoRecuperacaoMfa>();
    public DbSet<Equipe> Equipes => Set<Equipe>();
    public DbSet<MembroEquipe> MembrosEquipe => Set<MembroEquipe>();
    public DbSet<Departamento> Departamentos => Set<Departamento>();
    public DbSet<Cargo> Cargos => Set<Cargo>();
    public DbSet<VisualizacaoSalva> VisualizacoesSalvas => Set<VisualizacaoSalva>();
    public DbSet<PermissaoPerfil> PermissoesPerfil => Set<PermissaoPerfil>();
    public DbSet<ItemNegocio> ItensNegocio => Set<ItemNegocio>();
    public DbSet<ListaPreco> ListasPreco => Set<ListaPreco>();
    public DbSet<ItemListaPreco> ItensListaPreco => Set<ItemListaPreco>();
    public DbSet<ChecklistEtapa> ChecklistsEtapa => Set<ChecklistEtapa>();
    public DbSet<ItemChecklistEtapa> ItensChecklistEtapa => Set<ItemChecklistEtapa>();
    public DbSet<RespostaChecklistNegocio> RespostasChecklistNegocio => Set<RespostaChecklistNegocio>();
    public DbSet<Meta> Metas => Set<Meta>();
    public DbSet<PainelRelatorio> PaineisRelatorio => Set<PainelRelatorio>();
    public DbSet<GraficoRelatorio> GraficosRelatorio => Set<GraficoRelatorio>();
    public DbSet<Importacao> Importacoes => Set<Importacao>();
    public DbSet<Pedido> Pedidos => Set<Pedido>();
    public DbSet<ItemPedido> ItensPedido => Set<ItemPedido>();
    public DbSet<EtapaPedido> EtapasPedido => Set<EtapaPedido>();

    /// <summary>
    /// Npgsql (timestamptz) só aceita DateTime com Kind=Utc. Todo DateTime gravado ou usado em parâmetro de consulta
    /// passa por aqui: Utc fica como está, Local é convertido e Unspecified é assumido como UTC.
    /// </summary>
    internal static DateTime ParaUtc(DateTime valor) => valor.Kind switch
    {
        DateTimeKind.Utc => valor,
        DateTimeKind.Local => valor.ToUniversalTime(),
        _ => DateTime.SpecifyKind(valor, DateTimeKind.Utc)
    };

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<ConversorUtc>();
        configurationBuilder.Properties<DateTime?>().HaveConversion<ConversorUtcNulavel>();
    }

    private sealed class ConversorUtc() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime, DateTime>(
        v => ParaUtc(v), v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

    private sealed class ConversorUtcNulavel() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTime?, DateTime?>(
        v => v.HasValue ? ParaUtc(v.Value) : v, v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

    /// <summary>Troca o parâmetro de uma expressão escrita em C# pelo parâmetro do filtro montado dinamicamente.</summary>
    private sealed class TrocaParametro(System.Linq.Expressions.ParameterExpression de, System.Linq.Expressions.ParameterExpression para)
        : System.Linq.Expressions.ExpressionVisitor
    {
        protected override System.Linq.Expressions.Expression VisitParameter(System.Linq.Expressions.ParameterExpression node)
            => node == de ? para : base.VisitParameter(node);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Nome das tabelas = nome da classe da entidade
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            entityType.SetTableName(entityType.ClrType.Name);
        }

        // Salvar todos os enums como string no banco
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                var clrType = Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
                if (clrType.IsEnum)
                {
                    property.SetProviderClrType(typeof(string));
                }
            }
        }

        // Global query filter: isolamento por empresa (multi-tenant)
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (entityType.ClrType.IsAssignableTo(typeof(EntidadeBase)) && entityType.ClrType != typeof(Empresa))
            {
                var parameter = System.Linq.Expressions.Expression.Parameter(entityType.ClrType, "e");
                var empresaIdProp = System.Linq.Expressions.Expression.Property(parameter, nameof(EntidadeBase.EmpresaId));
                var empresaIdAtual = System.Linq.Expressions.Expression.Property(
                    System.Linq.Expressions.Expression.Constant(this), nameof(EmpresaIdAtual));
                var ativoProp = System.Linq.Expressions.Expression.Property(parameter, nameof(EntidadeBase.Ativo));

                var filtroEmpresa = System.Linq.Expressions.Expression.Equal(empresaIdProp, empresaIdAtual);
                var filtroAtivo = System.Linq.Expressions.Expression.Equal(ativoProp, System.Linq.Expressions.Expression.Constant(true));
                var filtroCompleto = System.Linq.Expressions.Expression.AndAlso(filtroEmpresa, filtroAtivo);

                // O usuário de automação da empresa é técnico: fora de listas, buscas e escolhas (leituras diretas usam IgnoreQueryFilters).
                if (entityType.ClrType == typeof(Usuario))
                    filtroCompleto = System.Linq.Expressions.Expression.AndAlso(filtroCompleto,
                        System.Linq.Expressions.Expression.Not(System.Linq.Expressions.Expression.Property(parameter, nameof(Usuario.UsuarioAutomacao))));
                // Visibilidade por dono (escopo Próprios/Equipe) para as entidades que têm ResponsavelId.
                // Negócios, clientes e contatos (pelo cliente) também alcançam quem é colaborador.
                if (entityType.ClrType == typeof(Negocio))
                {
                    filtroCompleto = AdicionarVisibilidade(filtroCompleto, parameter, nameof(RestringirNegocios), nameof(ResponsaveisVisiveisNegocios),
                        caminhoColaboradores: [nameof(Negocio.Colaboradores)]);
                    // Funil restrito: só os negócios em que o usuário é responsável ou colaborador.
                    System.Linq.Expressions.Expression<Func<Negocio, bool>> funilVisivel = n =>
                        !RestringirFunis || !FunisOcultosAtual.Contains(n.FunilId)
                        || n.ResponsavelId == UsuarioIdAtual || n.Colaboradores.Any(c => (long?)c.UsuarioId == UsuarioIdAtual);
                    filtroCompleto = System.Linq.Expressions.Expression.AndAlso(filtroCompleto,
                        new TrocaParametro(funilVisivel.Parameters[0], parameter).Visit(funilVisivel.Body));
                }
                else if (entityType.ClrType == typeof(Atividade))
                    filtroCompleto = AdicionarVisibilidade(filtroCompleto, parameter, nameof(RestringirAtividades), nameof(ResponsaveisVisiveisAtividades));
                else if (entityType.ClrType == typeof(Cliente))
                {
                    // Opção do perfil: também enxerga os clientes de negócios cujo responsável ou colaborador está no escopo (EXISTS).
                    System.Linq.Expressions.Expression<Func<Cliente, bool>> viaNegocios = c => IncluirClientesDeNegocios
                        && c.Negocios.Any(n => Enumerable.Contains(ResponsaveisVisiveisClientes, n.ResponsavelId)
                            || n.Colaboradores.Any(co => Enumerable.Contains(ResponsaveisVisiveisClientes, (long?)co.UsuarioId)));
                    filtroCompleto = AdicionarVisibilidade(filtroCompleto, parameter, nameof(RestringirClientes), nameof(ResponsaveisVisiveisClientes),
                        semDonoVisivel: true, caminhoColaboradores: [nameof(Cliente.Colaboradores)],
                        viaNegocios: new TrocaParametro(viaNegocios.Parameters[0], parameter).Visit(viaNegocios.Body));
                }
                else if (entityType.ClrType == typeof(Proposta))
                    filtroCompleto = AdicionarVisibilidade(filtroCompleto, parameter, nameof(RestringirPropostas), nameof(ResponsaveisVisiveisPropostas),
                        semDonoVisivel: true);
                else if (entityType.ClrType == typeof(PessoaContato))
                {
                    System.Linq.Expressions.Expression<Func<PessoaContato, bool>> viaNegocios = p => IncluirClientesDeNegocios
                        && p.Cliente.Negocios.Any(n => Enumerable.Contains(ResponsaveisVisiveisContatos, n.ResponsavelId)
                            || n.Colaboradores.Any(co => Enumerable.Contains(ResponsaveisVisiveisContatos, (long?)co.UsuarioId)));
                    filtroCompleto = AdicionarVisibilidade(filtroCompleto, parameter, nameof(RestringirContatos), nameof(ResponsaveisVisiveisContatos),
                        semDonoVisivel: true, caminhoDono: [nameof(PessoaContato.Cliente), nameof(Cliente.ResponsavelId)],
                        caminhoColaboradores: [nameof(PessoaContato.Cliente), nameof(Cliente.Colaboradores)],
                        viaNegocios: new TrocaParametro(viaNegocios.Parameters[0], parameter).Visit(viaNegocios.Body));
                }

                var lambda = System.Linq.Expressions.Expression.Lambda(filtroCompleto, parameter);
                entityType.SetQueryFilter(lambda);
            }
        }
    }

    /// <summary>
    /// filtro AND (!restringir OR [dono == null OR] responsaveisVisiveis.Contains(dono)).
    /// O dono é e.ResponsavelId, ou o caminho informado (ex.: e.Cliente.ResponsavelId).
    /// </summary>
    private System.Linq.Expressions.BinaryExpression AdicionarVisibilidade(
        System.Linq.Expressions.Expression filtroBase, System.Linq.Expressions.ParameterExpression e,
        string propRestringir, string propLista, bool semDonoVisivel = false, string[]? caminhoDono = null,
        string[]? caminhoColaboradores = null, System.Linq.Expressions.Expression? viaNegocios = null)
    {
        var ctx = System.Linq.Expressions.Expression.Constant(this);
        var restringir = System.Linq.Expressions.Expression.Property(ctx, propRestringir);
        var lista = System.Linq.Expressions.Expression.Property(ctx, propLista);
        System.Linq.Expressions.Expression responsavel = e;
        foreach (var parte in caminhoDono ?? ["ResponsavelId"])
            responsavel = System.Linq.Expressions.Expression.Property(responsavel, parte);
        System.Linq.Expressions.Expression alcancado = System.Linq.Expressions.Expression.Call(
            typeof(Enumerable), nameof(Enumerable.Contains), [typeof(long?)], lista, responsavel);

        // OR colaboradores.Any(c => lista.Contains((long?)c.UsuarioId))
        if (caminhoColaboradores is not null)
        {
            System.Linq.Expressions.Expression colecao = e;
            foreach (var parte in caminhoColaboradores)
                colecao = System.Linq.Expressions.Expression.Property(colecao, parte);
            var tipoItem = colecao.Type.GetGenericArguments()[0];
            var c = System.Linq.Expressions.Expression.Parameter(tipoItem, "c");
            var usuario = System.Linq.Expressions.Expression.Convert(System.Linq.Expressions.Expression.Property(c, "UsuarioId"), typeof(long?));
            var contem = System.Linq.Expressions.Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), [typeof(long?)], lista, usuario);
            var algum = System.Linq.Expressions.Expression.Call(typeof(Enumerable), nameof(Enumerable.Any), [tipoItem], colecao,
                System.Linq.Expressions.Expression.Lambda(contem, c));
            alcancado = System.Linq.Expressions.Expression.OrElse(alcancado, algum);
        }

        // OR o registro está ligado a um negócio do escopo (opção do perfil)
        if (viaNegocios is not null)
            alcancado = System.Linq.Expressions.Expression.OrElse(alcancado, viaNegocios);

        if (semDonoVisivel)
            alcancado = System.Linq.Expressions.Expression.OrElse(
                System.Linq.Expressions.Expression.Equal(responsavel, System.Linq.Expressions.Expression.Constant(null, typeof(long?))),
                alcancado);
        var visivel = System.Linq.Expressions.Expression.OrElse(System.Linq.Expressions.Expression.Not(restringir), alcancado);
        return System.Linq.Expressions.Expression.AndAlso(filtroBase, visivel);
    }

    /// <summary>
    /// Escopos de edição e exclusão: o usuário só altera ou exclui (inclusive inativando) registros cujo dono
    /// está no escopo da ação. Sem usuário (serviço de fundo) ou Administrador: sem restrição.
    /// </summary>
    private async Task ValidarEscoposEscritaAsync(CancellationToken ct)
    {
        if (PerfilAtual is null || PerfilAtual == PerfilUsuario.Administrador || EscoposEscrita.Count == 0) return;

        foreach (var entry in ChangeTracker.Entries<EntidadeBase>().ToList())
        {
            if (entry.State is not (EntityState.Modified or EntityState.Deleted)) continue;
            var chave = entry.Entity switch
            {
                Negocio => Domain.Autorizacao.CatalogoEntidades.Negocio,
                Atividade => Domain.Autorizacao.CatalogoEntidades.Atividade,
                Cliente => Domain.Autorizacao.CatalogoEntidades.Cliente,
                PessoaContato => Domain.Autorizacao.CatalogoEntidades.PessoaContato,
                Proposta => Domain.Autorizacao.CatalogoEntidades.Proposta,
                _ => null,
            };
            if (chave is null || !EscoposEscrita.TryGetValue(chave, out var escopos)) continue;

            var exclusao = entry.State == EntityState.Deleted
                || (entry.Property(nameof(EntidadeBase.Ativo)).OriginalValue is true && !entry.Entity.Ativo);
            var escopo = exclusao ? escopos.Excluir : escopos.Editar;
            if (escopo == EscopoVisibilidade.Todos) continue;

            long? dono;
            var semDonoLiberado = true;
            if (entry.Entity is PessoaContato)
            {
                var clienteId = (long)entry.Property(nameof(PessoaContato.ClienteId)).OriginalValue!;
                dono = await Clientes.IgnoreQueryFilters().Where(c => c.Id == clienteId).Select(c => c.ResponsavelId).FirstOrDefaultAsync(ct);
            }
            else
            {
                dono = (long?)entry.Property("ResponsavelId").OriginalValue;
                semDonoLiberado = entry.Entity is Cliente or Proposta;
            }

            var usuariosNoAlcance = ResponsaveisPara(escopo);
            if (dono is null ? semDonoLiberado : usuariosNoAlcance.Contains(dono)) continue;
            if (await EhColaboradorNoAlcanceAsync(entry, usuariosNoAlcance, ct)) continue;

            var rotulo = Domain.Autorizacao.CatalogoEntidades.Todas.FirstOrDefault(x => x.Chave == chave)?.Rotulo.ToLowerInvariant() ?? "registros";
            var comColaboracao = entry.Entity is Negocio or Cliente or PessoaContato;
            var alcance = escopo == EscopoVisibilidade.Equipe ? "seus ou da sua equipe"
                : comColaboracao ? "sob sua responsabilidade ou colaboração" : "sob sua responsabilidade";
            throw new Application.AcessoNegadoException(
                $"Seu perfil só pode {(exclusao ? "excluir" : "editar")} {rotulo} {alcance}.");
        }
    }

    /// <summary>
    /// Chaves estrangeiras gravadas (novas ou alteradas) precisam apontar para registros da empresa atual
    /// ou do catálogo global (EmpresaId 0, ex.: moedas). Os filtros globais isolam as leituras, mas sozinhos
    /// não impedem gravar, por exemplo, um negócio com o ClienteId de outra empresa.
    /// </summary>
    private async Task ValidarReferenciasDaEmpresaAsync(CancellationToken ct)
    {
        if (EmpresaIdAtual == 0) return;

        var pendentes = new Dictionary<Type, (HashSet<long> Ids, string Campo)>();
        foreach (var entry in ChangeTracker.Entries<EntidadeBase>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified)) continue;
            foreach (var fk in entry.Metadata.GetForeignKeys())
            {
                var principal = fk.PrincipalEntityType.ClrType;
                if (principal == typeof(Empresa) || !typeof(EntidadeBase).IsAssignableFrom(principal)) continue;
                if (fk.Properties.Count != 1 || fk.PrincipalKey.Properties[0].Name != nameof(EntidadeBase.Id)) continue;

                var propriedade = entry.Property(fk.Properties[0].Name);
                if (entry.State == EntityState.Modified && !propriedade.IsModified) continue;
                // Id temporário (principal criado nesta mesma gravação) é negativo: não há o que conferir.
                if (propriedade.CurrentValue is not long id || id <= 0) continue;

                if (!pendentes.TryGetValue(principal, out var p))
                    pendentes[principal] = p = (new HashSet<long>(), fk.Properties[0].Name);
                p.Ids.Add(id);
            }
        }

        foreach (var (tipo, (ids, campo)) in pendentes)
        {
            var metodo = typeof(AppDbContext).GetMethod(nameof(ContarDaEmpresaAsync), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .MakeGenericMethod(tipo);
            var encontrados = await (Task<int>)metodo.Invoke(this, [ids, ct])!;
            if (encontrados != ids.Count)
                throw new Application.RegraNegocioException($"O registro informado em \"{campo}\" não existe.");
        }
    }

    private Task<int> ContarDaEmpresaAsync<T>(HashSet<long> ids, CancellationToken ct) where T : EntidadeBase
        => Set<T>().IgnoreQueryFilters().CountAsync(e => ids.Contains(e.Id) && (e.EmpresaId == EmpresaIdAtual || e.EmpresaId == 0), ct);

    /// <summary>
    /// Negócio, cliente ou contato (pelo cliente) em que algum colaborador está no alcance do escopo.
    /// Vale a colaboração já gravada, não a que está sendo alterada nesta mesma gravação.
    /// </summary>
    private async Task<bool> EhColaboradorNoAlcanceAsync(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<EntidadeBase> entry, long?[] alcance, CancellationToken ct)
    {
        var usuarios = alcance.Where(u => u.HasValue).Select(u => u!.Value).ToArray();
        if (usuarios.Length == 0) return false;
        return entry.Entity switch
        {
            Negocio n => await ColaboradoresNegocio.AnyAsync(c => c.NegocioId == n.Id && usuarios.Contains(c.UsuarioId), ct),
            Cliente cl => await ColaboradoresCliente.AnyAsync(c => c.ClienteId == cl.Id && usuarios.Contains(c.UsuarioId), ct),
            PessoaContato => await ColaboradorDoClienteAsync((long)entry.Property(nameof(PessoaContato.ClienteId)).OriginalValue!),
            _ => false,
        };

        Task<bool> ColaboradorDoClienteAsync(long clienteId)
            => ColaboradoresCliente.AnyAsync(c => c.ClienteId == clienteId && usuarios.Contains(c.UsuarioId), ct);
    }

    /// <summary>Entidade de um registro que aceita campos (personalizados e regras); null para as demais.</summary>
    private static EntidadeAlvo? AlvoDe(object e) => e switch
    {
        Cliente => Domain.Entidades.EntidadeAlvo.Cliente,
        Negocio => Domain.Entidades.EntidadeAlvo.Negocio,
        PessoaContato => Domain.Entidades.EntidadeAlvo.PessoaContato,
        Produto => Domain.Entidades.EntidadeAlvo.Produto,
        Proposta => Domain.Entidades.EntidadeAlvo.Proposta,
        Atividade => Domain.Entidades.EntidadeAlvo.Atividade,
        _ => null,
    };

    /// <summary>
    /// Regras dos campos do sistema (nativos) em gravações feitas por um usuário (não vale para integração):
    /// - "Editável por": alterar a propriedade sem estar na lista é recusado;
    /// - bloqueio por fórmula, avaliado com os dados gravados (antes da mudança);
    /// - obrigatório fixo: exigido ao criar e ao apagar o valor (registro antigo sem o valor continua editável);
    /// - obrigatório por fórmula: avaliado com os dados novos em toda alteração.
    /// Gravações sem usuário (automações, serviços de fundo) não passam por aqui.
    /// </summary>
    private async Task ValidarRegrasCamposNativosAsync(CancellationToken ct)
    {
        if (PerfilAtual is null || recalculandoFormulas || IntegracaoAtual) return;
        var entradas = ChangeTracker.Entries<EntidadeBase>()
            .Where(e => e.State is EntityState.Modified or EntityState.Added && e.Entity.Ativo && AlvoDe(e.Entity) is not null)
            .ToList();
        if (entradas.Count == 0) return;
        var quem = QuemAcessaAtual;

        foreach (var grupo in entradas.GroupBy(e => AlvoDe(e.Entity)!.Value))
        {
            var alvo = grupo.Key;
            var comRegraCampo = (await RegrasCampo.IgnoreQueryFilters().AsNoTracking()
                    .Where(r => r.EmpresaId == EmpresaIdAtual && r.Ativo && r.Campo.EntidadeAlvo == alvo)
                    .Select(r => r.CampoId).Distinct().ToListAsync(ct)).ToHashSet();
            var regras = (await Campos.IgnoreQueryFilters().AsNoTracking()
                    .Where(c => c.EmpresaId == EmpresaIdAtual && c.Ativo && c.Nativo && c.EntidadeAlvo == alvo)
                    .ToListAsync(ct))
                .Where(c => c.Obrigatorio || c.FormulaSomenteLeitura != null || c.FormulaObrigatoriedade != null
                            || comRegraCampo.Contains(c.Id) || PermissoesCampo.TemRestricao(c))
                .ToList();
            if (regras.Count == 0) continue;
            var avaliador = new Formulas.AvaliadorCondicoesCampo(this);

            foreach (var entry in grupo)
            {
                if (entry.State == EntityState.Added)
                {
                    foreach (var r in regras.Where(r => r.Obrigatorio && PermissoesCampo.ExigidoPara(r, quem) && PermissoesCampo.PodeEditar(r, quem)))
                        if (Vazio(entry.Properties.FirstOrDefault(p => p.Metadata.Name == NomePropriedade(r, alvo))))
                            throw new Application.RegraNegocioException($"Preencha o campo \"{r.Nome}\".");
                    continue;
                }

                var id = entry.Entity.Id;
                var mudadas = entry.Properties
                    .Where(p => p.IsModified && !Equals(p.OriginalValue, p.CurrentValue))
                    .ToDictionary(p => p.Metadata.Name, p => p.CurrentValue);
                if (mudadas.Count == 0) continue;

                var semPermissao = regras.FirstOrDefault(r => mudadas.ContainsKey(NomePropriedade(r, alvo)) && !PermissoesCampo.PodeEditar(r, quem));
                if (semPermissao is not null)
                    throw new Application.AcessoNegadoException($"Você não pode editar o campo \"{semPermissao.Nome}\".");

                if (regras.Any(r => (r.FormulaSomenteLeitura != null || comRegraCampo.Contains(r.Id)) && mudadas.ContainsKey(NomePropriedade(r, alvo))))
                {
                    var antes = await avaliador.AvaliarAsync(alvo, id, EmpresaIdAtual, ct);
                    var bloqueado = regras.FirstOrDefault(r => (r.FormulaSomenteLeitura != null || comRegraCampo.Contains(r.Id))
                        && mudadas.ContainsKey(NomePropriedade(r, alvo)) && antes.TryGetValue(r.Chave, out var est) && est.Bloqueado);
                    if (bloqueado is not null)
                        throw new Application.RegraNegocioException($"O campo \"{bloqueado.Nome}\" está bloqueado para edição neste registro.");
                }

                // Obrigatório fixo só quando a própria propriedade foi apagada; por fórmula, em qualquer alteração.
                var aChecar = regras.Where(r => r.FormulaObrigatoriedade != null || comRegraCampo.Contains(r.Id) || (r.Obrigatorio && mudadas.ContainsKey(NomePropriedade(r, alvo)))).ToList();
                if (aChecar.Count == 0) continue;
                var depois = await avaliador.AvaliarAsync(alvo, id, EmpresaIdAtual, ct, new Formulas.ValoresEmEdicao(mudadas));
                foreach (var r in aChecar)
                {
                    if (!depois.TryGetValue(r.Chave, out var est)) continue;
                    var exigido = mudadas.ContainsKey(NomePropriedade(r, alvo)) ? est.Obrigatorio : est.ObrigatorioPorRegra;
                    if (!exigido) continue;
                    if (Vazio(entry.Properties.FirstOrDefault(p => p.Metadata.Name == NomePropriedade(r, alvo))))
                        throw new Application.RegraNegocioException($"Preencha o campo \"{r.Nome}\".");
                }
            }
        }

        static string NomePropriedade(Campo c, EntidadeAlvo alvo) => ContextoFormula.Apelido(c.Chave, alvo);
        static bool Vazio(Microsoft.EntityFrameworkCore.ChangeTracking.PropertyEntry? p)
            => p is not null && (p.CurrentValue is null || p.CurrentValue is string s && s.Trim().Length == 0);
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        await ValidarEscoposEscritaAsync(cancellationToken);
        await ValidarRegrasCamposNativosAsync(cancellationToken);
        await ValidarReferenciasDaEmpresaAsync(cancellationToken);

        // Atualizar timestamps
        foreach (var entry in ChangeTracker.Entries<EntidadeBase>())
        {
            if (entry.State == EntityState.Modified)
                entry.Entity.AtualizadoEm = DateTime.UtcNow;
        }

        // Entrada na etapa: ao criar e a cada troca de etapa, por qualquer caminho (tela, OData, automação, remanejamento).
        foreach (var entry in ChangeTracker.Entries<Negocio>())
        {
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.EtapaDesde == default) entry.Entity.EtapaDesde = DateTime.UtcNow;
            }
            else if (entry.State == EntityState.Modified)
            {
                var etapa = entry.Property(n => n.EtapaId);
                if (etapa.IsModified && !Equals(etapa.OriginalValue, etapa.CurrentValue) && !entry.Property(n => n.EtapaDesde).IsModified)
                    entry.Entity.EtapaDesde = DateTime.UtcNow;
            }
        }

        // Agrupar alterações por entidade raiz
        var alteracoesPorRaiz = new Dictionary<(EntidadeAlvo, long), List<object>>();
        var estadosRaiz = new Dictionary<(EntidadeAlvo, long), EntityState>();

        foreach (var entry in ChangeTracker.Entries<EntidadeBase>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
                continue;

            var (entidadeAlvo, registroId) = ResolverRaiz(entry.Entity);
            if (entidadeAlvo is null) continue;

            var chave = (entidadeAlvo.Value, registroId);

            if (!alteracoesPorRaiz.ContainsKey(chave))
            {
                alteracoesPorRaiz[chave] = [];
                estadosRaiz[chave] = entry.State;
            }

            // A entidade raiz define o estado principal do log
            if (EhEntidadeRaiz(entry.Entity))
                estadosRaiz[chave] = entry.State;

            alteracoesPorRaiz[chave].Add(entry.Entity);
        }

        // Gerar um RegistroAlteracao por entidade raiz
        var registros = new List<RegistroAlteracao>();
        var criadosSemId = new List<(RegistroAlteracao Registro, EntidadeBase Raiz, List<object> Entidades)>();
        foreach (var (chave, entidades) in alteracoesPorRaiz)
        {
            var (entidadeAlvo, registroId) = chave;
            var estado = estadosRaiz[chave];
            var raiz = entidades.FirstOrDefault(e => EhEntidadeRaiz((EntidadeBase)e)) as EntidadeBase;

            string acao = estado switch
            {
                EntityState.Added => "Criacao",
                EntityState.Modified => "Alteracao",
                EntityState.Deleted => "Exclusao",
                _ => "Alteracao"
            };

            // Snapshot antes (valores originais dos campos modificados na raiz)
            string? dadosAntes = null;
            string? dadosDepois = null;

            if (raiz is not null)
            {
                var entryRaiz = Entry(raiz);
                if (estado == EntityState.Modified || estado == EntityState.Deleted)
                    dadosAntes = SerializarValoresOriginais(entryRaiz);

                if (estado != EntityState.Deleted)
                    dadosDepois = SerializarSnapshotCompleto(raiz, entidades);
            }
            else
            {
                // Alteração apenas em filhas (ex: ValorCampo alterado sem alterar a raiz)
                dadosDepois = JsonSerializer.Serialize(entidades.Select(Escalares).ToList(), SerializerOpcoes);
            }

            var empresaDoRegistro = raiz?.EmpresaId > 0 ? raiz.EmpresaId
                : (entidades.OfType<EntidadeBase>().FirstOrDefault(e => e.EmpresaId > 0)?.EmpresaId
                    ?? (EmpresaIdAtual > 0 ? EmpresaIdAtual : (long?)null));

            var registro = new RegistroAlteracao
            {
                EmpresaId = empresaDoRegistro,
                UsuarioId = UsuarioIdAtual,
                UsuarioNome = UsuarioNomeAtual,
                Usuario = UsuarioAtual,
                Acao = acao,
                EntidadeAlvo = entidadeAlvo,
                RegistroId = registroId,
                Titulo = raiz is not null ? ObterTitulo(raiz) : null,
                NegocioId = NegocioDoRegistro(entidades),
                DadosAntes = dadosAntes,
                DadosDepois = dadosDepois
            };
            registros.Add(registro);

            // Criação: o Id real só existe depois do INSERT; ajustado logo após o primeiro SaveChanges
            if (estado == EntityState.Added && raiz is not null)
                criadosSemId.Add((registro, raiz, entidades));
        }

        if (registros.Count > 0)
            RegistrosAlteracao.AddRange(registros);

        // Registros de auditoria criados fora do auditor (ex.: motor de automação) herdam o contexto atual
        foreach (var r in ChangeTracker.Entries<RegistroAlteracao>().Where(e => e.State == EntityState.Added).Select(e => e.Entity))
        {
            r.EmpresaId ??= EmpresaIdAtual > 0 ? EmpresaIdAtual : null;
            r.UsuarioId ??= UsuarioIdAtual;
            r.UsuarioNome ??= UsuarioNomeAtual;
            // Interações e registros de automação de negócio também contam para o "não lido".
            if (r.NegocioId is null && r.EntidadeAlvo == Domain.Entidades.EntidadeAlvo.Negocio && r.RegistroId > 0
                && r.Acao is "Interacao" or "AutomacaoExecutada")
                r.NegocioId = r.RegistroId;
        }

        NormalizarDatasParaUtc();

        // Registros que podem ter campos calculados por fórmula (o Id dos novos só existe depois do INSERT).
        var paraRecalcular = recalculandoFormulas ? [] : ColetarParaRecalcular();

        var linhas = await base.SaveChangesAsync(cancellationToken);

        if (criadosSemId.Count > 0)
        {
            foreach (var (registro, raiz, entidades) in criadosSemId)
            {
                registro.RegistroId = raiz.Id;
                if (raiz is Negocio) registro.NegocioId = raiz.Id;
                registro.DadosDepois = SerializarSnapshotCompleto(raiz, entidades);
            }
            await base.SaveChangesAsync(cancellationToken);
        }

        if (paraRecalcular.Count > 0) await RecalcularFormulasAsync(paraRecalcular, cancellationToken);

        return linhas;
    }

    private bool recalculandoFormulas;

    /// <summary>Registros salvos (ou com valores de campos salvos) das entidades que aceitam campos personalizados.</summary>
    private List<(EntidadeAlvo Alvo, Func<long> Id, Func<long> Empresa)> ColetarParaRecalcular()
    {
        var lista = new List<(EntidadeAlvo, Func<long>, Func<long>)>();
        foreach (var entry in ChangeTracker.Entries<EntidadeBase>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified)) continue;
            var e = entry.Entity;
            if (e is ValorCampo vc)
            {
                if (Formulas.RecalculadorFormulas.Entidades.Contains(vc.EntidadeAlvo))
                    lista.Add((vc.EntidadeAlvo, () => vc.RegistroId, () => vc.EmpresaId));
                continue;
            }
            EntidadeAlvo? alvo = e switch
            {
                Cliente => Domain.Entidades.EntidadeAlvo.Cliente,
                Negocio => Domain.Entidades.EntidadeAlvo.Negocio,
                PessoaContato => Domain.Entidades.EntidadeAlvo.PessoaContato,
                Produto => Domain.Entidades.EntidadeAlvo.Produto,
                Proposta => Domain.Entidades.EntidadeAlvo.Proposta,
                Atividade => Domain.Entidades.EntidadeAlvo.Atividade,
                Usuario => Domain.Entidades.EntidadeAlvo.Usuario,
                Equipe => Domain.Entidades.EntidadeAlvo.Equipe,
                _ => null,
            };
            if (alvo is not null && e.Ativo) lista.Add((alvo.Value, () => e.Id, () => e.EmpresaId));
        }
        return lista;
    }

    /// <summary>
    /// Recalcula as fórmulas dos registros recém-salvos. A gravação do usuário já foi concluída: uma falha aqui
    /// não desfaz o que ele salvou (só deixa os campos calculados como estavam).
    /// </summary>
    private async Task RecalcularFormulasAsync(List<(EntidadeAlvo Alvo, Func<long> Id, Func<long> Empresa)> itens, CancellationToken ct)
    {
        recalculandoFormulas = true;
        try
        {
            foreach (var grupo in itens.Select(i => (i.Alvo, Id: i.Id(), Empresa: i.Empresa()))
                         .Where(i => i.Id > 0 && i.Empresa > 0)
                         .GroupBy(i => (i.Alvo, i.Empresa)))
            {
                await new Formulas.RecalculadorFormulas(this)
                    .RecalcularAsync(grupo.Key.Alvo, grupo.Key.Empresa, grupo.Select(g => g.Id).ToList(), ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Microsoft.EntityFrameworkCore.Infrastructure.AccessorExtensions.GetService<Microsoft.Extensions.Logging.ILoggerFactory>(this)
                ?.CreateLogger("AST.Comercial.Formulas")
                .LogWarning(ex, "Falha ao recalcular fórmulas");
        }
        finally
        {
            recalculandoFormulas = false;
        }
    }

    /// <summary>Cinto e suspensório: normaliza qualquer DateTime pendente de gravação para UTC.</summary>
    private void NormalizarDatasParaUtc()
    {
        foreach (var entry in ChangeTracker.Entries().Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            foreach (var prop in entry.Properties)
            {
                if (prop.Metadata.ClrType == typeof(DateTime) && prop.CurrentValue is DateTime dt && dt.Kind != DateTimeKind.Utc)
                    prop.CurrentValue = ParaUtc(dt);
                else if (prop.Metadata.ClrType == typeof(DateTime?) && prop.CurrentValue is DateTime dtn && dtn.Kind != DateTimeKind.Utc)
                    prop.CurrentValue = ParaUtc(dtn);
            }
        }
    }

    private static readonly JsonSerializerOptions SerializerOpcoes = new()
    {
        WriteIndented = true,
        ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles
    };

    private static bool EhEntidadeRaiz(object entidade)
        => entidade is Cliente or PessoaContato or Negocio or Funil or EtapaFunil or Atividade or Produto or Campo or Empresa or Usuario or Equipe or Departamento or Cargo;

    /// <summary>
    /// Resolve qual é a entidade raiz e seu Id.
    /// Entidades filhas apontam para a raiz via RegistroId/NegocioId.
    /// </summary>
    private static (EntidadeAlvo?, long) ResolverRaiz(EntidadeBase entidade) => entidade switch
    {
        Cliente c => (Domain.Entidades.EntidadeAlvo.Cliente, c.Id),
        PessoaContato pc => (Domain.Entidades.EntidadeAlvo.PessoaContato, pc.Id),
        Negocio n => (Domain.Entidades.EntidadeAlvo.Negocio, n.Id),
        Funil f => (Domain.Entidades.EntidadeAlvo.Funil, f.Id),
        EtapaFunil e => (Domain.Entidades.EntidadeAlvo.EtapaFunil, e.Id),
        Atividade a => (Domain.Entidades.EntidadeAlvo.Atividade, a.Id),
        Produto p => (Domain.Entidades.EntidadeAlvo.Produto, p.Id),
        Empresa em => (Domain.Entidades.EntidadeAlvo.Empresa, em.Id),
        Usuario u => (Domain.Entidades.EntidadeAlvo.Usuario, u.Id),
        Equipe eq => (Domain.Entidades.EntidadeAlvo.Equipe, eq.Id),
        Departamento d => (Domain.Entidades.EntidadeAlvo.Departamento, d.Id),
        Cargo ca => (Domain.Entidades.EntidadeAlvo.Cargo, ca.Id),
        MembroEquipe me => (Domain.Entidades.EntidadeAlvo.Equipe, me.EquipeId),
        Campo c => (c.EntidadeAlvo, c.Id),
        ValorCampo v => (v.EntidadeAlvo, v.RegistroId),
        Proposta pr => (Domain.Entidades.EntidadeAlvo.Negocio, pr.NegocioId ?? pr.Id),
        ItemProposta ip => (Domain.Entidades.EntidadeAlvo.Negocio, ip.PropostaId),
        OpcaoCampo => (null, 0),
        RegraCampo => (null, 0),
        _ => (null, 0)
    };

    /// <summary>Negócio a que as alterações agrupadas pertencem (o negócio, sua proposta, atividade ou valor de campo), se houver.</summary>
    private static long? NegocioDoRegistro(List<object> entidades)
    {
        foreach (var e in entidades)
        {
            long? id = e switch
            {
                Negocio n => n.Id,
                Proposta p => p.NegocioId,
                Atividade a => a.NegocioId,
                ValorCampo v when v.EntidadeAlvo == Domain.Entidades.EntidadeAlvo.Negocio => v.RegistroId,
                _ => null,
            };
            if (id is > 0) return id;
        }
        return null;
    }
    private static string? ObterTitulo(EntidadeBase entidade) => entidade switch
    {
        Cliente c => c.Nome,
        PessoaContato pc => pc.Nome,
        Negocio n => n.Titulo,
        Funil f => f.Nome,
        EtapaFunil e => e.Nome,
        Atividade a => a.Titulo,
        Produto p => p.Nome,
        Campo c => c.Nome,
        Empresa em => em.Nome,
        Usuario u => u.Nome,
        Equipe eq => eq.Nome,
        Departamento d => d.Nome,
        Cargo ca => ca.Nome,
        _ => null
    };

    /// <summary>
    /// Propriedades que nunca vão para o log de auditoria: segredos (hash de senha, tokens) e qualquer coisa
    /// marcada com [IgnoreDataMember] (ex.: Usuario.SenhaHash/TokenIntegracao). O System.Text.Json NÃO respeita
    /// IgnoreDataMember, por isso o snapshot é montado a partir das propriedades escalares do EF, filtradas aqui.
    /// </summary>
    private static bool PropriedadeSensivel(Microsoft.EntityFrameworkCore.Metadata.IProperty p)
        => p.PropertyInfo?.IsDefined(typeof(System.Runtime.Serialization.IgnoreDataMemberAttribute), true) == true
           || p.Name is "SenhaHash" or "TokenIntegracao" or "Token" or "RefreshToken" or "ChaveApi";

    private static object? ValorParaLog(object? v) => v is Enum e ? e.ToString() : v;

    /// <summary>Valores escalares atuais da entidade (sem navegações e sem campos sensíveis).</summary>
    private Dictionary<string, object?> Escalares(object entidade)
    {
        var entry = Entry(entidade);
        var valores = new Dictionary<string, object?>();
        foreach (var prop in entry.Properties)
        {
            if (PropriedadeSensivel(prop.Metadata)) continue;
            valores[prop.Metadata.Name] = ValorParaLog(prop.CurrentValue);
        }
        return valores;
    }

    private string SerializarSnapshotCompleto(EntidadeBase raiz, List<object> entidades)
    {
        var relacionados = entidades.Where(e => e != raiz).ToList();
        if (relacionados.Count == 0)
            return JsonSerializer.Serialize(Escalares(raiz), SerializerOpcoes);

        var snapshot = new Dictionary<string, object?>
        {
            ["Entidade"] = Escalares(raiz),
            ["Relacionados"] = relacionados.Select(Escalares).ToList()
        };
        return JsonSerializer.Serialize(snapshot, SerializerOpcoes);
    }

    private static string SerializarValoresOriginais(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry)
    {
        var valores = new Dictionary<string, object?>();
        foreach (var prop in entry.Properties.Where(p => p.IsModified && !PropriedadeSensivel(p.Metadata)))
        {
            valores[prop.Metadata.Name] = ValorParaLog(prop.OriginalValue);
        }
        return JsonSerializer.Serialize(valores, SerializerOpcoes);
    }
}
