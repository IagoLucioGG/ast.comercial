using AST.Comercial.Application.Interfaces;
using AST.Comercial.Infrastructure.Data;

namespace AST.Comercial.Infrastructure.Fusos;

public class FusoHorarioServico(AppDbContext db) : IFusoHorarioServico
{
    public Task<TimeZoneInfo> AtualAsync(CancellationToken ct = default)
        => FusoHorarioEmpresa.ObterAsync(db, db.EmpresaIdAtual, ct);

    public Task<TimeZoneInfo> ObterAsync(long empresaId, CancellationToken ct = default)
        => FusoHorarioEmpresa.ObterAsync(db, empresaId, ct);

    public void Invalidar(long empresaId) => FusoHorarioEmpresa.Invalidar(empresaId);

    public IReadOnlyList<FusoOpcaoDto> Opcoes() => FusoHorarioEmpresa.ListarOpcoes();
}
