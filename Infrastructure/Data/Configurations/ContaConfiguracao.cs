using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AST.Comercial.Infrastructure.Data.Configurations;

public class RegistroEmailConfiguracao : IEntityTypeConfiguration<RegistroEmail>
{
    public void Configure(EntityTypeBuilder<RegistroEmail> builder)
    {
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Para).IsRequired().HasMaxLength(2000);
        builder.Property(r => r.Copia).HasMaxLength(2000);
        builder.Property(r => r.CopiaOculta).HasMaxLength(254);
        builder.Property(r => r.Assunto).IsRequired().HasMaxLength(300);
        builder.Property(r => r.Origem).IsRequired().HasMaxLength(20);
        builder.Property(r => r.Situacao).HasMaxLength(20);
        builder.Property(r => r.Erro).HasMaxLength(500);
        builder.HasIndex(r => new { r.EmpresaId, r.CriadoEm });
    }
}

public class LiberacaoSuporteConfiguracao : IEntityTypeConfiguration<LiberacaoSuporte>
{
    public void Configure(EntityTypeBuilder<LiberacaoSuporte> builder)
    {
        builder.HasKey(l => l.Id);
        builder.Property(l => l.LiberadoPorNome).IsRequired().HasMaxLength(200);
        builder.Property(l => l.Motivo).IsRequired().HasMaxLength(300);
        builder.Property(l => l.Modo).HasMaxLength(20);
        builder.Property(l => l.RevogadaPorNome).HasMaxLength(200);
        builder.HasIndex(l => new { l.EmpresaId, l.ExpiraEm });
    }
}

public class EventoSuporteConfiguracao : IEntityTypeConfiguration<EventoSuporte>
{
    public void Configure(EntityTypeBuilder<EventoSuporte> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Tipo).IsRequired().HasMaxLength(20);
        builder.Property(e => e.Autor).IsRequired().HasMaxLength(200);
        builder.Property(e => e.Detalhe).HasMaxLength(500);
        builder.HasIndex(e => new { e.EmpresaId, e.Em });
        builder.HasIndex(e => e.LiberacaoSuporteId);
    }
}
