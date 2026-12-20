using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AST.Comercial.Infrastructure.Data.Configurations;

public class GrupoParteKitConfiguracao : IEntityTypeConfiguration<GrupoParteKit>
{
    public void Configure(EntityTypeBuilder<GrupoParteKit> builder)
    {
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Nome).IsRequired().HasMaxLength(100);
        builder.HasOne<Produto>().WithMany().HasForeignKey(g => g.ProdutoId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(g => g.ProdutoId);
    }
}

public class ParteKitConfiguracao : IEntityTypeConfiguration<ParteKit>
{
    public void Configure(EntityTypeBuilder<ParteKit> builder)
    {
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Quantidade).HasPrecision(18, 4);
        builder.HasOne<Produto>().WithMany().HasForeignKey(p => p.ProdutoId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Produto>().WithMany().HasForeignKey(p => p.ProdutoParteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<GrupoParteKit>().WithMany().HasForeignKey(p => p.GrupoParteKitId).OnDelete(DeleteBehavior.SetNull);
        builder.HasIndex(p => p.ProdutoId);
        builder.HasIndex(p => p.ProdutoParteId);
    }
}

public class ParteItemConfiguracao : IEntityTypeConfiguration<ParteItem>
{
    public void Configure(EntityTypeBuilder<ParteItem> builder)
    {
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Nome).IsRequired().HasMaxLength(200);
        builder.Property(p => p.Codigo).HasMaxLength(50);
        builder.Property(p => p.Grupo).HasMaxLength(100);
        builder.Property(p => p.Quantidade).HasPrecision(18, 4);
        builder.Property(p => p.PrecoUnitario).HasPrecision(18, 2);
        builder.HasOne<ItemNegocio>().WithMany().HasForeignKey(p => p.ItemNegocioId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ItemProposta>().WithMany().HasForeignKey(p => p.ItemPropostaId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(p => p.ItemNegocioId);
        builder.HasIndex(p => p.ItemPropostaId);
    }
}
