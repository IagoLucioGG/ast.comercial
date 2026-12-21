using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class OpcoesFunilEPrazoEtapa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "EtapaDesde",
                table: "Negocio",
                type: "timestamp with time zone",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            // O sistema não guardava a entrada na etapa: usa o melhor dado disponível (última atualização, senão a criação).
            migrationBuilder.Sql("UPDATE \"Negocio\" SET \"EtapaDesde\" = COALESCE(\"AtualizadoEm\", \"CriadoEm\");");

            migrationBuilder.AddColumn<DateTime>(
                name: "PrazoEtapaNotificadoEm",
                table: "Negocio",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PermiteKanban",
                table: "Funil",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "PermiteTabela",
                table: "Funil",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "PodeGanhar",
                table: "Funil",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "PodeGerarPropostas",
                table: "Funil",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "PodePerder",
                table: "Funil",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            // Negócios que já estão vencidos na implantação não disparam o gatilho "Vencido" em massa:
            // só quem vencer daqui para frente (ou entrar numa etapa nova) dispara.
            migrationBuilder.Sql("""
                UPDATE "Negocio" n SET "PrazoEtapaNotificadoEm" = now()
                FROM "EtapaFunil" e
                WHERE e."Id" = n."EtapaId" AND e."DiasParaExpirar" > 0 AND n."FechadoEm" IS NULL
                  AND n."EtapaDesde" + e."DiasParaExpirar" * interval '1 day' < now();
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Negocio_EtapaDesde",
                table: "Negocio",
                column: "EtapaDesde");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Negocio_EtapaDesde",
                table: "Negocio");

            migrationBuilder.DropColumn(
                name: "EtapaDesde",
                table: "Negocio");

            migrationBuilder.DropColumn(
                name: "PrazoEtapaNotificadoEm",
                table: "Negocio");

            migrationBuilder.DropColumn(
                name: "PermiteKanban",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "PermiteTabela",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "PodeGanhar",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "PodeGerarPropostas",
                table: "Funil");

            migrationBuilder.DropColumn(
                name: "PodePerder",
                table: "Funil");
        }
    }
}
