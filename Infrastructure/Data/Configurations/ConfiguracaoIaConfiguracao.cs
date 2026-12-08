using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AST.Comercial.Infrastructure.Data.Configurations;

public class ConfiguracaoIaConfiguracao : IEntityTypeConfiguration<ConfiguracaoIa>
{
    public void Configure(EntityTypeBuilder<ConfiguracaoIa> builder)
    {
        builder.HasKey(c => c.Id);
        builder.HasIndex(c => c.EmpresaId).IsUnique();
        builder.Property(c => c.Habilitado).HasDefaultValue(false);
        builder.Property(c => c.UrlBase).IsRequired().HasMaxLength(300);
        builder.Property(c => c.Modelo).IsRequired().HasMaxLength(100);
        builder.Property(c => c.ChaveApi).HasMaxLength(500);
        builder.Property(c => c.MaxTokensResposta).HasDefaultValue(800);
    }
}
