using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AST.Comercial.Infrastructure.Data.Configurations;

public class ConsentimentoCampoConfiguracao : IEntityTypeConfiguration<ConsentimentoCampo>
{
    public void Configure(EntityTypeBuilder<ConsentimentoCampo> builder)
    {
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Evento).HasConversion<string>().HasMaxLength(20);
        builder.Property(c => c.TextoTermo).HasColumnType("text");
        builder.Property(c => c.Origem).IsRequired().HasMaxLength(60);
        builder.Property(c => c.UsuarioNome).HasMaxLength(200);
        builder.Property(c => c.Motivo).HasMaxLength(500);
        builder.HasOne(c => c.Campo).WithMany().HasForeignKey(c => c.CampoId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(c => new { c.EntidadeAlvo, c.RegistroId, c.CampoId });
    }
}
