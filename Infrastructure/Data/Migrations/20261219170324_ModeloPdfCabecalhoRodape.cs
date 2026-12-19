using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ModeloPdfCabecalhoRodape : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AlturaCabecalho",
                table: "ModeloDocumento",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "AlturaRodape",
                table: "ModeloDocumento",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "NumerarPaginas",
                table: "ModeloDocumento",
                type: "boolean",
                nullable: false,
                defaultValue: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AlturaCabecalho",
                table: "ModeloDocumento");

            migrationBuilder.DropColumn(
                name: "AlturaRodape",
                table: "ModeloDocumento");

            migrationBuilder.DropColumn(
                name: "NumerarPaginas",
                table: "ModeloDocumento");
        }
    }
}
