using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class KanbanNaoLidosEUsuarioAutomacao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "UsuarioAutomacao",
                table: "Usuario",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<long>(
                name: "NegocioId",
                table: "RegistroAlteracao",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "AbrirJanelaProdutoAoAdicionar",
                table: "Funil",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "AbrirPropostasEmTelaCheia",
                table: "Funil",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "AutomacoesComUsuarioAutomacao",
                table: "Funil",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<List<string>>(
                name: "CamposCard",
                table: "Funil",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<bool>(
                name: "DestacarNaoLidos",
                table: "Funil",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "LeituraNegocio",
                columns: table => new
                {
                    UsuarioId = table.Column<long>(type: "bigint", nullable: false),
                    NegocioId = table.Column<long>(type: "bigint", nullable: false),
                    AbertoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UltimoRegistroId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeituraNegocio", x => new { x.UsuarioId, x.NegocioId });
                    table.ForeignKey(
                        name: "FK_LeituraNegocio_Negocio_NegocioId",
                        column: x => x.NegocioId,
                        principalTable: "Negocio",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_LeituraNegocio_Usuario_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuario",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RegistroAlteracao_NegocioId_Id",
                table: "RegistroAlteracao",
                columns: new[] { "NegocioId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_LeituraNegocio_NegocioId",
                table: "LeituraNegocio",
                column: "NegocioId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "LeituraNegocio");

            migrationBuilder.DropIndex(
                name: "IX_RegistroAlteracao_NegocioId_Id",
                table: "RegistroAlteracao");

            migrationBuilder.DropColumn(
                name: "UsuarioAutomacao",
                table: "Usuario");

            migrationBuilder.DropColumn(
                name: "NegocioId",
                table: "RegistroAlteracao");

            migrationBuilder.DropColumn(
                name: "AbrirJanelaProdutoAoAdicionar",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "AbrirPropostasEmTelaCheia",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "AutomacoesComUsuarioAutomacao",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "CamposCard",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "DestacarNaoLidos",
                table: "Funil");
        }
    }
}
