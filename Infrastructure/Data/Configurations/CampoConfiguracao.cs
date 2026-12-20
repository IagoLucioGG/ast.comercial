using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AST.Comercial.Infrastructure.Data.Configurations;

public class CampoConfiguracao : IEntityTypeConfiguration<Campo>
{
    public void Configure(EntityTypeBuilder<Campo> builder)
    {
        
        builder.HasKey(c => c.Id);

        builder.Property(c => c.Nome).IsRequired().HasMaxLength(500);
        builder.Property(c => c.Chave).IsRequired().HasMaxLength(250);
        builder.Property(c => c.Descricao).HasMaxLength(500);
        builder.Property(c => c.Mascara).HasMaxLength(100);
        builder.Property(c => c.RotuloEnUs).HasMaxLength(500);
        builder.Property(c => c.RotuloEs).HasMaxLength(500);
        builder.Property(c => c.DataRelativaBase).HasMaxLength(250);
        builder.Property(c => c.DataRelativaUnidade).HasMaxLength(20);
        builder.Property(c => c.ConsentimentoTexto).HasColumnType("text");
        builder.Property(c => c.Formula).HasColumnType("text");
        builder.Property(c => c.FormulaVisibilidade).HasColumnType("text");
        builder.Property(c => c.FormulaObrigatoriedade).HasColumnType("text");
        builder.Property(c => c.FormulaSomenteLeitura).HasColumnType("text");
        builder.Property(c => c.ValorPadrao).HasColumnType("jsonb");
        builder.Property(c => c.FiltroItens).HasColumnType("text");
        builder.Property(c => c.FormulaFiltroItens).HasColumnType("text");

        builder.HasOne<ListaOpcoes>()
            .WithMany()
            .HasForeignKey(c => c.ListaOpcoesId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.Property(c => c.ValorMinimo).HasPrecision(18, 4);
        builder.Property(c => c.ValorMaximo).HasPrecision(18, 4);

        builder.HasOne(c => c.EtapaFunil)
            .WithMany()
            .HasForeignKey(c => c.EtapaFunilId)
            .OnDelete(DeleteBehavior.SetNull);

        // Chave única por empresa: cada tenant tem os próprios campos nativos (Negocio_Valor etc.).
        builder.HasIndex(c => new { c.EmpresaId, c.EntidadeAlvo, c.Chave }).IsUnique();
        builder.HasIndex(c => c.EntidadeAlvo);
    }
}




