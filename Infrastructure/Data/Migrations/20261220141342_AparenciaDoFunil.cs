using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AparenciaDoFunil : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Cor",
                table: "Funil",
                type: "character varying(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CorGanhar",
                table: "Funil",
                type: "character varying(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CorPerder",
                table: "Funil",
                type: "character varying(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Icone",
                table: "Funil",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NomePlural",
                table: "Funil",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NomeSingular",
                table: "Funil",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TextoGanhar",
                table: "Funil",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TextoPerder",
                table: "Funil",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "UnidadeFeminina",
                table: "Funil",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Cor",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "CorGanhar",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "CorPerder",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "Icone",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "NomePlural",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "NomeSingular",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "TextoGanhar",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "TextoPerder",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "UnidadeFeminina",
                table: "Funil");
        }
    }
}
