using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class CamposRarosELgpd : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ConsentimentoTexto",
                table: "Campo",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ConsentimentoVersao",
                table: "Campo",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "DadoPessoal",
                table: "Campo",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "DataRelativaBase",
                table: "Campo",
                type: "character varying(250)",
                maxLength: 250,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "DataRelativaQuantidade",
                table: "Campo",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DataRelativaUnidade",
                table: "Campo",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RotuloEnUs",
                table: "Campo",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RotuloEs",
                table: "Campo",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ConsentimentoCampo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CampoId = table.Column<long>(type: "bigint", nullable: false),
                    EntidadeAlvo = table.Column<string>(type: "text", nullable: false),
                    RegistroId = table.Column<long>(type: "bigint", nullable: false),
                    Evento = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DataHora = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    VersaoTermo = table.Column<int>(type: "integer", nullable: false),
                    TextoTermo = table.Column<string>(type: "text", nullable: true),
                    Origem = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    UsuarioId = table.Column<long>(type: "bigint", nullable: true),
                    UsuarioNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Motivo = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConsentimentoCampo", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConsentimentoCampo_Campo_CampoId",
                        column: x => x.CampoId,
                        principalTable: "Campo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ConsentimentoCampo_CampoId",
                table: "ConsentimentoCampo",
                column: "CampoId");

            migrationBuilder.CreateIndex(
                name: "IX_ConsentimentoCampo_EntidadeAlvo_RegistroId_CampoId",
                table: "ConsentimentoCampo",
                columns: new[] { "EntidadeAlvo", "RegistroId", "CampoId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConsentimentoCampo");

            migrationBuilder.DropColumn(
                name: "ConsentimentoTexto",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "ConsentimentoVersao",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "DadoPessoal",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "DataRelativaBase",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "DataRelativaQuantidade",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "DataRelativaUnidade",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "RotuloEnUs",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "RotuloEs",
                table: "Campo");
        }
    }
}
