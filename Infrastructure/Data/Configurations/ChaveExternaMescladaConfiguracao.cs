using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AST.Comercial.Infrastructure.Data.Configurations;

public class ChaveExternaMescladaConfiguracao : IEntityTypeConfiguration<ChaveExternaMesclada>
{
    public void Configure(EntityTypeBuilder<ChaveExternaMesclada> builder)
    {
        builder.HasKey(c => c.Id);
        builder.Property(c => c.ChaveOrigem).IsRequired().HasMaxLength(200);
        builder.HasIndex(c => new { c.EmpresaId, c.EntidadeAlvo, c.ChaveOrigem });
        builder.HasIndex(c => new { c.EntidadeAlvo, c.RegistroMantidoId });
    }
}
