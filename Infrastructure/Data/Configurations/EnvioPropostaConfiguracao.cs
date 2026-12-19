using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AST.Comercial.Infrastructure.Data.Configurations;

public class EnvioPropostaConfiguracao : IEntityTypeConfiguration<EnvioProposta>
{
    public void Configure(EntityTypeBuilder<EnvioProposta> builder)
    {
        builder.HasKey(e => e.Id);
        builder.HasOne(e => e.Proposta).WithMany().HasForeignKey(e => e.PropostaId).OnDelete(DeleteBehavior.Cascade);
        builder.Property(e => e.Canal).HasMaxLength(20);
        builder.Property(e => e.Situacao).HasMaxLength(20);
        builder.Property(e => e.Destinatarios).HasMaxLength(2000);
        builder.Property(e => e.Copia).HasMaxLength(2000);
        builder.Property(e => e.Assunto).HasMaxLength(300);
        builder.Property(e => e.Mensagem).HasColumnType("text");
        builder.Property(e => e.Erro).HasMaxLength(1000);
        builder.Property(e => e.UsuarioNome).HasMaxLength(200);
        builder.Property(e => e.Token).HasMaxLength(64).IsRequired();
        builder.HasIndex(e => new { e.PropostaId, e.Token }).IsUnique();
        builder.HasIndex(e => new { e.EmpresaId, e.PropostaId, e.CriadoEm });
    }
}

public class AberturaPropostaConfiguracao : IEntityTypeConfiguration<AberturaProposta>
{
    public void Configure(EntityTypeBuilder<AberturaProposta> builder)
    {
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Navegador).HasMaxLength(200);
        builder.Property(a => a.OrigemHash).HasMaxLength(64);
        builder.HasIndex(a => new { a.EmpresaId, a.PropostaId, a.Em });
    }
}
