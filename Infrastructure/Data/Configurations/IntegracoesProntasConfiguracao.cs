using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AST.Comercial.Infrastructure.Data.Configurations;

public class ConexaoRdStationConfiguracao : IEntityTypeConfiguration<ConexaoRdStation>
{
    public void Configure(EntityTypeBuilder<ConexaoRdStation> builder)
    {
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Nome).IsRequired().HasMaxLength(150);
        builder.Property(c => c.Token).IsRequired().HasMaxLength(100);
        builder.Property(c => c.MapeamentoJson).IsRequired();
        builder.Property(c => c.UltimoErro).HasMaxLength(500);
        builder.HasIndex(c => c.Token).IsUnique();
        builder.HasIndex(c => c.EmpresaId);
        builder.HasOne<Funil>().WithMany().HasForeignKey(c => c.FunilId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<EtapaFunil>().WithMany().HasForeignKey(c => c.EtapaId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Usuario>().WithMany().HasForeignKey(c => c.ResponsavelId).OnDelete(DeleteBehavior.SetNull);
        builder.HasOne<Etiqueta>().WithMany().HasForeignKey(c => c.EtiquetaId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class EventoLeadRdStationConfiguracao : IEntityTypeConfiguration<EventoLeadRdStation>
{
    public void Configure(EntityTypeBuilder<EventoLeadRdStation> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Chave).IsRequired().HasMaxLength(300);
        builder.HasIndex(e => new { e.ConexaoRdStationId, e.Chave }).IsUnique();
        builder.HasOne(e => e.ConexaoRdStation).WithMany().HasForeignKey(e => e.ConexaoRdStationId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class ChaveApiConfiguracao : IEntityTypeConfiguration<ChaveApi>
{
    public void Configure(EntityTypeBuilder<ChaveApi> builder)
    {
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Nome).IsRequired().HasMaxLength(150);
        builder.Property(c => c.Prefixo).IsRequired().HasMaxLength(20);
        builder.Property(c => c.Hash).IsRequired().HasMaxLength(100);
        builder.HasIndex(c => c.Hash).IsUnique();
        builder.HasIndex(c => c.EmpresaId);
        builder.HasOne(c => c.Usuario).WithMany().HasForeignKey(c => c.UsuarioId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class AssinaturaHookConfiguracao : IEntityTypeConfiguration<AssinaturaHook>
{
    public void Configure(EntityTypeBuilder<AssinaturaHook> builder)
    {
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Evento).IsRequired().HasMaxLength(50);
        builder.Property(a => a.UrlDestino).IsRequired().HasMaxLength(2000);
        builder.Property(a => a.SegredoProtegido).IsRequired().HasMaxLength(1000);
        builder.HasIndex(a => new { a.EmpresaId, a.Entidade, a.Evento });
        builder.HasOne<Usuario>().WithMany().HasForeignKey(a => a.UsuarioId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ChaveApi>().WithMany().HasForeignKey(a => a.ChaveApiId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class EntregaHookConfiguracao : IEntityTypeConfiguration<EntregaHook>
{
    public void Configure(EntityTypeBuilder<EntregaHook> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Evento).IsRequired().HasMaxLength(50);
        builder.Property(e => e.Corpo).IsRequired();
        builder.Property(e => e.UltimoErro).HasMaxLength(500);
        builder.HasIndex(e => new { e.Status, e.ProximaTentativaEm });
        builder.HasIndex(e => e.AssinaturaHookId);
        builder.HasOne(e => e.AssinaturaHook).WithMany().HasForeignKey(e => e.AssinaturaHookId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class TokenAgendaConfiguracao : IEntityTypeConfiguration<TokenAgenda>
{
    public void Configure(EntityTypeBuilder<TokenAgenda> builder)
    {
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Token).IsRequired().HasMaxLength(100);
        builder.HasIndex(t => t.Token).IsUnique();
        builder.HasIndex(t => t.UsuarioId);
        builder.HasOne(t => t.Usuario).WithMany().HasForeignKey(t => t.UsuarioId).OnDelete(DeleteBehavior.Cascade);
    }
}
