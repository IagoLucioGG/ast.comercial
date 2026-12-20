using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Automacoes;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Infrastructure.Integracoes;

/// <summary>Eventos que os REST hooks aceitam: os gatilhos das automações, por entidade.</summary>
public static class CatalogoHooks
{
    public static readonly IReadOnlyList<EventoHookDto> Eventos =
    [
        new("Cliente", "Criado", "Cliente criado"), new("Cliente", "Editado", "Cliente alterado"), new("Cliente", "Removido", "Cliente excluído"),
        new("PessoaContato", "Criado", "Contato criado"), new("PessoaContato", "Editado", "Contato alterado"), new("PessoaContato", "Removido", "Contato excluído"),
        new("Negocio", "Criado", "Negócio criado"), new("Negocio", "Editado", "Negócio alterado"), new("Negocio", "Removido", "Negócio excluído"),
        new("Negocio", "EtapaMudou", "Negócio mudou de etapa"), new("Negocio", "StatusMudou", "Negócio ganho, perdido ou reaberto"),
        new("Atividade", "Criado", "Atividade criada"), new("Atividade", "Editado", "Atividade alterada"), new("Atividade", "Removido", "Atividade excluída"),
        new("Atividade", "Concluido", "Atividade concluída"),
        new("Proposta", "PropostaCriada", "Proposta criada"), new("Proposta", "PropostaEnviada", "Proposta enviada"),
        new("Proposta", "PropostaAprovada", "Proposta aprovada"), new("Proposta", "StatusMudou", "Status da proposta mudou"),
    ];

    public static bool Valido(EntidadeAlvo entidade, string evento)
        => Eventos.Any(e => e.Entidade == entidade.ToString() && e.Evento == evento);
}

/// <summary>Corpo que os hooks enviam: dados escalares do registro (sem relações) e identificação do evento.</summary>
public static class CorpoHook
{
    private static readonly JsonSerializerOptions Opcoes = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.Never };
    private static readonly HashSet<string> Omitidos = new(StringComparer.Ordinal) { "EmpresaId" };

    public static Dictionary<string, object?> Escalares(object registro)
    {
        var resultado = new Dictionary<string, object?>();
        foreach (var p in registro.GetType().GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
        {
            if (!p.CanRead || p.GetIndexParameters().Length > 0 || Omitidos.Contains(p.Name)) continue;
            if (p.IsDefined(typeof(System.Runtime.Serialization.IgnoreDataMemberAttribute), true)) continue;
            var tipo = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
            if (!(tipo.IsPrimitive || tipo.IsEnum || tipo == typeof(string) || tipo == typeof(decimal) || tipo == typeof(DateTime) || tipo == typeof(Guid))) continue;
            var valor = p.GetValue(registro);
            resultado[JsonNamingPolicy.CamelCase.ConvertName(p.Name)] = valor is Enum e ? e.ToString() : valor;
        }
        return resultado;
    }

    public static string Montar(Guid identificador, string evento, EntidadeAlvo entidade, long registroId, DateTime ocorridoEm, object? registro, bool amostra = false)
        => JsonSerializer.Serialize(MontarObjeto(identificador, evento, entidade, registroId, ocorridoEm, registro, amostra), Opcoes);

    public static Dictionary<string, object?> MontarObjeto(Guid identificador, string evento, EntidadeAlvo entidade, long registroId, DateTime ocorridoEm, object? registro, bool amostra = false)
    {
        var o = new Dictionary<string, object?>
        {
            ["id"] = identificador,
            ["evento"] = evento,
            ["entidade"] = entidade.ToString(),
            ["registroId"] = registroId,
            ["ocorridoEm"] = DateTime.SpecifyKind(ocorridoEm, DateTimeKind.Utc),
            ["dados"] = registro is null ? new Dictionary<string, object?>() : Escalares(registro),
        };
        if (amostra) o["amostra"] = true;
        return o;
    }

    /// <summary>Registro da entidade (mesmo inativo) da empresa, ou nulo. Ignora os filtros globais: roda também sem usuário.</summary>
    public static async Task<object?> CarregarAsync(AppDbContext db, EntidadeAlvo entidade, long id, long empresaId, CancellationToken ct) => entidade switch
    {
        EntidadeAlvo.Cliente => await db.Clientes.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == empresaId, ct),
        EntidadeAlvo.PessoaContato => await db.PessoasContato.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == empresaId, ct),
        EntidadeAlvo.Negocio => await db.Negocios.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == empresaId, ct),
        EntidadeAlvo.Atividade => await db.Atividades.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == empresaId, ct),
        EntidadeAlvo.Proposta => await db.Propostas.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(x => x.Id == id && x.EmpresaId == empresaId, ct),
        _ => null,
    };
}

/// <summary>Segredo do HMAC: guardado protegido (Data Protection), nunca em texto puro.</summary>
public sealed class ProtetorSegredoHook(IDataProtectionProvider provedor)
{
    private readonly IDataProtector _protetor = provedor.CreateProtector("AST.Comercial.RestHooks.Segredo.v1");
    public string Proteger(string segredo) => _protetor.Protect(segredo);
    public string Revelar(string protegido) => _protetor.Unprotect(protegido);
}

/// <summary>
/// Chamado pelo publicador de eventos das automações: para cada inscrição ativa do evento, grava uma entrega pendente
/// (o corpo é montado agora, com o estado do registro no momento do evento). O envio é de <see cref="EntregadorHooks"/>.
/// </summary>
public class EnfileiradorHooks(AppDbContext db, ILogger<EnfileiradorHooks> logger)
{
    public async Task EnfileirarAsync(EventoAutomacao evento, CancellationToken ct = default)
    {
        if (!Enum.TryParse<EntidadeAlvo>(evento.EntidadeAlvo, out var entidade) || !CatalogoHooks.Valido(entidade, evento.Gatilho)) return;
        List<AssinaturaHook> assinaturas;
        try
        {
            assinaturas = await db.AssinaturasHook.IgnoreQueryFilters().AsNoTracking()
                .Where(a => a.EmpresaId == evento.EmpresaId && a.Ativo && a.Entidade == entidade && a.Evento == evento.Gatilho)
                .ToListAsync(ct);
            if (assinaturas.Count == 0) return;

            var registro = await CorpoHook.CarregarAsync(db, entidade, evento.RegistroId, evento.EmpresaId, ct);
            var agora = DateTime.UtcNow;
            var entregas = assinaturas.Select(a =>
            {
                var identificador = Guid.NewGuid();
                return new EntregaHook
                {
                    EmpresaId = evento.EmpresaId, AssinaturaHookId = a.Id, Identificador = identificador, Evento = evento.Gatilho, Entidade = entidade,
                    RegistroId = evento.RegistroId, Corpo = CorpoHook.Montar(identificador, evento.Gatilho, entidade, evento.RegistroId, agora, registro),
                    ProximaTentativaEm = agora,
                };
            }).ToList();
            db.EntregasHook.AddRange(entregas);
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Hook com problema nunca derruba a operação que gerou o evento.
            logger.LogError(ex, "Erro ao enfileirar hooks do evento {Entidade}.{Evento}", evento.EntidadeAlvo, evento.Gatilho);
            foreach (var e in db.ChangeTracker.Entries<EntregaHook>().Where(e => e.State == EntityState.Added).ToList()) e.State = EntityState.Detached;
        }
    }
}

/// <summary>
/// Envia as entregas pendentes: POST JSON assinado com HMAC-SHA256, com repetição (1 min, 5 min, 30 min, 2 h, 6 h) e
/// registro do erro de cada tentativa. HTTP 410 (Gone) cancela a inscrição, como o Zapier espera.
/// Cabeçalhos: X-AST-Event, X-AST-Delivery, X-AST-Timestamp (segundos Unix) e
/// X-AST-Signature = "sha256=" + hex(HMAC-SHA256(segredo, "{timestamp}.{corpo}")).
/// </summary>
public class EntregadorHooks(AppDbContext db, IFabricaHttpDestino fabrica, ProtetorSegredoHook protetor, ILogger<EntregadorHooks> logger)
{
    public const int MaxTentativas = 6;
    private static readonly TimeSpan[] Esperas = [TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(2), TimeSpan.FromHours(6)];

    public static string Assinar(string segredo, long timestamp, string corpo)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(segredo));
        return "sha256=" + Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp.ToString(CultureInfo.InvariantCulture)}.{corpo}"))).ToLowerInvariant();
    }

    /// <summary>Envia o que está vencido. Devolve quantas entregas tentou.</summary>
    public async Task<int> ProcessarPendentesAsync(CancellationToken ct = default, int lote = 25)
    {
        var agora = DateTime.UtcNow;
        var ids = await db.EntregasHook.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.Status == StatusEntregaHook.Pendente && e.ProximaTentativaEm <= agora)
            .OrderBy(e => e.ProximaTentativaEm).Take(lote).Select(e => e.Id).ToListAsync(ct);
        var tentadas = 0;
        foreach (var id in ids)
        {
            // Reserva a entrega (outra instância não pega a mesma): adia a próxima tentativa por 2 minutos.
            var reserva = agora.AddMinutes(2);
            var reservada = await db.EntregasHook.IgnoreQueryFilters()
                .Where(e => e.Id == id && e.Status == StatusEntregaHook.Pendente && e.ProximaTentativaEm <= agora)
                .ExecuteUpdateAsync(s => s.SetProperty(e => e.ProximaTentativaEm, reserva), ct);
            if (reservada == 0) continue;
            await EntregarAsync(id, ct);
            tentadas++;
        }
        return tentadas;
    }

    private async Task EntregarAsync(long id, CancellationToken ct)
    {
        db.ChangeTracker.Clear();
        var entrega = await db.EntregasHook.IgnoreQueryFilters().Include(e => e.AssinaturaHook).FirstAsync(e => e.Id == id, ct);
        var assinatura = entrega.AssinaturaHook;
        if (!assinatura.Ativo)
        {
            entrega.Status = StatusEntregaHook.Falhou;
            entrega.UltimoErro = "Assinatura cancelada.";
            await db.SaveChangesAsync(ct);
            return;
        }

        entrega.Tentativas++;
        int? status = null;
        string? erro = null;
        try
        {
            var erroUrl = CatalogoAutomacao.ValidarUrlWebhook(assinatura.UrlDestino);
            if (erroUrl is not null) throw new InvalidOperationException($"Destino bloqueado: {erroUrl}");
            var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var segredo = protetor.Revelar(assinatura.SegredoProtegido);
            using var cliente = new HttpClient(fabrica.CriarHandler(), disposeHandler: true) { Timeout = TimeSpan.FromSeconds(15) };
            using var req = new HttpRequestMessage(HttpMethod.Post, assinatura.UrlDestino)
            {
                Content = new StringContent(entrega.Corpo, Encoding.UTF8, new MediaTypeHeaderValue("application/json")),
            };
            req.Headers.TryAddWithoutValidation("User-Agent", "AST-Comercial-Hooks/1.0");
            req.Headers.TryAddWithoutValidation("X-AST-Event", $"{entrega.Entidade}.{entrega.Evento}");
            req.Headers.TryAddWithoutValidation("X-AST-Delivery", entrega.Identificador.ToString());
            req.Headers.TryAddWithoutValidation("X-AST-Timestamp", timestamp.ToString(CultureInfo.InvariantCulture));
            req.Headers.TryAddWithoutValidation("X-AST-Signature", Assinar(segredo, timestamp, entrega.Corpo));
            using var resp = await cliente.SendAsync(req, ct);
            status = (int)resp.StatusCode;
            if (!resp.IsSuccessStatusCode) erro = $"O destino respondeu HTTP {status}.";
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            erro = ex is TaskCanceledException ? "O destino não respondeu a tempo." : Cortar(ex.Message);
        }

        entrega.UltimoStatusHttp = status;
        entrega.UltimoErro = erro;
        var agora = DateTime.UtcNow;
        if (erro is null)
        {
            entrega.Status = StatusEntregaHook.Enviada;
            entrega.EnviadaEm = agora;
            assinatura.FalhasSeguidas = 0;
            assinatura.UltimaEntregaEm = agora;
        }
        else if (status == 410)
        {
            // Destino pediu para parar (convenção do Zapier): cancela a inscrição.
            entrega.Status = StatusEntregaHook.Falhou;
            assinatura.Ativo = false;
            logger.LogInformation("Hook {Assinatura} cancelado: o destino respondeu 410.", assinatura.Id);
        }
        else if (entrega.Tentativas >= MaxTentativas)
        {
            entrega.Status = StatusEntregaHook.Falhou;
            assinatura.FalhasSeguidas++;
            logger.LogWarning("Hook {Assinatura}: entrega {Entrega} falhou depois de {Tentativas} tentativas: {Erro}", assinatura.Id, entrega.Id, entrega.Tentativas, erro);
        }
        else
        {
            entrega.ProximaTentativaEm = agora + Esperas[entrega.Tentativas - 1];
        }
        await db.SaveChangesAsync(ct);
    }

    private static string Cortar(string texto) => texto.Length > 500 ? texto[..500] : texto;
}

/// <summary>Processa as entregas de hooks em segundo plano (a cada 5 segundos).</summary>
public class EntregaHooksService(IServiceScopeFactory scopeFactory, ILogger<EntregaHooksService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var n = await scope.ServiceProvider.GetRequiredService<EntregadorHooks>().ProcessarPendentesAsync(stoppingToken);
                if (n > 0) continue; // ainda pode haver fila: segue sem esperar
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex) { logger.LogError(ex, "Erro ao enviar os REST hooks"); }
            try { await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken); }
            catch (OperationCanceledException) { break; }
        }
    }
}
