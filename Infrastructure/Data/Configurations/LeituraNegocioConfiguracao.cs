using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AST.Comercial.Infrastructure.Data.Configurations;

public class LeituraNegocioConfiguracao : IEntityTypeConfiguration<LeituraNegocio>
{
    public void Configure(EntityTypeBuilder<LeituraNegocio> builder)
    {
        builder.HasKey(l => new { l.UsuarioId, l.NegocioId });
        builder.HasOne<Usuario>().WithMany().HasForeignKey(l => l.UsuarioId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Negocio>().WithMany().HasForeignKey(l => l.NegocioId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(l => l.NegocioId);
    }
}