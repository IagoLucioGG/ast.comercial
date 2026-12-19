using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class EnviosAberturasProposta : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AberturasExternas",
                table: "Proposta",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "AberturaProposta",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PropostaId = table.Column<long>(type: "bigint", nullable: false),
                    EnvioPropostaId = table.Column<long>(type: "bigint", nullable: true),
                    Em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Navegador = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    OrigemHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AberturaProposta", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EnvioProposta",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PropostaId = table.Column<long>(type: "bigint", nullable: false),
                    Canal = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Destinatarios = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Copia = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    Assunto = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Mensagem = table.Column<string>(type: "text", nullable: true),
                    ComPdf = table.Column<bool>(type: "boolean", nullable: false),
                    Situacao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Erro = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    UsuarioId = table.Column<long>(type: "bigint", nullable: true),
                    UsuarioNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Token = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    Aberturas = table.Column<int>(type: "integer", nullable: false),
                    PrimeiraAberturaEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UltimaAberturaEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnvioProposta", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EnvioProposta_Proposta_PropostaId",
                        column: x => x.PropostaId,
                        principalTable: "Proposta",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AberturaProposta_EmpresaId_PropostaId_Em",
                table: "AberturaProposta",
                columns: new[] { "EmpresaId", "PropostaId", "Em" });

            migrationBuilder.CreateIndex(
                name: "IX_EnvioProposta_EmpresaId_PropostaId_CriadoEm",
                table: "EnvioProposta",
                columns: new[] { "EmpresaId", "PropostaId", "CriadoEm" });

            migrationBuilder.CreateIndex(
                name: "IX_EnvioProposta_PropostaId_Token",
                table: "EnvioProposta",
                columns: new[] { "PropostaId", "Token" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AberturaProposta");

            migrationBuilder.DropTable(
                name: "EnvioProposta");

            migrationBuilder.DropColumn(
                name: "AberturasExternas",
                table: "Proposta");
        }
    }
}
