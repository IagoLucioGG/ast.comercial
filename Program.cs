using System.Text;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Servicos;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using AST.Comercial.Infrastructure.Middleware;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.OData;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OData.ModelBuilder;

var builder = WebApplication.CreateBuilder(args);

// EF Core + PostgreSQL
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection"))
           .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning)));

// Autenticação JWT
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Emissor"],
            ValidAudience = builder.Configuration["Jwt:Audiencia"],
            IssuerSigningKey = new SymmetricSecurityKey(
                Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Chave"]!)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddAuthorization();

// CORS restritivo
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.AllowAnyOrigin()
            .AllowAnyHeader()
            .AllowAnyMethod()
            .SetPreflightMaxAge(TimeSpan.FromHours(1));
    });
});

// Desabilitar header Server do Kestrel + limitar tamanho do request body
builder.WebHost.ConfigureKestrel(options =>
{
    options.AddServerHeader = false;
    options.Limits.MaxRequestBodySize = 10 * 1024 * 1024; // 10MB máximo
    options.Limits.MaxRequestHeadersTotalSize = 32 * 1024; // 32KB headers
    options.Limits.RequestHeadersTimeout = TimeSpan.FromSeconds(30);
});

// Serviços
builder.Services.AddMemoryCache();
builder.Services.AddScoped<IPermissaoServico, AST.Comercial.Infrastructure.Autorizacao.PermissaoServico>();
builder.Services.AddScoped<IClienteServico, ClienteServico>();
builder.Services.AddScoped<IPessoaContatoServico, PessoaContatoServico>();
builder.Services.AddScoped<INegocioServico, NegocioServico>();
builder.Services.AddScoped<IFunilServico, FunilServico>();
builder.Services.AddScoped<IItemNegocioServico, ItemNegocioServico>();
builder.Services.AddScoped<IChecklistServico, ChecklistServico>();
builder.Services.AddScoped<IAtividadeServico, AtividadeServico>();
builder.Services.AddScoped<IAutenticacaoServico, AutenticacaoServico>();
// Segurança de acesso: política de senha por empresa e MFA (TOTP). O segredo TOTP é cifrado com o Data Protection.
// Em produção, DataProtection:Pasta aponta para uma pasta persistente (sem ela as chaves se perdem a cada publicação
// e os segredos já gravados não abrem mais; o administrador teria de redefinir o MFA dos usuários).
{
    var protecao = builder.Services.AddDataProtection().SetApplicationName("AST.Comercial");
    var pastaChaves = builder.Configuration["DataProtection:Pasta"];
    if (!string.IsNullOrWhiteSpace(pastaChaves)) protecao.PersistKeysToFileSystem(new DirectoryInfo(pastaChaves));
}
builder.Services.AddScoped<AST.Comercial.Application.Seguranca.SenhaServico>();
builder.Services.AddScoped<AST.Comercial.Application.Seguranca.MfaServico>();
builder.Services.AddScoped<IPropostaServico, PropostaServico>();
// E-mail (SMTP pela configuração Email:*; em desenvolvimento, Mailpit ou pasta).
builder.Services.AddSingleton<AST.Comercial.Infrastructure.Email.EnvioEmailSmtp>();
// O registrador veste o e-mail com a marca da empresa, acrescenta a cópia oculta e registra o envio.
builder.Services.AddSingleton<AST.Comercial.Infrastructure.Email.IEnvioEmail>(sp => new AST.Comercial.Infrastructure.Email.EnvioEmailRegistrador(
    sp.GetRequiredService<AST.Comercial.Infrastructure.Email.EnvioEmailSmtp>(), sp.GetRequiredService<IServiceScopeFactory>(),
    sp.GetRequiredService<IConfiguration>(), sp.GetRequiredService<ILogger<AST.Comercial.Infrastructure.Email.EnvioEmailRegistrador>>()));
builder.Services.AddScoped<AparenciaServico>();
builder.Services.AddScoped<SuporteServico>();
// Um navegador headless para o processo todo (PDF do documento da proposta).
builder.Services.AddSingleton<AST.Comercial.Infrastructure.Pdf.IGeradorPdf, AST.Comercial.Infrastructure.Pdf.GeradorPdf>();
builder.Services.AddScoped<IProdutoServico, ProdutoServico>();
builder.Services.AddScoped<IListaPrecoServico, ListaPrecoServico>();
builder.Services.AddScoped<ICampoServico, CampoServico>();
builder.Services.AddScoped<IAutomacaoServico, AutomacaoServico>();
builder.Services.AddScoped<IUsuarioServico, UsuarioServico>();
builder.Services.AddScoped<IEmpresaServico, EmpresaServico>();
builder.Services.AddScoped<IEquipeServico, EquipeServico>();
builder.Services.AddScoped<IDepartamentoServico, DepartamentoServico>();
builder.Services.AddScoped<ICargoServico, CargoServico>();
builder.Services.AddScoped<IFormularioServico, FormularioServico>();
builder.Services.AddScoped<IFormularioExternoServico, FormularioExternoServico>();
builder.Services.AddScoped<IFormularioExternoPublicoServico, FormularioExternoPublicoServico>();
builder.Services.AddScoped<IFluxoAprovacaoServico, FluxoAprovacaoServico>();
builder.Services.AddScoped<IIntegracaoServico, IntegracaoServico>();
builder.Services.AddScoped<IIntegracaoEventoPublicador, AST.Comercial.Infrastructure.Integracoes.IntegracaoEventoPublicador>();
builder.Services.AddScoped<AST.Comercial.Infrastructure.Integracoes.ExecutorFluxoSaida>();
// Integrações prontas: RD Station (entrada de leads), chaves de API, REST hooks e agenda .ics.
builder.Services.AddScoped<IRdStationServico, RdStationServico>();
builder.Services.AddScoped<IRdStationPublicoServico, RdStationPublicoServico>();
builder.Services.AddScoped<IChavesApiServico, ChavesApiServico>();
builder.Services.AddScoped<IHooksServico, HooksServico>();
builder.Services.AddScoped<IAgendaServico, AgendaServico>();
builder.Services.AddSingleton<AST.Comercial.Infrastructure.Integracoes.IFabricaHttpDestino, AST.Comercial.Infrastructure.Integracoes.FabricaHttpDestinoSegura>();
builder.Services.AddScoped<AST.Comercial.Infrastructure.Integracoes.ProtetorSegredoHook>();
builder.Services.AddScoped<AST.Comercial.Infrastructure.Integracoes.EnfileiradorHooks>();
builder.Services.AddScoped<AST.Comercial.Infrastructure.Integracoes.EntregadorHooks>();
builder.Services.AddScoped<IEtiquetaServico, EtiquetaServico>();
builder.Services.AddScoped<IMetaServico, MetaServico>();
builder.Services.AddScoped<IIndicadoresNegocioServico, IndicadoresNegocioServico>();
builder.Services.AddScoped<INegocioLeituraServico, NegocioLeituraServico>();
builder.Services.AddScoped<IColaboradorServico, ColaboradorServico>();
builder.Services.AddScoped<IMesclagemServico, MesclagemServico>();
// Ast (copiloto de IA): briefing por regras + assistente com modelo configurável por empresa.
builder.Services.AddScoped<AST.Comercial.Application.Ast.IBriefingServico, AST.Comercial.Application.Ast.BriefingServico>();
builder.Services.AddScoped<AST.Comercial.Application.Ast.IAssistenteAst, AST.Comercial.Application.Ast.AssistenteAst>();
builder.Services.AddHttpClient<AST.Comercial.Application.Ast.IClienteLlm, AST.Comercial.Infrastructure.Ast.ClienteLlmOpenAiCompativel>(c =>
    c.Timeout = TimeSpan.FromSeconds(60));
// Consulta de CNPJ (BrasilAPI): host fixo e timeout curto.
builder.Services.AddHttpClient<AST.Comercial.Application.Clientes.ICnpjConsulta, AST.Comercial.Infrastructure.Clientes.ConsultaCnpjBrasilApi>(c =>
{
    c.BaseAddress = new Uri("https://brasilapi.com.br/");
    c.Timeout = TimeSpan.FromSeconds(8);
});
// Assinatura eletrônica de propostas: um HttpClient por provedor (host fixo por ambiente no adaptador, tempo limite de 60 s).
// Sem log de requisição: a D4Sign leva tokenAPI e cryptKey na query.
builder.Services.AddHttpClient<AST.Comercial.Infrastructure.Assinatura.ProvedorClicksign>(c => c.Timeout = TimeSpan.FromSeconds(60)).RemoveAllLoggers();
builder.Services.AddHttpClient<AST.Comercial.Infrastructure.Assinatura.ProvedorD4Sign>(c => c.Timeout = TimeSpan.FromSeconds(60)).RemoveAllLoggers();
builder.Services.AddScoped<AST.Comercial.Infrastructure.Assinatura.IProvedorAssinatura>(sp => sp.GetRequiredService<AST.Comercial.Infrastructure.Assinatura.ProvedorClicksign>());
builder.Services.AddScoped<AST.Comercial.Infrastructure.Assinatura.IProvedorAssinatura>(sp => sp.GetRequiredService<AST.Comercial.Infrastructure.Assinatura.ProvedorD4Sign>());
builder.Services.AddScoped<AST.Comercial.Infrastructure.Assinatura.IProvedoresAssinatura, AST.Comercial.Infrastructure.Assinatura.ProvedoresAssinatura>();
builder.Services.AddScoped<IConfiguracaoAssinaturaServico, ConfiguracaoAssinaturaServico>();
builder.Services.AddScoped<IAssinaturaPropostaServico, AssinaturaPropostaServico>();
builder.Services.AddScoped<IPedidoServico, PedidoServico>();
builder.Services.AddScoped<IValorCampoRegistroServico, ValorCampoRegistroServico>();
builder.Services.AddScoped<IListaOpcoesServico, ListaOpcoesServico>();
// Arquivos dos campos Anexo: em disco (Arquivos:Pasta). Para trocar por S3/Blob, registre outra IArmazenamentoArquivos.
builder.Services.AddSingleton<AST.Comercial.Infrastructure.Arquivos.IArmazenamentoArquivos, AST.Comercial.Infrastructure.Arquivos.ArmazenamentoArquivosEmDisco>();
builder.Services.AddScoped<IAnexoCampoServico, AnexoCampoServico>();
builder.Services.AddScoped<IAssinaturaCampoServico, AssinaturaCampoServico>();
builder.Services.AddScoped<ILgpdServico, LgpdServico>();
builder.Services.AddScoped<IConsentimentoCampoServico, ConsentimentoCampoServico>();
builder.Services.AddScoped<InteracaoRegistroServico>();
builder.Services.AddScoped<ICarteiraUsuarioServico, CarteiraUsuarioServico>();
builder.Services.AddScoped<IFusoHorarioServico, AST.Comercial.Infrastructure.Fusos.FusoHorarioServico>();
builder.Services.AddScoped<IModulosEmpresaServico, AST.Comercial.Infrastructure.Autorizacao.ModulosEmpresaServico>();
builder.Services.AddScoped<IMoedaServico, MoedaServico>();
builder.Services.AddSingleton<AST.Comercial.Application.Importacoes.ExecutorImportacao>();
builder.Services.AddScoped<IImportacaoServico, ImportacaoServico>();
builder.Services.AddScoped<IRelatorioServico, RelatorioServico>();
builder.Services.AddScoped<ILocalidadeServico, LocalidadeServico>();
builder.Services.AddScoped<IModeloDocumentoServico, ModeloDocumentoServico>();
builder.Services.AddScoped<AST.Comercial.Infrastructure.Automacoes.ContextoExecucaoAutomacao>();
builder.Services.AddScoped<IFilaAutomacaoPublicador, AST.Comercial.Infrastructure.Automacoes.FilaAutomacaoPublicador>();
builder.Services.AddScoped<IMotorAutomacao, AST.Comercial.Infrastructure.Automacoes.MotorAutomacao>();
builder.Services.AddHostedService<AST.Comercial.Infrastructure.Automacoes.ProcessadorAutomacaoService>();
builder.Services.AddHostedService<AST.Comercial.Infrastructure.Automacoes.AgendadorAutomacaoService>();
builder.Services.AddHostedService<AST.Comercial.Infrastructure.Automacoes.VencimentoPropostasService>();
builder.Services.AddHostedService<AST.Comercial.Infrastructure.Integracoes.PollingIntegracaoService>();
builder.Services.AddHostedService<AST.Comercial.Infrastructure.Integracoes.EntregaHooksService>();

// OData EDM Model
var modelBuilder = new ODataConventionModelBuilder();
modelBuilder.EntitySet<Cliente>("Clientes");
modelBuilder.EntitySet<PessoaContato>("PessoasContato");
modelBuilder.EntitySet<Negocio>("Negocios");
modelBuilder.EntitySet<Funil>("Funis");
modelBuilder.EntitySet<EtapaFunil>("EtapasFunil");
modelBuilder.EntitySet<Atividade>("Atividades");
modelBuilder.EntitySet<Produto>("Produtos");
modelBuilder.EntitySet<Campo>("Campos");
modelBuilder.EntitySet<OpcaoCampo>("OpcoesCampo");
modelBuilder.EntitySet<RegraCampo>("RegrasCampo");
modelBuilder.EntitySet<ValorCampo>("ValoresCampo");
modelBuilder.EntitySet<ConfiguracaoCampo>("ConfiguracoesCampo");
modelBuilder.EntitySet<Formulario>("Formularios");
modelBuilder.EntitySet<SecaoFormulario>("SecoesFormulario");
modelBuilder.EntitySet<CampoFormulario>("CamposFormulario");
modelBuilder.EntitySet<ModeloDocumento>("ModelosDocumento");
modelBuilder.EntitySet<SecaoModelo>("SecoesModelo");
modelBuilder.EntitySet<Proposta>("Propostas");
modelBuilder.EntitySet<ItemProposta>("ItensProposta");
modelBuilder.EntitySet<SecaoProposta>("SecoesProposta");
modelBuilder.EntitySet<ParcelaProposta>("ParcelasProposta");
modelBuilder.EntitySet<RegistroAlteracao>("RegistrosAlteracao");
modelBuilder.EntitySet<Empresa>("Empresas");
modelBuilder.EntityType<Empresa>().HasKey(e => e.Id);
modelBuilder.EntitySet<Usuario>("Usuarios");
modelBuilder.EntitySet<Equipe>("Equipes");
modelBuilder.EntitySet<MembroEquipe>("MembrosEquipe");
modelBuilder.EntitySet<Departamento>("Departamentos");
modelBuilder.EntitySet<Cargo>("Cargos");
modelBuilder.EntitySet<StatusNegocio>("StatusNegocios");
modelBuilder.EntitySet<StatusCliente>("StatusClientes");
modelBuilder.EntitySet<TipoAtividade>("TiposAtividade");
modelBuilder.EntitySet<TipoInteracao>("TiposInteracao");
modelBuilder.EntitySet<MotivoPerda>("MotivosPerda");
modelBuilder.EntitySet<OrigemContato>("OrigensContato");
modelBuilder.EntitySet<RamoAtividade>("RamosAtividade");
modelBuilder.EntitySet<PorteEmpresa>("PortesEmpresa");
modelBuilder.EntitySet<FamiliaProduto>("FamiliasProduto");
modelBuilder.EntitySet<GrupoProduto>("GruposProduto");
modelBuilder.EntitySet<Moeda>("Moedas");
modelBuilder.EntitySet<Etiqueta>("Etiquetas");
modelBuilder.EntitySet<EtiquetaRegistro>("EtiquetasRegistro");
modelBuilder.EntitySet<Localidade>("Localidades");
modelBuilder.EntitySet<FluxoAprovacao>("FluxosAprovacao");
modelBuilder.EntitySet<SolicitacaoAprovacao>("SolicitacoesAprovacao");
modelBuilder.EntitySet<Integracao>("Integracoes");
modelBuilder.EntitySet<LogIntegracao>("LogsIntegracao");
// Configuração de integração com entity sets próprios (POST/PATCH em Integracoes@... chegavam com o Delta vazio)
modelBuilder.EntitySet<FluxoIntegracao>("FluxosIntegracao");
modelBuilder.EntitySet<MapeamentoCampoIntegracao>("MapeamentosIntegracao");
modelBuilder.EntitySet<EtapaFluxoIntegracao>("EtapasFluxoIntegracao");
modelBuilder.EntitySet<Automacao>("Automacoes");
modelBuilder.EntitySet<FiltroAutomacao>("FiltrosAutomacao");
modelBuilder.EntitySet<AcaoAutomacao>("AcoesAutomacao");
modelBuilder.EntitySet<ExecucaoAutomacao>("ExecucoesAutomacao");
modelBuilder.EntitySet<FilaAutomacao>("FilaAutomacao");
modelBuilder.EntitySet<VisualizacaoSalva>("Visualizacoes");
modelBuilder.EntitySet<PermissaoPerfil>("PermissoesPerfil");
modelBuilder.EntitySet<ItemNegocio>("ItensNegocio");
modelBuilder.EntitySet<ListaPreco>("ListasPreco");
modelBuilder.EntitySet<ItemListaPreco>("ItensListaPreco");
modelBuilder.EntitySet<ChecklistEtapa>("ChecklistsEtapa");
modelBuilder.EntitySet<ItemChecklistEtapa>("ItensChecklistEtapa");
modelBuilder.EntitySet<RespostaChecklistNegocio>("RespostasChecklistNegocio");
modelBuilder.EntitySet<Meta>("Metas");
modelBuilder.EntitySet<PainelRelatorio>("PaineisRelatorio");
modelBuilder.EntitySet<GraficoRelatorio>("GraficosRelatorio");
modelBuilder.EntitySet<Importacao>("Importacoes");
modelBuilder.EntitySet<Pedido>("Pedidos");
modelBuilder.EntitySet<ItemPedido>("ItensPedido");
modelBuilder.EntitySet<EtapaPedido>("EtapasPedido");
// Colaboradores têm endpoints próprios (api/negocios|clientes/{id}/colaboradores) e chave composta: fora do EDM.
modelBuilder.EntityType<Negocio>().Ignore(n => n.Colaboradores);
modelBuilder.EntityType<Cliente>().Ignore(c => c.Colaboradores);

// Controllers + OData (autenticação global obrigatória)
builder.Services.AddControllers(options =>
    {
        var policy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .Build();
        options.Filters.Add(new Microsoft.AspNetCore.Mvc.Authorization.AuthorizeFilter(policy));
        options.Filters.Add<AST.Comercial.Infrastructure.Middleware.CorpoODataInvalidoFilter>();
    })
    .AddOData(options =>
    {
        // Datas OData em UTC (sem isso o servidor converte literais de data-hora pelo fuso local da máquina)
        options.TimeZone = TimeZoneInfo.Utc;
        options
            .Select()
            .Filter()
            .OrderBy()
            .Expand()
            .Count()
            .SetMaxTop(100)
            .AddRouteComponents("odata", modelBuilder.GetEdmModel());
    });

builder.Services.AddOpenApi();

var app = builder.Build();

app.MapOpenApi().AllowAnonymous();

app.UseStaticFiles();

app.UseHttpsRedirection();
app.UseCors();
app.UseMiddleware<SegurancaHeadersMiddleware>();
app.UseMiddleware<TratamentoErrosMiddleware>();
app.UseMiddleware<SanitizacaoMiddleware>();
app.UseAuthentication();
app.UseMiddleware<RateLimitMiddleware>();
app.UseAuthorization();
app.UseMiddleware<TenantMiddleware>();
app.UseMiddleware<AcessoSuporteMiddleware>(); // sessão do suporte: liberação vigente, somente leitura e trilha
app.UseMiddleware<RestricaoSessaoMiddleware>(); // sessão restrita (senha vencida / MFA exigido): só resolve a pendência
app.UseMiddleware<AST.Comercial.Infrastructure.Autorizacao.AutorizacaoMiddleware>(); // 403 por perfil × entidade × ação
app.MapControllers();

// Fallback: retornar 404 JSON para rotas não mapeadas (evita exposição de info)
app.MapFallback(() => Results.Json(new { erro = "Rota não encontrada.", status = 404 }, statusCode: 404));

// Seed de dados iniciais + migrations automáticas em dev
if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await db.Database.MigrateAsync();

    // Garantir que coluna Nativo existe (pode ter ficado faltando entre migrations)
    try { await db.Database.ExecuteSqlRawAsync("ALTER TABLE \"Campo\" ADD COLUMN IF NOT EXISTS \"Nativo\" boolean NOT NULL DEFAULT false"); } catch { }

    // Garantir que tabelas ModeloDocumento e SecaoModelo existem
    try { await db.Database.ExecuteSqlRawAsync(@"
        CREATE TABLE IF NOT EXISTS ""ModeloDocumento"" (
            ""Id"" bigint GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
            ""Nome"" varchar(300) NOT NULL,
            ""Descricao"" varchar(1000),
            ""EntidadeAlvo"" text NOT NULL,
            ""Padrao"" boolean NOT NULL DEFAULT false,
            ""Ordem"" integer NOT NULL DEFAULT 0,
            ""EquipeId"" bigint,
            ""EmpresaId"" bigint NOT NULL,
            ""CriadoEm"" timestamptz NOT NULL DEFAULT NOW(),
            ""AtualizadoEm"" timestamptz,
            ""Ativo"" boolean NOT NULL DEFAULT true,
            ""ChaveExterna"" text
        );
        CREATE TABLE IF NOT EXISTS ""SecaoModelo"" (
            ""Id"" bigint GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY,
            ""Nome"" varchar(200) NOT NULL,
            ""Ordem"" integer NOT NULL DEFAULT 0,
            ""ConteudoHtml"" text NOT NULL DEFAULT '',
            ""ModeloDocumentoId"" bigint NOT NULL REFERENCES ""ModeloDocumento""(""Id"") ON DELETE CASCADE,
            ""EmpresaId"" bigint NOT NULL,
            ""CriadoEm"" timestamptz NOT NULL DEFAULT NOW(),
            ""AtualizadoEm"" timestamptz,
            ""Ativo"" boolean NOT NULL DEFAULT true,
            ""ChaveExterna"" text
        );
    "); } catch { }

    await AST.Comercial.Infrastructure.Data.SeedDados.ExecutarAsync(db);

    // Seed campos nativos para todas as empresas
    var empresas = await db.Set<Empresa>().IgnoreQueryFilters().Select(e => e.Id).ToListAsync();
    foreach (var empresaId in empresas)
    {
        db.EmpresaIdAtual = empresaId;
        await AST.Comercial.Infrastructure.Data.SeedCamposNativos.SeedAsync(db, empresaId);
        await AST.Comercial.Infrastructure.Data.SeedDados.CriarTiposAtividadeAsync(db, empresaId);
        await AST.Comercial.Infrastructure.Data.SeedDados.CriarTiposInteracaoAsync(db, empresaId);
        await AST.Comercial.Infrastructure.Data.SeedFormulariosPadrao.SeedAsync(db, empresaId);
        await AST.Comercial.Infrastructure.Data.SeedPermissoes.SeedAsync(db, empresaId);
    }
}

app.Run();

/// <summary>Público para os testes de integração (WebApplicationFactory&lt;Program&gt;).</summary>
public partial class Program;
