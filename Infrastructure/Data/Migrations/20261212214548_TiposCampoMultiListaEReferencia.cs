using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <summary>
    /// MultiLista preenchível (ids das opções em bigint[]) e campo de referência a outro cadastro.
    /// Listas marcadas como "permite múltiplos" (flag que nunca foi aplicado) viram MultiLista, levando o valor já escolhido.
    /// </summary>
    public partial class TiposCampoMultiListaEReferencia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<long>>(
                name: "OpcoesValorIds",
                table: "ValorCampo",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<long>(
                name: "ReferenciaValorId",
                table: "ValorCampo",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EntidadeReferencia",
                table: "Campo",
                type: "text",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ValorCampo_ReferenciaValorId",
                table: "ValorCampo",
                column: "ReferenciaValorId");

            migrationBuilder.Sql("""
                UPDATE "ValorCampo" v
                SET "OpcoesValorIds" = ARRAY[v."OpcaoValorId"],
                    "ValorTextoGrande" = json_build_array(v."OpcaoValorNome")::text,
                    "OpcaoValorId" = NULL, "OpcaoValorNome" = NULL
                FROM "Campo" c
                WHERE c."Id" = v."CampoId" AND c."Tipo" = 'Lista' AND c."PermiteMultiplosValores" AND v."OpcaoValorId" IS NOT NULL;
                UPDATE "Campo" SET "Tipo" = 'MultiLista' WHERE "Tipo" = 'Lista' AND "PermiteMultiplosValores";
                UPDATE "Campo" SET "PermiteMultiplosValores" = ("Tipo" = 'MultiLista');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ValorCampo_ReferenciaValorId",
                table: "ValorCampo");

            migrationBuilder.DropColumn(
                name: "OpcoesValorIds",
                table: "ValorCampo");

            migrationBuilder.DropColumn(
                name: "ReferenciaValorId",
                table: "ValorCampo");

            migrationBuilder.DropColumn(
                name: "EntidadeReferencia",
                table: "Campo");
        }
    }
}
