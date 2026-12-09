using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Colaboradores de negócios e clientes. Os filtros globais garantem que só se lê ou altera registro visível;
/// ao alterar, o registro pai é marcado como editado, então o escopo de edição do perfil também vale
/// (validado no SaveChanges) e a alteração entra no histórico do registro.
/// </summary>
public class ColaboradorServico(AppDbContext db) : IColaboradorServico
{
    private const int Maximo = 30;

    public async Task<IReadOnlyList<ColaboradorDto>> ListarDoNegocioAsync(long negocioId, CancellationToken ct = default)
    {
        if (!await db.Negocios.AnyAsync(n => n.Id == negocioId, ct))
            throw new KeyNotFoundException($"Negócio {negocioId} não encontrado.");
        return await db.ColaboradoresNegocio.AsNoTracking()
            .Where(c => c.NegocioId == negocioId && c.Usuario.Ativo)
            .OrderBy(c => c.Usuario.Nome)
            .Select(c => new ColaboradorDto(c.UsuarioId, c.Usuario.Nome, c.Usuario.FotoUrl))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ColaboradorDto>> DefinirDoNegocioAsync(long negocioId, IReadOnlyCollection<long> usuarioIds, CancellationToken ct = default)
    {
        var negocio = await db.Negocios.FirstOrDefaultAsync(n => n.Id == negocioId, ct)
            ?? throw new KeyNotFoundException($"Negócio {negocioId} não encontrado.");
        var desejados = await ValidarUsuariosAsync(usuarioIds, negocio.ResponsavelId, ct);

        var atuais = await db.ColaboradoresNegocio.Where(c => c.NegocioId == negocioId).ToListAsync(ct);
        db.ColaboradoresNegocio.RemoveRange(atuais.Where(c => !desejados.Contains(c.UsuarioId)));
        foreach (var id in desejados.Where(id => atuais.All(c => c.UsuarioId != id)))
            db.ColaboradoresNegocio.Add(new ColaboradorNegocio { NegocioId = negocioId, UsuarioId = id });

        negocio.AtualizadoEm = DateTime.UtcNow; // marca o negócio como editado (escopo de edição + histórico)
        await db.SaveChangesAsync(ct);
        return await ListarDoNegocioAsync(negocioId, ct);
    }

    public async Task<IReadOnlyList<ColaboradorDto>> ListarDoClienteAsync(long clienteId, CancellationToken ct = default)
    {
        if (!await db.Clientes.AnyAsync(c => c.Id == clienteId, ct))
            throw new KeyNotFoundException($"Cliente {clienteId} não encontrado.");
        return await db.ColaboradoresCliente.AsNoTracking()
            .Where(c => c.ClienteId == clienteId && c.Usuario.Ativo)
            .OrderBy(c => c.Usuario.Nome)
            .Select(c => new ColaboradorDto(c.UsuarioId, c.Usuario.Nome, c.Usuario.FotoUrl))
            .ToListAsync(ct);
    }

    public async Task<IReadOnlyList<ColaboradorDto>> DefinirDoClienteAsync(long clienteId, IReadOnlyCollection<long> usuarioIds, CancellationToken ct = default)
    {
        var cliente = await db.Clientes.FirstOrDefaultAsync(c => c.Id == clienteId, ct)
            ?? throw new KeyNotFoundException($"Cliente {clienteId} não encontrado.");
        var desejados = await ValidarUsuariosAsync(usuarioIds, cliente.ResponsavelId, ct);

        var atuais = await db.ColaboradoresCliente.Where(c => c.ClienteId == clienteId).ToListAsync(ct);
        db.ColaboradoresCliente.RemoveRange(atuais.Where(c => !desejados.Contains(c.UsuarioId)));
        foreach (var id in desejados.Where(id => atuais.All(c => c.UsuarioId != id)))
            db.ColaboradoresCliente.Add(new ColaboradorCliente { ClienteId = clienteId, UsuarioId = id });

        cliente.AtualizadoEm = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return await ListarDoClienteAsync(clienteId, ct);
    }

    /// <summary>Usuários ativos, com login, da empresa. O responsável não entra como colaborador.</summary>
    private async Task<HashSet<long>> ValidarUsuariosAsync(IReadOnlyCollection<long> usuarioIds, long? responsavelId, CancellationToken ct)
    {
        var desejados = usuarioIds.Where(id => id > 0 && id != responsavelId).ToHashSet();
        if (desejados.Count > Maximo) throw new RegraNegocioException($"Informe no máximo {Maximo} colaboradores.");
        var validos = await db.Usuarios.Where(u => desejados.Contains(u.Id) && u.Tipo == TipoUsuario.Normal).Select(u => u.Id).ToListAsync(ct);
        if (validos.Count != desejados.Count) throw new RegraNegocioException("Algum colaborador informado não existe ou está inativo.");
        return desejados;
    }
}
