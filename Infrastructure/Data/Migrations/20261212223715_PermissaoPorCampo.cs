using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class PermissaoPorCampo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<long>>(
                name: "EditavelPorEquipes",
                table: "Campo",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<List<long>>(
                name: "EditavelPorPerfis",
                table: "Campo",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<List<long>>(
                name: "EditavelPorUsuarios",
                table: "Campo",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<List<long>>(
                name: "ObrigatorioParaEquipes",
                table: "Campo",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<List<long>>(
                name: "ObrigatorioParaPerfis",
                table: "Campo",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<List<long>>(
                name: "ObrigatorioParaUsuarios",
                table: "Campo",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<List<long>>(
                name: "VisivelParaEquipes",
                table: "Campo",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<List<long>>(
                name: "VisivelParaPerfis",
                table: "Campo",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<List<long>>(
                name: "VisivelParaUsuarios",
                table: "Campo",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EditavelPorEquipes",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "EditavelPorPerfis",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "EditavelPorUsuarios",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "ObrigatorioParaEquipes",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "ObrigatorioParaPerfis",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "ObrigatorioParaUsuarios",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "VisivelParaEquipes",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "VisivelParaPerfis",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "VisivelParaUsuarios",
                table: "Campo");
        }
    }
}
