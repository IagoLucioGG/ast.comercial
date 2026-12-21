using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AST.Comercial.Infrastructure.Data.Configurations;

public class AtividadeConfiguracao : IEntityTypeConfiguration<Atividade>
{
    public void Configure(EntityTypeBuilder<Atividade> builder)
    {
        builder.HasKey(a => a.Id);

        builder.Property(a => a.Titulo).IsRequired().HasMaxLength(200);
        builder.Property(a => a.Descricao).HasMaxLength(2000);

        builder.HasOne(a => a.Cliente)
            .WithMany(c => c.Atividades)
            .HasForeignKey(a => a.ClienteId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(a => a.PessoaContato)
            .WithMany(p => p.Atividades)
            .HasForeignKey(a => a.PessoaContatoId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(a => a.Negocio)
            .WithMany(n => n.Atividades)
            .HasForeignKey(a => a.NegocioId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(a => a.Responsavel)
            .WithMany()
            .HasForeignKey(a => a.ResponsavelId)
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasOne(a => a.TipoAtividade)
            .WithMany()
            .HasForeignKey(a => a.TipoAtividadeId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(a => a.TipoAtividadeId);
        builder.HasIndex(a => a.ResponsavelId);
        builder.HasIndex(a => a.DataVencimento);
        builder.HasIndex(a => a.Concluida);
        builder.HasIndex(a => a.ClienteId);
        builder.HasIndex(a => a.PessoaContatoId);
        builder.HasIndex(a => a.NegocioId);
    }
}

public class TipoAtividadeConfiguracao : IEntityTypeConfiguration<TipoAtividade>
{
    public void Configure(EntityTypeBuilder<TipoAtividade> builder)
    {
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Nome).IsRequired().HasMaxLength(150);
        builder.Property(t => t.Icone).HasMaxLength(80);
        builder.Property(t => t.Cor).HasMaxLength(7);
        builder.HasIndex(t => new { t.EmpresaId, t.Ordem });
    }
}

public class TipoInteracaoConfiguracao : IEntityTypeConfiguration<TipoInteracao>
{
    public void Configure(EntityTypeBuilder<TipoInteracao> builder)
    {
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Nome).IsRequired().HasMaxLength(150);
        builder.Property(t => t.Icone).HasMaxLength(80);
        builder.Property(t => t.Cor).HasMaxLength(7);
        builder.HasIndex(t => new { t.EmpresaId, t.Ordem });
    }
}
