using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AssinaturaVencimentoProposta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "AceiteDocumentoHash",
                table: "Proposta",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AceiteNavegador",
                table: "Proposta",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AssinaturaAceite",
                table: "Proposta",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "AvisoVencimentoEm",
                table: "Proposta",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ExpiracaoNotificadaEm",
                table: "Proposta",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AceiteDocumentoHash",
                table: "Proposta");

            migrationBuilder.DropColumn(
                name: "AceiteNavegador",
                table: "Proposta");

            migrationBuilder.DropColumn(
                name: "AssinaturaAceite",
                table: "Proposta");

            migrationBuilder.DropColumn(
                name: "AvisoVencimentoEm",
                table: "Proposta");

            migrationBuilder.DropColumn(
                name: "ExpiracaoNotificadaEm",
                table: "Proposta");
        }
    }
}
