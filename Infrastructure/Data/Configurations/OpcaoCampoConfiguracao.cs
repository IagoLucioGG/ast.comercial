using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AST.Comercial.Infrastructure.Data.Configurations;

public class OpcaoCampoConfiguracao : IEntityTypeConfiguration<OpcaoCampo>
{
    public void Configure(EntityTypeBuilder<OpcaoCampo> builder)
    {
        
        builder.HasKey(o => o.Id);

        builder.Property(o => o.Valor).IsRequired().HasMaxLength(200);
        builder.Property(o => o.Rotulo).IsRequired().HasMaxLength(200);
        builder.Property(o => o.Cor).HasMaxLength(20);

        builder.HasOne(o => o.Campo)
            .WithMany(c => c.Opcoes)
            .HasForeignKey(o => o.CampoId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(o => new { o.CampoId, o.Ordem });
        builder.HasIndex(o => o.ItemListaOpcoesId);
    }
}

public class ListaOpcoesConfiguracao : IEntityTypeConfiguration<ListaOpcoes>
{
    public void Configure(EntityTypeBuilder<ListaOpcoes> builder)
    {
        builder.HasKey(l => l.Id);
        builder.Property(l => l.Nome).IsRequired().HasMaxLength(200);
        builder.Property(l => l.Descricao).HasMaxLength(500);
        builder.HasIndex(l => new { l.EmpresaId, l.Nome });
    }
}

public class ItemListaOpcoesConfiguracao : IEntityTypeConfiguration<ItemListaOpcoes>
{
    public void Configure(EntityTypeBuilder<ItemListaOpcoes> builder)
    {
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Rotulo).IsRequired().HasMaxLength(200);
        builder.Property(i => i.Cor).HasMaxLength(20);
        builder.HasOne(i => i.ListaOpcoes).WithMany(l => l.Itens).HasForeignKey(i => i.ListaOpcoesId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(i => new { i.ListaOpcoesId, i.Ordem });
    }
}

public class ArquivoCampoConfiguracao : IEntityTypeConfiguration<ArquivoCampo>
{
    public void Configure(EntityTypeBuilder<ArquivoCampo> builder)
    {
        builder.HasKey(a => a.Id);
        builder.Property(a => a.NomeOriginal).IsRequired().HasMaxLength(300);
        builder.Property(a => a.TipoConteudo).IsRequired().HasMaxLength(150);
        builder.Property(a => a.ChaveArmazenamento).IsRequired().HasMaxLength(300);
        builder.HasOne(a => a.Campo).WithMany().HasForeignKey(a => a.CampoId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(a => a.CampoId);
    }
}




