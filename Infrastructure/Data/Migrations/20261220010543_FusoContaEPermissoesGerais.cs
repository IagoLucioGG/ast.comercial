using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class FusoContaEPermissoesGerais : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "PodeConfigurarEtiquetas",
                table: "PerfilAcesso",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "PodeConfigurarGrades",
                table: "PerfilAcesso",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "PodeExportar",
                table: "PerfilAcesso",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "PodeImportar",
                table: "PerfilAcesso",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "VerAtividadesDeTodos",
                table: "PerfilAcesso",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<string>(
                name: "FusoHorario",
                table: "Empresa",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "America/Sao_Paulo");

            // O horário do gatilho "Periodicamente" era gravado em UTC e passa a ser o relógio da conta (fuso da empresa).
            // Toda empresa começa em America/Sao_Paulo: converte o HH:mm gravado para manter o mesmo instante de execução
            // (ProximaExecucao já está em UTC e não muda).
            migrationBuilder.Sql("""
                UPDATE "Automacao"
                SET "HorarioExecucao" = (((CURRENT_DATE + "HorarioExecucao") AT TIME ZONE 'UTC') AT TIME ZONE 'America/Sao_Paulo')::time
                WHERE "Gatilho" = 'Periodicamente' AND "HorarioExecucao" IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Volta o horário do "Periodicamente" para UTC (relógio de America/Sao_Paulo → UTC).
            migrationBuilder.Sql("""
                UPDATE "Automacao"
                SET "HorarioExecucao" = (((CURRENT_DATE + "HorarioExecucao") AT TIME ZONE 'America/Sao_Paulo') AT TIME ZONE 'UTC')::time
                WHERE "Gatilho" = 'Periodicamente' AND "HorarioExecucao" IS NOT NULL;
                """);

            migrationBuilder.DropColumn(
                name: "PodeConfigurarEtiquetas",
                table: "PerfilAcesso");

            migrationBuilder.DropColumn(
                name: "PodeConfigurarGrades",
                table: "PerfilAcesso");

            migrationBuilder.DropColumn(
                name: "PodeExportar",
                table: "PerfilAcesso");

            migrationBuilder.DropColumn(
                name: "PodeImportar",
                table: "PerfilAcesso");

            migrationBuilder.DropColumn(
                name: "VerAtividadesDeTodos",
                table: "PerfilAcesso");

            migrationBuilder.DropColumn(
                name: "FusoHorario",
                table: "Empresa");
        }
    }
}
