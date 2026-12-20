using System.Security.Cryptography;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Autorizacao;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Automacoes;
using AST.Comercial.Infrastructure.Data;
using AST.Comercial.Infrastructure.Integracoes;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>REST hooks (Zapier, Make, n8n): assinar, cancelar, listar e gerar o corpo de amostra de cada evento.</summary>
public class HooksServico(AppDbContext db, IPermissaoServico permissoes, ProtetorSegredoHook protetor) : IHooksServico
{
    private const int MaxAssinaturas = 100;

    public IReadOnlyList<EventoHookDto> Eventos() => CatalogoHooks.Eventos;

    public async Task<IReadOnlyList<AssinaturaHookDto>> ListarAsync(bool todas, CancellationToken ct = default)
    {
        var consulta = db.AssinaturasHook.AsNoTracking().AsQueryable();
        if (!todas) consulta = consulta.Where(a => a.UsuarioId == db.UsuarioIdAtual);
        var lista = await consulta.OrderByDescending(a => a.Id).ToListAsync(ct);
        return lista.Select(Montar).ToList();
    }

    public async Task<AssinaturaHookCriadaDto> AssinarAsync(AssinaturaHookEntradaDto entrada, CancellationToken ct = default)
    {
        var usuarioId = db.UsuarioIdAtual ?? throw new RegraNegocioException("Usuário não identificado.");
        var entidade = LerEntidade(entrada.Entidade);
        var evento = entrada.Evento?.Trim() ?? "";
        if (!CatalogoHooks.Valido(entidade, evento)) throw new RegraNegocioException($"O evento \"{evento}\" não existe para {entidade}.");
        var erroUrl = CatalogoAutomacao.ValidarUrlWebhook(entrada.Url?.Trim());
        if (erroUrl is not null) throw new RegraNegocioException($"Destino recusado: {erroUrl}");
        await ExigirAcessoAsync(entidade, ct);

        var url = entrada.Url!.Trim();
        var existente = await db.AssinaturasHook.FirstOrDefaultAsync(a => a.UsuarioId == usuarioId && a.Entidade == entidade && a.Evento == evento && a.UrlDestino == url, ct);
        if (existente is not null)
            return new(existente.Id, evento, entidade.ToString(), url, protetor.Revelar(existente.SegredoProtegido));
        if (await db.AssinaturasHook.CountAsync(ct) >= MaxAssinaturas) throw new RegraNegocioException($"São permitidas até {MaxAssinaturas} assinaturas de hooks.");

        var segredo = entrada.Segredo?.Trim();
        if (string.IsNullOrEmpty(segredo)) segredo = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        else if (segredo.Length is < 16 or > 200) throw new RegraNegocioException("O segredo deve ter de 16 a 200 caracteres.");

        var a = new AssinaturaHook
        {
            EmpresaId = db.EmpresaIdAtual, UsuarioId = usuarioId, ChaveApiId = db.ChaveApiIdAtual, Evento = evento, Entidade = entidade,
            UrlDestino = url, SegredoProtegido = protetor.Proteger(segredo),
        };
        db.AssinaturasHook.Add(a);
        await db.SaveChangesAsync(ct);
        return new(a.Id, evento, entidade.ToString(), url, segredo);
    }

    public async Task<bool> CancelarAsync(long id, bool administrador, CancellationToken ct = default)
    {
        var a = await db.AssinaturasHook.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (a is null || (!administrador && a.UsuarioId != db.UsuarioIdAtual)) return false;
        a.Ativo = false;
        // O que ainda não saiu não será mais enviado.
        await db.EntregasHook.Where(e => e.AssinaturaHookId == id && e.Status == StatusEntregaHook.Pendente)
            .ExecuteUpdateAsync(s => s.SetProperty(e => e.Status, StatusEntregaHook.Falhou).SetProperty(e => e.UltimoErro, "Assinatura cancelada."), ct);
        await db.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<EntregaHookDto>> EntregasAsync(long assinaturaId, int top, CancellationToken ct = default)
    {
        top = Math.Clamp(top, 1, 200);
        var lista = await db.EntregasHook.AsNoTracking().Where(e => e.AssinaturaHookId == assinaturaId).OrderByDescending(e => e.Id).Take(top).ToListAsync(ct);
        return lista.Select(e => new EntregaHookDto(e.Id, e.Identificador, e.Evento, e.Entidade.ToString(), e.RegistroId, e.Status.ToString(), e.Tentativas,
            e.UltimoStatusHttp, e.UltimoErro, e.CriadoEm, e.EnviadaEm, e.ProximaTentativaEm)).ToList();
    }

    public async Task<object> AmostraAsync(string entidadeTexto, string evento, CancellationToken ct = default)
    {
        var entidade = LerEntidade(entidadeTexto);
        if (!CatalogoHooks.Valido(entidade, evento)) throw new RegraNegocioException($"O evento \"{evento}\" não existe para {entidade}.");
        await ExigirAcessoAsync(entidade, ct);

        // O último registro que o usuário enxerga (os filtros globais valem) ou, sem registros, um modelo vazio.
        object? registro = entidade switch
        {
            EntidadeAlvo.Cliente => await db.Clientes.AsNoTracking().OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct),
            EntidadeAlvo.PessoaContato => await db.PessoasContato.AsNoTracking().OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct),
            EntidadeAlvo.Negocio => await db.Negocios.AsNoTracking().OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct),
            EntidadeAlvo.Atividade => await db.Atividades.AsNoTracking().OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct),
            EntidadeAlvo.Proposta => await db.Propostas.AsNoTracking().OrderByDescending(x => x.Id).FirstOrDefaultAsync(ct),
            _ => null,
        };
        registro ??= entidade switch
        {
            EntidadeAlvo.Cliente => new Cliente { Nome = "Cliente de exemplo" },
            EntidadeAlvo.PessoaContato => new PessoaContato { Nome = "Contato de exemplo" },
            EntidadeAlvo.Negocio => new Negocio { Titulo = "Negócio de exemplo" },
            EntidadeAlvo.Atividade => new Atividade { Titulo = "Atividade de exemplo" },
            _ => new Proposta(),
        };
        var id = (registro as EntidadeBase)?.Id ?? 0;
        // O Zapier espera uma lista com um item de exemplo.
        return new[] { CorpoHook.MontarObjeto(Guid.Empty, evento, entidade, id, DateTime.UtcNow, registro, amostra: true) };
    }

    private static EntidadeAlvo LerEntidade(string? texto)
    {
        if (!Enum.TryParse<EntidadeAlvo>(texto?.Trim(), true, out var e) || !CatalogoHooks.Eventos.Any(x => x.Entidade == e.ToString()))
            throw new RegraNegocioException("Entidade inválida. Use Cliente, PessoaContato, Negocio, Atividade ou Proposta.");
        return e;
    }

    /// <summary>
    /// Quem assina precisa poder ver a entidade e enxergar todos os registros dela (o evento sai de qualquer registro da empresa;
    /// não é filtrado por dono). Administrador passa.
    /// </summary>
    private async Task ExigirAcessoAsync(EntidadeAlvo entidade, CancellationToken ct)
    {
        if (db.PerfilAtual == PerfilUsuario.Administrador) return;
        var matriz = db.PerfilAcessoIdAtual is { } perfil
            ? await permissoes.ObterMatrizAsync(db.EmpresaIdAtual, perfil, ct)
            : new Dictionary<string, PermissaoEfetiva>();
        var chave = entidade.ToString();
        if (!matriz.TryGetValue(chave, out var p) || !p.Ver)
            throw new AcessoNegadoException($"Sem permissão para ver {Rotulo(chave)}.");
        var escopo = entidade switch
        {
            EntidadeAlvo.Cliente => db.EscopoCliente,
            EntidadeAlvo.PessoaContato => db.EscopoContato,
            EntidadeAlvo.Negocio => db.EscopoNegocio,
            EntidadeAlvo.Atividade => db.EscopoAtividade,
            _ => db.EscopoProposta,
        };
        if (escopo != EscopoVisibilidade.Todos)
            throw new AcessoNegadoException($"Seu perfil só enxerga parte dos registros de {Rotulo(chave)}; os hooks enviam todos. Use um perfil com acesso a todos.");
    }

    private static string Rotulo(string chave) => CatalogoEntidades.Todas.FirstOrDefault(e => e.Chave == chave)?.Rotulo.ToLowerInvariant() ?? chave;

    private static AssinaturaHookDto Montar(AssinaturaHook a)
        => new(a.Id, a.Evento, a.Entidade.ToString(), a.UrlDestino, a.CriadoEm, a.UsuarioId, a.FalhasSeguidas, a.UltimaEntregaEm);
}
