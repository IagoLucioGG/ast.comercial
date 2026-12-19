using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AST.Comercial.Infrastructure.Data.Configurations;

public class PropostaConfiguracao : IEntityTypeConfiguration<Proposta>
{
    public void Configure(EntityTypeBuilder<Proposta> builder)
    {
        
        builder.HasKey(p => p.Id);

        builder.Property(p => p.Titulo).HasMaxLength(300);
        builder.Property(p => p.Descricao).HasMaxLength(2000);
        builder.Property(p => p.Observacoes).HasMaxLength(2000);
        builder.Property(p => p.ModalFrete).HasMaxLength(100);
        builder.Property(p => p.PrazoEntrega).HasMaxLength(200);
        builder.Property(p => p.FormaPagamento).HasMaxLength(200);
        builder.Property(p => p.NomeArquivo).HasMaxLength(300);
        builder.Property(p => p.UrlDocumento).HasMaxLength(1000);
        builder.Property(p => p.Chave).HasMaxLength(200);
        builder.Property(p => p.StatusResposta).HasMaxLength(20).HasDefaultValueSql("'Aguardando'");
        builder.Property(p => p.RespondidaIp).HasMaxLength(64);
        builder.Property(p => p.RespondidaPorNome).HasMaxLength(200);
        builder.Property(p => p.RespondidaPorEmail).HasMaxLength(254);
        builder.Property(p => p.MotivoRecusa).HasMaxLength(1000);
        builder.Property(p => p.Valor).HasPrecision(18, 2);
        builder.Property(p => p.Desconto).HasPrecision(18, 2);
        builder.Property(p => p.CustoFrete).HasPrecision(18, 2);
        builder.Property(p => p.CodigoFonteHeader).HasColumnType("text");
        builder.Property(p => p.CodigoFonteFooter).HasColumnType("text");
        builder.Property(p => p.CodigoFonteBody).HasColumnType("text");
        builder.Property(p => p.CodigoFontePreview).HasColumnType("text");
        builder.Property(p => p.CodigoFonteCapa).HasColumnType("text");

        builder.HasOne(p => p.Cliente)
            .WithMany()
            .HasForeignKey(p => p.ClienteId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(p => p.Negocio)
            .WithMany(n => n.Propostas)
            .HasForeignKey(p => p.NegocioId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(p => p.NegocioId);
        builder.HasIndex(p => p.ClienteId);
        builder.HasIndex(p => p.IsTemplate);
        builder.HasIndex(p => p.StatusAprovacao);
        builder.Property(p => p.Tipo).HasMaxLength(20).HasDefaultValueSql("'Proposta'");
        builder.Property(p => p.Prefixo).HasMaxLength(10);

        builder.HasOne(p => p.PessoaContato)
            .WithMany()
            .HasForeignKey(p => p.PessoaContatoId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(p => p.ModeloDocumento)
            .WithMany()
            .HasForeignKey(p => p.ModeloDocumentoId)
            .OnDelete(DeleteBehavior.SetNull);

        builder.HasIndex(p => p.PessoaContatoId);
        // Código único por empresa e tipo (as revisões repetem o número com revisão diferente); modelos não têm número.
        builder.Property(p => p.AssinaturaAceite).HasColumnType("text");
        builder.Property(p => p.AceiteDocumentoHash).HasMaxLength(64);
        builder.Property(p => p.AceiteNavegador).HasMaxLength(300);
        builder.HasIndex(p => new { p.EmpresaId, p.Tipo, p.Numero, p.Revisao })
            .IsUnique()
            .HasFilter("\"IsTemplate\" = false AND \"Numero\" IS NOT NULL");
        builder.HasIndex(p => p.Chave).IsUnique();
    }
}

public class NumeracaoPropostaConfiguracao : IEntityTypeConfiguration<NumeracaoProposta>
{
    public void Configure(EntityTypeBuilder<NumeracaoProposta> builder)
    {
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Tipo).HasMaxLength(20);
        builder.Property(n => n.Prefixo).HasMaxLength(10).IsRequired();
        builder.HasIndex(n => new { n.EmpresaId, n.Tipo }).IsUnique();
    }
}

