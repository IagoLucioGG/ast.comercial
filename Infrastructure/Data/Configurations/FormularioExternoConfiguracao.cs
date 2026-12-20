using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AST.Comercial.Infrastructure.Data.Configurations;

public class FormularioExternoConfiguracao : IEntityTypeConfiguration<FormularioExterno>
{
    public void Configure(EntityTypeBuilder<FormularioExterno> builder)
    {
        builder.HasKey(f => f.Id);
        builder.Property(f => f.Nome).IsRequired().HasMaxLength(150);
        builder.Property(f => f.Token).IsRequired().HasMaxLength(100);
        builder.Property(f => f.Titulo).IsRequired().HasMaxLength(200);
        builder.Property(f => f.Introducao).HasMaxLength(2000);
        builder.Property(f => f.MensagemAgradecimento).HasMaxLength(2000);
        builder.Property(f => f.UrlRedirecionamento).HasMaxLength(500);
        builder.HasIndex(f => f.Token).IsUnique();
        builder.HasIndex(f => f.EmpresaId);
        builder.HasOne<Funil>().WithMany().HasForeignKey(f => f.FunilId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EtapaFunil>().WithMany().HasForeignKey(f => f.EtapaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Usuario>().WithMany().HasForeignKey(f => f.ResponsavelId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Etiqueta>().WithMany().HasForeignKey(f => f.EtiquetaId).OnDelete(DeleteBehavior.SetNull);
        builder.HasMany(f => f.Campos).WithOne(c => c.FormularioExterno).HasForeignKey(c => c.FormularioExternoId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class CampoFormularioExternoConfiguracao : IEntityTypeConfiguration<CampoFormularioExterno>
{
    public void Configure(EntityTypeBuilder<CampoFormularioExterno> builder)
    {
        builder.HasKey(c => c.Id);
        builder.Property(c => c.NomeCampoFixo).HasMaxLength(60);
        builder.Property(c => c.Rotulo).IsRequired().HasMaxLength(150);
        builder.HasIndex(c => c.FormularioExternoId);
        builder.HasOne(c => c.Campo).WithMany().HasForeignKey(c => c.CampoId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class EnvioFormularioExternoConfiguracao : IEntityTypeConfiguration<EnvioFormularioExterno>
{
    public void Configure(EntityTypeBuilder<EnvioFormularioExterno> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.ClienteNome).IsRequired().HasMaxLength(200);
        builder.Property(e => e.NegocioTitulo).IsRequired().HasMaxLength(300);
        builder.HasIndex(e => new { e.FormularioExternoId, e.CriadoEm });
        builder.HasOne(e => e.FormularioExterno).WithMany().HasForeignKey(e => e.FormularioExternoId).OnDelete(DeleteBehavior.Cascade);
    }
}
