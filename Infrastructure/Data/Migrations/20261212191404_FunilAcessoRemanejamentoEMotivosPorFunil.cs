using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class FunilAcessoRemanejamentoEMotivosPorFunil : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "PodeRemanejar",
                table: "PermissaoPerfil",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<List<long>>(
                name: "Funis",
                table: "MotivoPerda",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<List<long>>(
                name: "EquipesPermitidas",
                table: "Funil",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<List<long>>(
                name: "FunisDestino",
                table: "Funil",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<bool>(
                name: "GanharSomenteUltimaEtapa",
                table: "Funil",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<List<long>>(
                name: "PerfisPermitidos",
                table: "Funil",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<string>(
                name: "Remanejamento",
                table: "Funil",
                type: "text",
                nullable: false,
                defaultValue: "Todos");

            migrationBuilder.AddColumn<List<long>>(
                name: "UsuariosPermitidos",
                table: "Funil",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            // Remanejar segue o editar de negócios nos perfis existentes (como ganhar/perder).
            migrationBuilder.Sql("UPDATE \"PermissaoPerfil\" SET \"PodeRemanejar\" = \"PodeEditar\" WHERE \"Entidade\" = 'Negocio';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PodeRemanejar",
                table: "PermissaoPerfil");

            migrationBuilder.DropColumn(
                name: "Funis",
                table: "MotivoPerda");

            migrationBuilder.DropColumn(
                name: "EquipesPermitidas",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "FunisDestino",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "GanharSomenteUltimaEtapa",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "PerfisPermitidos",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "Remanejamento",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "UsuariosPermitidos",
                table: "Funil");
        }
    }
}
