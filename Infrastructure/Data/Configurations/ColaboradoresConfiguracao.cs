using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AST.Comercial.Infrastructure.Data.Configurations;

public class ColaboradorNegocioConfiguracao : IEntityTypeConfiguration<ColaboradorNegocio>
{
    public void Configure(EntityTypeBuilder<ColaboradorNegocio> builder)
    {
        builder.HasKey(c => new { c.NegocioId, c.UsuarioId });
        builder.HasOne(c => c.Negocio).WithMany(n => n.Colaboradores).HasForeignKey(c => c.NegocioId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(c => c.Usuario).WithMany().HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(c => c.UsuarioId);
    }
}

public class ColaboradorClienteConfiguracao : IEntityTypeConfiguration<ColaboradorCliente>
{
    public void Configure(EntityTypeBuilder<ColaboradorCliente> builder)
    {
        builder.HasKey(c => new { c.ClienteId, c.UsuarioId });
        builder.HasOne(c => c.Cliente).WithMany(n => n.Colaboradores).HasForeignKey(c => c.ClienteId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(c => c.Usuario).WithMany().HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(c => c.UsuarioId);
    }
}
