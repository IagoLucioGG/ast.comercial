using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class FormulariosPorFunil : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "FormularioId",
                table: "Funil",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "FormularioRapidoId",
                table: "Funil",
                type: "bigint",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FormularioId",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "FormularioRapidoId",
                table: "Funil");
        }
    }
}
