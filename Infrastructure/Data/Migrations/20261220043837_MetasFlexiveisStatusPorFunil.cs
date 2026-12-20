using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class MetasFlexiveisStatusPorFunil : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Agregacao",
                table: "Meta",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CampoData",
                table: "Meta",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CampoValor",
                table: "Meta",
                type: "character varying(80)",
                maxLength: 80,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Cor",
                table: "Meta",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Entidade",
                table: "Meta",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FiltrosJson",
                table: "Meta",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<List<long>>(
                name: "StatusNegocioIds",
                table: "Funil",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<long>(
                name: "StatusNegocioPadraoId",
                table: "Funil",
                type: "bigint",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Agregacao",
                table: "Meta");

            migrationBuilder.DropColumn(
                name: "CampoData",
                table: "Meta");

            migrationBuilder.DropColumn(
                name: "CampoValor",
                table: "Meta");

            migrationBuilder.DropColumn(
                name: "Cor",
                table: "Meta");

            migrationBuilder.DropColumn(
                name: "Entidade",
                table: "Meta");

            migrationBuilder.DropColumn(
                name: "FiltrosJson",
                table: "Meta");

            migrationBuilder.DropColumn(
                name: "StatusNegocioIds",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "StatusNegocioPadraoId",
                table: "Funil");
        }
    }
}
