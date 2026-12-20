using AST.Comercial.Application.Ast;
using AST.Comercial.Application.Dtos;
using AST.Comercial.Application.Interfaces;
using AST.Comercial.Domain.Entidades;
using AST.Comercial.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace AST.Comercial.Application.Servicos;

/// <summary>
/// Carteira = o que o usuário tem como responsável e ainda está em andamento: clientes ativos, negócios abertos,
/// atividades não concluídas e propostas aguardando resposta (última revisão, fora os modelos).
/// A transferência usa o SaveChanges normal, então cada registro ganha a sua linha no histórico de alterações.
/// Quem pode chamar é decidido pelo MapaPermissaoRotas (Editar em Usuários).
/// </summary>
public class CarteiraUsuarioServico(AppDbContext db) : ICarteiraUsuarioServico
{
    // Filtros globais ignorados de propósito: o escopo de quem executa não pode esconder parte da carteira.
    // O isolamento por empresa e o Ativo ficam explícitos aqui.
    private IQueryable<Cliente> Clientes(long id)
        => db.Clientes.IgnoreQueryFilters().Where(c => c.EmpresaId == db.EmpresaIdAtual && c.Ativo && c.ResponsavelId == id);

    private IQueryable<Negocio> Negocios(long id)
        => db.Negocios.IgnoreQueryFilters().Where(n => n.EmpresaId == db.EmpresaIdAtual && n.Ativo && n.ResponsavelId == id).Abertos();

    private IQueryable<Atividade> Atividades(long id)
        => db.Atividades.IgnoreQueryFilters().Where(a => a.EmpresaId == db.EmpresaIdAtual && a.Ativo && a.ResponsavelId == id && !a.Concluida);

    private IQueryable<Proposta> Propostas(long id)
        => db.Propostas.IgnoreQueryFilters().Where(p => p.EmpresaId == db.EmpresaIdAtual && p.Ativo && p.ResponsavelId == id
            && !p.IsTemplate && p.UltimaRevisao && p.StatusResposta == StatusRespostaProposta.Aguardando);

    private Task<bool> ExisteAsync(long id, CancellationToken ct)
        => db.Usuarios.IgnoreQueryFilters().AnyAsync(u => u.Id == id && u.EmpresaId == db.EmpresaIdAtual, ct);

    public async Task<CarteiraUsuarioDto?> ObterAsync(long usuarioId, CancellationToken ct = default)
    {
        if (!await ExisteAsync(usuarioId, ct)) return null;
        return new CarteiraUsuarioDto(
            await Clientes(usuarioId).CountAsync(ct),
            await Negocios(usuarioId).CountAsync(ct),
            await Atividades(usuarioId).CountAsync(ct),
            await Propostas(usuarioId).CountAsync(ct));
    }

    public async Task<ResultadoTransferenciaDto?> TransferirAsync(long usuarioId, TransferirCarteiraRequest pedido, CancellationToken ct = default)
    {
        if (!await ExisteAsync(usuarioId, ct)) return null;

        if (!pedido.Clientes && !pedido.Negocios && !pedido.Atividades && !pedido.Propostas)
            throw new RegraNegocioException("Escolha o que transferir: clientes, negócios, atividades ou propostas.");
        if (pedido.DestinoId is not { } destinoId)
            throw new RegraNegocioException("Escolha o usuário que vai receber a carteira.");
        if (destinoId == usuarioId)
            throw new RegraNegocioException("O usuário que recebe precisa ser diferente de quem deixa a carteira.");

        var destino = await db.Usuarios.IgnoreQueryFilters().AsNoTracking()
            .Where(u => u.Id == destinoId && u.EmpresaId == db.EmpresaIdAtual)
            .Select(u => new { u.Ativo, u.Tipo })
            .FirstOrDefaultAsync(ct);
        if (destino is null) throw new RegraNegocioException("O usuário que recebe a carteira não existe.");
        if (!destino.Ativo) throw new RegraNegocioException("O usuário que recebe a carteira está inativo.");
        if (destino.Tipo != TipoUsuario.Normal) throw new RegraNegocioException("A carteira só pode ir para um usuário comum, não de integração.");

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        int clientes = 0, negocios = 0, atividades = 0, propostas = 0;

        if (pedido.Clientes)
            foreach (var c in await Clientes(usuarioId).ToListAsync(ct)) { c.ResponsavelId = destinoId; clientes++; }
        if (pedido.Negocios)
            foreach (var n in await Negocios(usuarioId).ToListAsync(ct)) { n.ResponsavelId = destinoId; negocios++; }
        if (pedido.Atividades)
            foreach (var a in await Atividades(usuarioId).ToListAsync(ct)) { a.ResponsavelId = destinoId; atividades++; }
        if (pedido.Propostas)
            foreach (var p in await Propostas(usuarioId).ToListAsync(ct)) { p.ResponsavelId = destinoId; propostas++; }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new ResultadoTransferenciaDto(clientes, negocios, atividades, propostas);
    }
}
