using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

namespace AST.Comercial.Tests.Integracao;

/// <summary>
/// Sobe a API inteira (middlewares, OData, EF) contra um PostgreSQL real, num banco só de testes
/// que é apagado e recriado a cada execução. As migrations e os seeds rodam no startup, como em produção.
///
/// Conexão: variável AST_TESTES_CONEXAO; sem ela, a do appsettings.Development.json com o banco trocado
/// para "ast_comercial_testes". Por segurança, só aceita bancos cujo nome termina em "_testes".
/// </summary>
public sealed class ApiFixture : IAsyncLifetime
{
    public const string SenhaPadrao = "Teste@2026!";
    /// <summary>Chave do suporte da plataforma (Suporte:ChavePlataforma) usada nos testes.</summary>
    public const string ChavePlataformaTeste = "chave-plataforma-de-teste-0123456789";

    private WebApplicationFactory<Program> _fabrica = null!;
    private readonly Dictionary<string, string> _tokens = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _travaLogin = new(1, 1);

    public Cenario Cenario { get; private set; } = null!;

    /// <summary>E-mails enviados pela API durante os testes.</summary>
    public CaixaEmailTeste Emails { get; } = new();
    /// <summary>Provedores de assinatura eletrônica falsos (sem internet).</summary>
    public ProvedoresAssinaturaFalsos Assinatura { get; } = new();

    /// <summary>Destinos dos REST hooks: nenhum envio sai para a internet; as requisições ficam aqui.</summary>
    public DestinosHookFalsos DestinosHook { get; } = new();

    public async Task InitializeAsync()
    {
        var conexao = ObterConexao();
        await RecriarBancoAsync(conexao);

        // O Program lê a connection string ao montar o DbContext; a variável vale para o host de teste.
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", conexao);

        _fabrica = new WebApplicationFactory<Program>().WithWebHostBuilder(b =>
        {
            // Development: roda migrations + seeds no startup e desliga o rate limit.
            b.UseEnvironment("Development");
            b.UseSetting("ConnectionStrings:DefaultConnection", conexao);
            // Anexos de campos: pasta temporária própria da execução (não suja o App_Data do projeto).
            b.UseSetting("Suporte:ChavePlataforma", ChavePlataformaTeste);
            b.UseSetting("Arquivos:Pasta", Path.Combine(Path.GetTempPath(), "ast-testes-arquivos", Guid.NewGuid().ToString("N")));
            b.ConfigureTestServices(s =>
            {
                // Processadores em segundo plano (automações, agendador, polling) ficam fora dos testes.
                var hospedados = s.Where(d => d.ServiceType == typeof(IHostedService)
                    && d.ImplementationType?.Namespace?.StartsWith("AST.Comercial", StringComparison.Ordinal) == true).ToList();
                foreach (var d in hospedados) s.Remove(d);
                foreach (var d in s.Where(d => d.ServiceType == typeof(AST.Comercial.Infrastructure.Email.IEnvioEmail)).ToList()) s.Remove(d);
                // A caixa de teste fica dentro do registrador (marca, cópia oculta e registro dos e-mails valem como em produção).
                s.AddSingleton<AST.Comercial.Infrastructure.Email.IEnvioEmail>(sp => new AST.Comercial.Infrastructure.Email.EnvioEmailRegistrador(
                    Emails, sp.GetRequiredService<IServiceScopeFactory>(), sp.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>(),
                    sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<AST.Comercial.Infrastructure.Email.EnvioEmailRegistrador>>()));
                // Consulta de CNPJ sem internet: respostas fixas por CNPJ (ver CnpjFalso).
                foreach (var d in s.Where(d => d.ServiceType == typeof(AST.Comercial.Application.Clientes.ICnpjConsulta)).ToList()) s.Remove(d);
                s.AddSingleton<AST.Comercial.Application.Clientes.ICnpjConsulta>(new CnpjFalso());
                // Assinatura eletrônica sem internet: os provedores reais saem e entram os falsos (ver ProvedorAssinaturaFalso).
                foreach (var d in s.Where(d => d.ServiceType == typeof(AST.Comercial.Infrastructure.Assinatura.IProvedoresAssinatura)).ToList()) s.Remove(d);
                s.AddSingleton<AST.Comercial.Infrastructure.Assinatura.IProvedoresAssinatura>(Assinatura);
                // REST hooks sem internet: handler falso que registra as requisições.
                foreach (var d in s.Where(d => d.ServiceType == typeof(AST.Comercial.Infrastructure.Integracoes.IFabricaHttpDestino)).ToList()) s.Remove(d);
                s.AddSingleton<AST.Comercial.Infrastructure.Integracoes.IFabricaHttpDestino>(DestinosHook);
            });
        });

        _ = _fabrica.Server; // força o startup (migrations + seeds)
        Cenario = await Cenario.CriarAsync(_fabrica.Services);
    }

    public async Task DisposeAsync()
    {
        await _fabrica.DisposeAsync();
        Environment.SetEnvironmentVariable("ConnectionStrings__DefaultConnection", null);
    }

    /// <summary>Cliente HTTP sem autenticação.</summary>
    public HttpClient ClienteAnonimo()
        => _fabrica.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    /// <summary>Cliente HTTP autenticado como o usuário (login real em /api/autenticacao/login, token reaproveitado).</summary>
    public async Task<HttpClient> ClienteAsync(string email, string? senha = null)
    {
        string? token;
        await _travaLogin.WaitAsync();
        try
        {
            if (!_tokens.TryGetValue(email, out token))
            {
                using var anonimo = ClienteAnonimo();
                var resp = await anonimo.PostAsJsonAsync("/api/autenticacao/login", new { email, senha = senha ?? SenhaPadrao });
                var corpo = await resp.Content.ReadAsStringAsync();
                Assert.True(resp.IsSuccessStatusCode, $"Login de {email} falhou: {(int)resp.StatusCode} {corpo}");
                token = JsonDocument.Parse(corpo).RootElement.GetProperty("token").GetString()!;
                _tokens[email] = token;
            }
        }
        finally { _travaLogin.Release(); }

        var cliente = ClienteAnonimo();
        cliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return cliente;
    }

    /// <summary>Executa algo direto no banco, como "Sistema" (sem perfil: regras de escopo não se aplicam).</summary>
    public async Task<T> NoBancoAsync<T>(long empresaId, Func<AppDbContext, Task<T>> acao)
    {
        using var escopo = _fabrica.Services.CreateScope();
        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
        db.EmpresaIdAtual = empresaId;
        return await acao(db);
    }

    /// <summary>Executa algo com os serviços da API num escopo próprio (sem empresa definida, como os serviços de fundo).</summary>
    public async Task<T> NoEscopoAsync<T>(Func<IServiceProvider, Task<T>> acao)
    {
        using var escopo = _fabrica.Services.CreateScope();
        return await acao(escopo.ServiceProvider);
    }

    public Task NoEscopoAsync(Func<IServiceProvider, Task> acao)
        => NoEscopoAsync(async sp => { await acao(sp); return true; });

    public Task NoBancoAsync(long empresaId, Func<AppDbContext, Task> acao)
        => NoBancoAsync(empresaId, async db => { await acao(db); return true; });

    /// <summary>
    /// Faz o papel do processador em segundo plano (desligado nos testes): executa, pelo motor real,
    /// os itens pendentes da fila de automações do registro. Devolve quantos itens foram processados.
    /// </summary>
    public async Task<int> ProcessarFilaAsync(long registroId)
    {
        List<long> pendentes;
        using (var escopo = _fabrica.Services.CreateScope())
        {
            var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            pendentes = await db.FilaAutomacao.IgnoreQueryFilters()
                .Where(f => f.RegistroId == registroId && f.Status == Domain.Entidades.StatusFila.Pendente)
                .OrderBy(f => f.Id).Select(f => f.Id).ToListAsync();
        }
        foreach (var id in pendentes)
        {
            using var escopo = _fabrica.Services.CreateScope(); // um DbContext por item, como o processador real
            await escopo.ServiceProvider.GetRequiredService<Application.Interfaces.IMotorAutomacao>().ProcessarItemFilaAsync(id, CancellationToken.None);
            // Como o processador: conclui o item que o motor não marcou (cancelado ou recusado pela regra).
            var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.FilaAutomacao.Where(f => f.Id == id && f.Status == Domain.Entidades.StatusFila.Pendente)
                .ExecuteUpdateAsync(s => s.SetProperty(f => f.Status, Domain.Entidades.StatusFila.Concluido));
        }
        return pendentes.Count;
    }

    /// <summary>Faz o papel do serviço em segundo plano (desligado nos testes): envia as entregas de hooks vencidas.</summary>
    public Task<int> ProcessarHooksAsync()
        => NoEscopoAsync(sp => sp.GetRequiredService<AST.Comercial.Infrastructure.Integracoes.EntregadorHooks>().ProcessarPendentesAsync());

    private static string ObterConexao()
    {
        var conexao = Environment.GetEnvironmentVariable("AST_TESTES_CONEXAO");
        if (string.IsNullOrWhiteSpace(conexao))
        {
            var arquivo = Path.Combine(RaizRepositorio(), "appsettings.Development.json");
            using var json = JsonDocument.Parse(File.ReadAllText(arquivo));
            var dev = json.RootElement.GetProperty("ConnectionStrings").GetProperty("DefaultConnection").GetString()!;
            conexao = new NpgsqlConnectionStringBuilder(dev) { Database = "ast_comercial_testes", IncludeErrorDetail = true }.ConnectionString;
        }

        var banco = new NpgsqlConnectionStringBuilder(conexao).Database;
        if (banco is null || !banco.EndsWith("_testes", StringComparison.Ordinal))
            throw new InvalidOperationException($"O banco de testes precisa terminar em \"_testes\" (recebido: \"{banco}\"). Ele é apagado a cada execução.");
        return conexao;
    }

    private static async Task RecriarBancoAsync(string conexao)
    {
        var dados = new NpgsqlConnectionStringBuilder(conexao);
        var banco = dados.Database!;
        var servidor = new NpgsqlConnectionStringBuilder(conexao) { Database = "postgres", Pooling = false };
        await using var c = new NpgsqlConnection(servidor.ConnectionString);
        try { await c.OpenAsync(); }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"PostgreSQL indisponível em {dados.Host}:{dados.Port}. Suba o banco (ou defina AST_TESTES_CONEXAO) antes dos testes de integração.", ex);
        }
        await using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{banco}\" WITH (FORCE)", c);
        await cmd.ExecuteNonQueryAsync();
        // O banco em si é criado pelo MigrateAsync do startup.
    }

    private static string RaizRepositorio()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AST.Comercial.csproj")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Raiz do repositório (AST.Comercial.csproj) não encontrada.");
    }
}

[CollectionDefinition(Nome)]
public sealed class ColecaoApi : ICollectionFixture<ApiFixture>
{
    public const string Nome = "API com banco";
}
