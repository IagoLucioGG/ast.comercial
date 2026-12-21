using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ModelosPorEquipeEFunil : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<long>>(
                name: "EquipesPermitidas",
                table: "ModeloDocumento",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'::bigint[]");

            migrationBuilder.AddColumn<List<long>>(
                name: "FunisPadrao",
                table: "ModeloDocumento",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'::bigint[]");

            migrationBuilder.AddColumn<List<long>>(
                name: "FunisPermitidos",
                table: "ModeloDocumento",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'::bigint[]");
        
            // A equipe única do modelo (campo antigo) passa para a lista de equipes.
            migrationBuilder.Sql("UPDATE \"ModeloDocumento\" SET \"EquipesPermitidas\" = ARRAY[\"EquipeId\"] WHERE \"EquipeId\" IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EquipesPermitidas",
                table: "ModeloDocumento");

            migrationBuilder.DropColumn(
                name: "FunisPadrao",
                table: "ModeloDocumento");

            migrationBuilder.DropColumn(
                name: "FunisPermitidos",
                table: "ModeloDocumento");
        }
    }
}
