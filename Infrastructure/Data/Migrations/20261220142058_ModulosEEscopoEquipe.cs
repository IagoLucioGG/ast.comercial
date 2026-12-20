using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ModulosEEscopoEquipe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ClientesDeNegociosDaEquipe",
                table: "PerfilAcesso",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ModulosDesativados",
                table: "PerfilAcesso",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "ModulosDesativados",
                table: "Empresa",
                type: "character varying(200)",
                maxLength: 200,
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ClientesDeNegociosDaEquipe",
                table: "PerfilAcesso");

            migrationBuilder.DropColumn(
                name: "ModulosDesativados",
                table: "PerfilAcesso");

            migrationBuilder.DropColumn(
                name: "ModulosDesativados",
                table: "Empresa");
        }
    }
}
