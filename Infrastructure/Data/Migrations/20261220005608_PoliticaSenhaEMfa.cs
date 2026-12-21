using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class PoliticaSenhaEMfa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "MfaAtivo",
                table: "Usuario",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "MfaBloqueadoAte",
                table: "Usuario",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MfaSegredoCifrado",
                table: "Usuario",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MfaTentativasFalhas",
                table: "Usuario",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<long>(
                name: "MfaUltimoPasso",
                table: "Usuario",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SenhaAlteradaEm",
                table: "Usuario",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "MfaObrigatorio",
                table: "Empresa",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "SenhaAvisoDias",
                table: "Empresa",
                type: "integer",
                nullable: false,
                defaultValue: 7);

            migrationBuilder.AddColumn<bool>(
                name: "SenhaExigeMaiuscula",
                table: "Empresa",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "SenhaExigeMinuscula",
                table: "Empresa",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "SenhaExigeNumero",
                table: "Empresa",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "SenhaExigeSimbolo",
                table: "Empresa",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "SenhaExpiracaoDias",
                table: "Empresa",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "SenhaHistoricoQtd",
                table: "Empresa",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "SenhaTamanhoMinimo",
                table: "Empresa",
                type: "integer",
                nullable: false,
                defaultValue: 8);

            migrationBuilder.CreateTable(
                name: "CodigoRecuperacaoMfa",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UsuarioId = table.Column<long>(type: "bigint", nullable: false),
                    Hash = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UsadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CodigoRecuperacaoMfa", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CodigoRecuperacaoMfa_Usuario_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuario",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "HistoricoSenha",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UsuarioId = table.Column<long>(type: "bigint", nullable: false),
                    Hash = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HistoricoSenha", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HistoricoSenha_Usuario_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuario",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CodigoRecuperacaoMfa_UsuarioId_Hash",
                table: "CodigoRecuperacaoMfa",
                columns: new[] { "UsuarioId", "Hash" });

            migrationBuilder.CreateIndex(
                name: "IX_HistoricoSenha_UsuarioId_CriadoEm",
                table: "HistoricoSenha",
                columns: new[] { "UsuarioId", "CriadoEm" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CodigoRecuperacaoMfa");

            migrationBuilder.DropTable(
                name: "HistoricoSenha");

            migrationBuilder.DropColumn(
                name: "MfaAtivo",
                table: "Usuario");

            migrationBuilder.DropColumn(
                name: "MfaBloqueadoAte",
                table: "Usuario");

            migrationBuilder.DropColumn(
                name: "MfaSegredoCifrado",
                table: "Usuario");

            migrationBuilder.DropColumn(
                name: "MfaTentativasFalhas",
                table: "Usuario");

            migrationBuilder.DropColumn(
                name: "MfaUltimoPasso",
                table: "Usuario");

            migrationBuilder.DropColumn(
                name: "SenhaAlteradaEm",
                table: "Usuario");

            migrationBuilder.DropColumn(
                name: "MfaObrigatorio",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "SenhaAvisoDias",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "SenhaExigeMaiuscula",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "SenhaExigeMinuscula",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "SenhaExigeNumero",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "SenhaExigeSimbolo",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "SenhaExpiracaoDias",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "SenhaHistoricoQtd",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "SenhaTamanhoMinimo",
                table: "Empresa");
        }
    }
}
