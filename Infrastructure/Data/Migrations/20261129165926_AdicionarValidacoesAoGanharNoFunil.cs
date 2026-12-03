using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AdicionarValidacoesAoGanharNoFunil : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ExigirContatoAoGanhar",
                table: "Funil",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ExigirDadosClienteAoGanhar",
                table: "Funil",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "ExigirItensAoGanhar",
                table: "Funil",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExigirContatoAoGanhar",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "ExigirDadosClienteAoGanhar",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "ExigirItensAoGanhar",
                table: "Funil");
        }
    }
}
