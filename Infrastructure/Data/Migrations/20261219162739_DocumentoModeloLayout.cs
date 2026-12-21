using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class DocumentoModeloLayout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DocumentoGeradoEm",
                table: "Proposta",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CabecalhoHtml",
                table: "ModeloDocumento",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MargemInferior",
                table: "ModeloDocumento",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MargemLateral",
                table: "ModeloDocumento",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MargemSuperior",
                table: "ModeloDocumento",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "QuebraEntreSecoes",
                table: "ModeloDocumento",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "RodapeHtml",
                table: "ModeloDocumento",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DocumentoGeradoEm",
                table: "Proposta");

            migrationBuilder.DropColumn(
                name: "CabecalhoHtml",
                table: "ModeloDocumento");

            migrationBuilder.DropColumn(
                name: "MargemInferior",
                table: "ModeloDocumento");

            migrationBuilder.DropColumn(
                name: "MargemLateral",
                table: "ModeloDocumento");

            migrationBuilder.DropColumn(
                name: "MargemSuperior",
                table: "ModeloDocumento");

            migrationBuilder.DropColumn(
                name: "QuebraEntreSecoes",
                table: "ModeloDocumento");

            migrationBuilder.DropColumn(
                name: "RodapeHtml",
                table: "ModeloDocumento");
        }
    }
}
