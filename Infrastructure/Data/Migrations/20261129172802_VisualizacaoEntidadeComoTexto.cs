using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class VisualizacaoEntidadeComoTexto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Sem alteração de esquema: VisualizacaoSalva.EntidadeAlvo já era coluna de texto (o enum era gravado como string).
            // A migration existe para manter o snapshot do modelo em dia.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}

