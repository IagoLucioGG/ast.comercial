using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AST.Comercial.Infrastructure.Data.Configurations;

public class HistoricoSenhaConfiguracao : IEntityTypeConfiguration<HistoricoSenha>
{
    public void Configure(EntityTypeBuilder<HistoricoSenha> builder)
    {
        builder.HasKey(h => h.Id);
        builder.Property(h => h.Hash).IsRequired().HasMaxLength(500);
        builder.HasOne(h => h.Usuario).WithMany().HasForeignKey(h => h.UsuarioId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(h => new { h.UsuarioId, h.CriadoEm });
    }
}

public class CodigoRecuperacaoMfaConfiguracao : IEntityTypeConfiguration<CodigoRecuperacaoMfa>
{
    public void Configure(EntityTypeBuilder<CodigoRecuperacaoMfa> builder)
    {
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Hash).IsRequired().HasMaxLength(100);
        builder.HasOne(c => c.Usuario).WithMany().HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(c => new { c.UsuarioId, c.Hash });
    }
}
