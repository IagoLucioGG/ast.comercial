using AST.Comercial.Application.Negocios;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.FormulariosExternos;

/// <summary>
/// Passos que as entradas públicas de dados (formulário externo, RD Station) compartilham:
/// rodízio de responsável, localização de cliente existente e origem do cadastro.
/// </summary>
public static class ApoioEntradaPublica
{
    /// <summary>
    /// Responsável fixo ou o próximo do rodízio. O bloqueio vale até o fim da transação: dois envios simultâneos
    /// não pegam o mesmo usuário. <paramref name="incrementar"/> grava o avanço do contador de quem chamou.
    /// </summary>
    public static async Task<long?> EscolherResponsavelAsync(
        AppDbContext db, long? responsavelFixo, IReadOnlyCollection<long> usuariosRodizio, long chaveBloqueio,
        Func<CancellationToken, Task<int>> lerContador, Func<CancellationToken, Task> incrementar, CancellationToken ct)
    {
        if (usuariosRodizio.Count == 0)
            return responsavelFixo is { } fixo && await db.Usuarios.AnyAsync(u => u.Id == fixo && u.Tipo == TipoUsuario.Normal, ct) ? fixo : null;

        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({chaveBloqueio})", ct);
        var contador = await lerContador(ct);
        var ativos = await db.Usuarios.AsNoTracking().Where(u => usuariosRodizio.Contains(u.Id) && u.Tipo == TipoUsuario.Normal).Select(u => u.Id).ToListAsync(ct);
        var ordem = usuariosRodizio.Where(ativos.Contains).ToList();
        if (ordem.Count == 0) return null;
        await incrementar(ct);
        return ordem[contador % ordem.Count];
    }

    /// <summary>Cliente já cadastrado: por CNPJ/CPF, depois por e-mail do cliente e por e-mail de um contato.</summary>
    public static async Task<Cliente?> LocalizarClienteAsync(AppDbContext db, Dictionary<string, object?> cliente, Dictionary<string, object?> contato, CancellationToken ct)
    {
        if (cliente.GetValueOrDefault("Documento") is string documento)
        {
            var variantes = DocumentoFiscal.Variantes(documento);
            var porDocumento = await db.Clientes.AsNoTracking().Where(c => c.Documento != null && variantes.Contains(c.Documento)).OrderBy(c => c.Id).FirstOrDefaultAsync(ct);
            if (porDocumento is not null) return porDocumento;
        }
        if (cliente.GetValueOrDefault("Email") is string email)
        {
            var minusculo = email.ToLowerInvariant();
            var porEmail = await db.Clientes.AsNoTracking().Where(c => c.Email != null && c.Email.ToLower() == minusculo).OrderBy(c => c.Id).FirstOrDefaultAsync(ct);
            if (porEmail is not null) return porEmail;
        }
        if (contato.GetValueOrDefault("Email") is string emailContato)
        {
            var minusculo = emailContato.ToLowerInvariant();
            var clienteId = await db.PessoasContato.AsNoTracking().Where(p => p.Email != null && p.Email.ToLower() == minusculo)
                .OrderBy(p => p.Id).Select(p => (long?)p.ClienteId).FirstOrDefaultAsync(ct);
            if (clienteId is { } id) return await db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        }
        return null;
    }

    /// <summary>Contato do cliente com o mesmo e-mail (ou CPF).</summary>
    public static async Task<PessoaContato?> LocalizarContatoAsync(AppDbContext db, long clienteId, string? email, string? documento, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(email))
        {
            var minusculo = email.Trim().ToLowerInvariant();
            var porEmail = await db.PessoasContato.AsNoTracking()
                .Where(p => p.ClienteId == clienteId && p.Email != null && p.Email.ToLower() == minusculo)
                .OrderBy(p => p.Id).FirstOrDefaultAsync(ct);
            if (porEmail is not null) return porEmail;
        }
        var variantes = DocumentoFiscal.Variantes(documento);
        if (variantes.Count > 0)
            return await db.PessoasContato.AsNoTracking()
                .Where(p => p.ClienteId == clienteId && p.Documento != null && variantes.Contains(p.Documento))
                .OrderBy(p => p.Id).FirstOrDefaultAsync(ct);
        return null;
    }

    /// <summary>
    /// Usuário de integração (chave de API ou token) com a opção "usar o existente ao criar cliente/contato" ligada
    /// (Usuario.DeduplicarCriacao, padrão desligada). Falso para qualquer outro usuário.
    /// </summary>
    public static async Task<bool> UsuarioDeduplicaAsync(AppDbContext db, CancellationToken ct)
        => db.IntegracaoAtual && db.UsuarioIdAtual is { } id && await db.Usuarios.AsNoTracking().AnyAsync(u => u.Id == id && u.DeduplicarCriacao, ct);

    /// <summary>Origem do cadastro com o nome dado (criada na primeira vez).</summary>
    public static async Task<long> ObterOrigemAsync(AppDbContext db, string nome, CancellationToken ct)
    {
        if (nome.Length > 150) nome = nome[..150];
        var id = await db.OrigensContato.AsNoTracking().Where(o => o.Nome == nome).Select(o => (long?)o.Id).FirstOrDefaultAsync(ct);
        if (id is not null) return id.Value;
        var ordem = (await db.OrigensContato.AsNoTracking().MaxAsync(o => (int?)o.Ordem, ct) ?? 0) + 1;
        var origem = new OrigemContato { EmpresaId = db.EmpresaIdAtual, Nome = nome, Ordem = ordem };
        db.OrigensContato.Add(origem);
        await db.SaveChangesAsync(ct);
        return origem.Id;
    }

    public static Delta<T> NovoDelta<T>(IEnumerable<KeyValuePair<string, object?>> propriedades) where T : class
    {
        var delta = new Delta<T>();
        foreach (var (nome, valor) in propriedades)
        {
            if (valor is null) continue;
            if (!delta.TrySetPropertyValue(nome, valor))
                throw new InvalidOperationException($"Não foi possível definir {typeof(T).Name}.{nome}.");
        }
        return delta;
    }
}
