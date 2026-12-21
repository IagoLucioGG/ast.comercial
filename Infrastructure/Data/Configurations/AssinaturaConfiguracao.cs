using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
namespace AST.Comercial.Infrastructure.Data.Configurations;
public class ConfiguracaoAssinaturaConfiguracao : IEntityTypeConfiguration<ConfiguracaoAssinatura>
{
    public void Configure(EntityTypeBuilder<ConfiguracaoAssinatura> builder)
    {
        builder.HasKey(c => c.Id);
        builder.HasIndex(c => c.EmpresaId).IsUnique();
        builder.Property(c => c.Provedor).IsRequired().HasMaxLength(30);
        builder.Property(c => c.Cofre).HasMaxLength(100);
        builder.Property(c => c.TokenCifrado).HasMaxLength(2000);
        builder.Property(c => c.ChaveSecretaCifrada).HasMaxLength(2000);
        builder.Property(c => c.SegredoWebhookCifrado).HasMaxLength(2000);
    }
}
public class EnvelopeAssinaturaConfiguracao : IEntityTypeConfiguration<EnvelopeAssinatura>
{
    public void Configure(EntityTypeBuilder<EnvelopeAssinatura> builder)
    {
        builder.HasKey(e => e.Id);
        builder.HasOne(e => e.Proposta).WithMany().HasForeignKey(e => e.PropostaId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(e => e.Provedor).IsRequired().HasMaxLength(30);
        builder.Property(e => e.EnvelopeIdExterno).IsRequired().HasMaxLength(100);
        builder.Property(e => e.DocumentoHash).HasMaxLength(64);
        builder.Property(e => e.UsuarioNome).HasMaxLength(200);
        builder.Property(e => e.MotivoRecusa).HasMaxLength(1000);
        builder.Property(e => e.PdfAssinadoChave).HasMaxLength(200);
        builder.Property(e => e.PdfAssinadoNome).HasMaxLength(200);
        builder.HasIndex(e => new { e.Provedor, e.EnvelopeIdExterno });
        builder.HasIndex(e => new { e.EmpresaId, e.PropostaId, e.CriadoEm });
        builder.HasIndex(e => e.Status);
        builder.HasMany(e => e.Signatarios).WithOne(s => s.Envelope).HasForeignKey(s => s.EnvelopeAssinaturaId).OnDelete(DeleteBehavior.Cascade);
    }
}
public class SignatarioAssinaturaConfiguracao : IEntityTypeConfiguration<SignatarioAssinatura>
{
    public void Configure(EntityTypeBuilder<SignatarioAssinatura> builder)
    {
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Nome).IsRequired().HasMaxLength(200);
        builder.Property(s => s.Email).IsRequired().HasMaxLength(254);
        builder.Property(s => s.IdExterno).HasMaxLength(100);
        builder.HasIndex(s => s.EnvelopeAssinaturaId);
    }
}
