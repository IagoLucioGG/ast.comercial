using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class EmailAutomacaoEAprovacao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "NotificarAprovadores",
                table: "FluxoAprovacao",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "NotificarSolicitante",
                table: "FluxoAprovacao",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "Notificar",
                table: "AprovadorNivel",
                type: "boolean",
                nullable: false,
                defaultValue: true); // aprovadores que já existem passam a valer como "recebe o aviso" quando a regra ligar a opção
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "NotificarAprovadores",
                table: "FluxoAprovacao");

            migrationBuilder.DropColumn(
                name: "NotificarSolicitante",
                table: "FluxoAprovacao");

            migrationBuilder.DropColumn(
                name: "Notificar",
                table: "AprovadorNivel");
        }
    }
}
