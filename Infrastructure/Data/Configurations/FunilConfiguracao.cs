using AST.Comercial.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace AST.Comercial.Infrastructure.Data.Configurations;

public class FunilConfiguracao : IEntityTypeConfiguration<Funil>
{
    public void Configure(EntityTypeBuilder<Funil> builder)
    {
        
        builder.HasKey(f => f.Id);

        builder.Property(f => f.Nome).IsRequired().HasMaxLength(150);
        builder.Property(f => f.Descricao).HasMaxLength(500);
        builder.Property(f => f.NomeSingular).HasMaxLength(60);
        builder.Property(f => f.NomePlural).HasMaxLength(60);
        builder.Property(f => f.Icone).HasMaxLength(80);
        builder.Property(f => f.Cor).HasMaxLength(7);
        builder.Property(f => f.TextoGanhar).HasMaxLength(30);
        builder.Property(f => f.TextoPerder).HasMaxLength(30);
        builder.Property(f => f.CorGanhar).HasMaxLength(7);
        builder.Property(f => f.CorPerder).HasMaxLength(7);
        builder.Property(f => f.ProibirRetornoEtapa).HasDefaultValue(false);
        builder.Property(f => f.ExigirTodasEtapas).HasDefaultValue(false);
        builder.Property(f => f.ExigirContatoAoGanhar).HasDefaultValue(false);
        builder.Property(f => f.ExigirItensAoGanhar).HasDefaultValue(false);
        builder.Property(f => f.ExigirDadosClienteAoGanhar).HasDefaultValue(false);
        builder.Property(f => f.ExigirMotivoAoPerder).HasDefaultValue(false);
        builder.Property(f => f.PodeGanhar).HasDefaultValue(true).HasSentinel(true);
        builder.Property(f => f.PodePerder).HasDefaultValue(true).HasSentinel(true);
        builder.Property(f => f.PodeGerarPropostas).HasDefaultValue(true).HasSentinel(true);
        builder.Property(f => f.PodeMesclarNegocios).HasDefaultValue(true).HasSentinel(true);
        builder.Property(f => f.PermiteKanban).HasDefaultValue(true).HasSentinel(true);
        builder.Property(f => f.PermiteTabela).HasDefaultValue(true).HasSentinel(true);
        builder.Property(f => f.DestacarNaoLidos).HasDefaultValue(false);
        builder.Property(f => f.AutomacoesComUsuarioAutomacao).HasDefaultValue(false);
        builder.Property(f => f.AbrirJanelaProdutoAoAdicionar).HasDefaultValue(false);
        builder.Property(f => f.AbrirPropostasEmTelaCheia).HasDefaultValue(false);
    }
}




