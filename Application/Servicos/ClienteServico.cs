using AST.Comercial.Application.Clientes;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Application.Negocios;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.AspNetCore.OData.Deltas;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

public class ClienteServico(AppDbContext db, IFilaAutomacaoPublicador publicador) : IClienteServico
{
    /// <summary>No máximo 100 clientes por consulta (uma página da lista).</summary>
    public async Task<IReadOnlyList<ResumoClienteDto>> ResumoAsync(IReadOnlyCollection<long> ids, CancellationToken ct = default)
    {
        var lista = ids.Distinct().Take(100).ToList();
        if (lista.Count == 0) return [];
        // Os filtros globais (empresa e visibilidade) valem nas três consultas.
        var negocios = await db.Negocios.AsNoTracking()
            .Where(n => lista.Contains(n.ClienteId) && n.FechadoEm == null && (n.Status == null || n.Status.TipoBase == TipoStatusNegocio.Aberto))
            .GroupBy(n => n.ClienteId)
            .Select(g => new { Id = g.Key, Qtd = g.Count(), Valor = g.Sum(n => n.Valor ?? 0m) })
            .ToDictionaryAsync(x => x.Id, ct);
        var ultimas = await db.Atividades.AsNoTracking()
            .Where(a => a.ClienteId != null && lista.Contains(a.ClienteId.Value) && a.Concluida && a.ConcluidaEm != null)
            .GroupBy(a => a.ClienteId!.Value)
            .Select(g => new { Id = g.Key, Em = g.Max(a => a.ConcluidaEm) })
            .ToDictionaryAsync(x => x.Id, x => x.Em, ct);
        var proximas = await db.Atividades.AsNoTracking()
            .Where(a => a.ClienteId != null && lista.Contains(a.ClienteId.Value) && !a.Concluida && a.DataVencimento != null)
            .GroupBy(a => a.ClienteId!.Value)
            .Select(g => new { Id = g.Key, Em = g.Min(a => a.DataVencimento) })
            .ToDictionaryAsync(x => x.Id, x => x.Em, ct);
        return lista.Select(id => new ResumoClienteDto(id,
            negocios.TryGetValue(id, out var n) ? n.Qtd : 0, n?.Valor ?? 0m,
            ultimas.GetValueOrDefault(id), proximas.GetValueOrDefault(id))).ToList();
    }

    public IQueryable<Cliente> ObterTodos()
        => db.Clientes.AsNoTracking();

    public async Task<Cliente?> ObterPorIdAsync(long id, CancellationToken ct = default)
        => await db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);

    public async Task<Cliente> CriarAsync(Delta<Cliente> delta, CancellationToken ct = default,
        VerificacaoDuplicidade duplicidade = VerificacaoDuplicidade.Nenhuma)
    {
        var cliente = new Cliente { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(cliente);
        cliente.EmpresaId = db.EmpresaIdAtual;
        // Usuário de integração com a opção ligada: o cliente existente (mesmo CNPJ/CPF ou e-mail) é reaproveitado, sem criar outro.
        if (await FormulariosExternos.ApoioEntradaPublica.UsuarioDeduplicaAsync(db, ct)
            && await FormulariosExternos.ApoioEntradaPublica.LocalizarClienteAsync(db,
                new() { ["Documento"] = cliente.Documento, ["Email"] = cliente.Email }, [], ct) is { } existente)
            return existente;
        cliente.ResponsavelId ??= db.UsuarioIdAtual;
        if (cliente.ResponsavelId is { } resp && !await db.Usuarios.AnyAsync(u => u.Id == resp, ct))
            throw new RegraNegocioException("O responsável informado não existe.");
        await ValidarDuplicidadeAsync(cliente, null, duplicidade, ct);

        db.Clientes.Add(cliente);
        await db.SaveChangesAsync(ct);

        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = cliente.EmpresaId,
            RegistroId = cliente.Id,
            EntidadeAlvo = "Cliente",
            Gatilho = "Criado",
            DisparadoPor = db.UsuarioAtual
        }, ct);

        return cliente;
    }

    public async Task<Cliente?> AtualizarAsync(long id, Delta<Cliente> delta, CancellationToken ct = default,
        VerificacaoDuplicidade duplicidade = VerificacaoDuplicidade.Nenhuma)
    {
        var cliente = await db.Clientes.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cliente is null) return null;

        var (nomeAntes, documentoAntes) = (cliente.Nome, cliente.Documento);
        delta.Patch(cliente);
        // Só confere quando nome ou documento mudaram: editar outro campo de um cadastro antigo repetido não deve falhar.
        if (cliente.Nome != nomeAntes || cliente.Documento != documentoAntes)
            await ValidarDuplicidadeAsync(cliente, id, duplicidade, ct);
        await db.SaveChangesAsync(ct);

        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = cliente.EmpresaId,
            RegistroId = cliente.Id,
            EntidadeAlvo = "Cliente",
            Gatilho = "Editado",
            DisparadoPor = db.UsuarioAtual
        }, ct);

        return cliente;
    }

    /// <summary>
    /// CNPJ/CPF repetido é sempre bloqueado (422). Nome repetido (sem diferenciar maiúsculas) gera conflito (409)
    /// que o usuário pode confirmar. Não faz nada com <see cref="VerificacaoDuplicidade.Nenhuma"/>.
    /// </summary>
    private async Task ValidarDuplicidadeAsync(Cliente cliente, long? idAtual, VerificacaoDuplicidade verificacao, CancellationToken ct)
    {
        if (verificacao == VerificacaoDuplicidade.Nenhuma) return;
        var outroId = idAtual ?? 0;

        var variantes = DocumentoFiscal.Variantes(cliente.Documento);
        if (variantes.Count > 0)
        {
            var existente = await db.Clientes.AsNoTracking()
                .Where(c => c.Id != outroId && c.Documento != null && variantes.Contains(c.Documento))
                .Select(c => new { c.Id, c.Nome }).FirstOrDefaultAsync(ct);
            if (existente is not null)
                throw new RegraNegocioException($"Já existe o cliente \"{existente.Nome}\" (nº {existente.Id}) com este CNPJ/CPF.");
        }

        if (verificacao == VerificacaoDuplicidade.Verificar && !string.IsNullOrWhiteSpace(cliente.Nome))
        {
            var nome = cliente.Nome.Trim().ToLower();
            var existente = await db.Clientes.AsNoTracking()
                .Where(c => c.Id != outroId && c.Nome.ToLower() == nome)
                .Select(c => new { c.Id, c.Nome }).FirstOrDefaultAsync(ct);
            if (existente is not null)
                throw new ConflitoNegocioException($"Já existe um cliente chamado \"{existente.Nome}\" (nº {existente.Id}).");
        }
    }

    public async Task<bool> RemoverAsync(long id, CancellationToken ct = default)
    {
        var cliente = await db.Clientes.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cliente is null) return false;

        cliente.Ativo = false;
        await db.SaveChangesAsync(ct);

        await publicador.PublicarEventoAsync(new EventoAutomacao
        {
            EmpresaId = cliente.EmpresaId,
            RegistroId = cliente.Id,
            EntidadeAlvo = "Cliente",
            Gatilho = "Removido",
            DisparadoPor = db.UsuarioAtual
        }, ct);

        return true;
    }

    public IQueryable<OrigemContato> ObterOrigens()
        => db.OrigensContato.AsNoTracking();

    public async Task<OrigemContato> CriarOrigemAsync(Delta<OrigemContato> delta, CancellationToken ct = default)
    {
        var entidade = new OrigemContato { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        db.OrigensContato.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<OrigemContato?> AtualizarOrigemAsync(long id, Delta<OrigemContato> delta, CancellationToken ct = default)
    {
        var entidade = await db.OrigensContato.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return null;
        delta.Patch(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverOrigemAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.OrigensContato.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public IQueryable<StatusCliente> ObterStatusClientes()
        => db.StatusClientes.AsNoTracking();

    public async Task<StatusCliente> CriarStatusAsync(Delta<StatusCliente> delta, CancellationToken ct = default)
    {
        var entidade = new StatusCliente { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        db.StatusClientes.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<StatusCliente?> AtualizarStatusAsync(long id, Delta<StatusCliente> delta, CancellationToken ct = default)
    {
        var entidade = await db.StatusClientes.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return null;
        delta.Patch(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverStatusAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.StatusClientes.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public IQueryable<RamoAtividade> ObterRamos()
        => db.RamosAtividade.AsNoTracking();

    public async Task<RamoAtividade> CriarRamoAsync(Delta<RamoAtividade> delta, CancellationToken ct = default)
    {
        var entidade = new RamoAtividade { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        db.RamosAtividade.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<RamoAtividade?> AtualizarRamoAsync(long id, Delta<RamoAtividade> delta, CancellationToken ct = default)
    {
        var entidade = await db.RamosAtividade.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return null;
        delta.Patch(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverRamoAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.RamosAtividade.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    public IQueryable<PorteEmpresa> ObterPortes()
        => db.PortesEmpresa.AsNoTracking();

    public async Task<PorteEmpresa> CriarPorteAsync(Delta<PorteEmpresa> delta, CancellationToken ct = default)
    {
        var entidade = new PorteEmpresa { EmpresaId = db.EmpresaIdAtual };
        delta.Patch(entidade);
        db.PortesEmpresa.Add(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<PorteEmpresa?> AtualizarPorteAsync(long id, Delta<PorteEmpresa> delta, CancellationToken ct = default)
    {
        var entidade = await db.PortesEmpresa.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return null;
        delta.Patch(entidade);
        await db.SaveChangesAsync(ct);
        return entidade;
    }

    public async Task<bool> RemoverPorteAsync(long id, CancellationToken ct = default)
    {
        var entidade = await db.PortesEmpresa.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (entidade is null) return false;
        entidade.Ativo = false;
        await db.SaveChangesAsync(ct);
        return true;
    }
}
