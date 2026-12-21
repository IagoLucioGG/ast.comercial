using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class MesclagemRegistros : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "PodeMesclar",
                table: "PermissaoPerfil",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Perfis que já existem: quem já pode excluir passa a poder mesclar (mesclar elimina um dos registros).
            migrationBuilder.Sql(
                "UPDATE \"PermissaoPerfil\" SET \"PodeMesclar\" = \"PodeExcluir\" WHERE \"Entidade\" IN ('Cliente', 'PessoaContato', 'Negocio');");

            migrationBuilder.AddColumn<bool>(
                name: "PodeMesclarNegocios",
                table: "Funil",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.CreateTable(
                name: "ChaveExternaMesclada",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EntidadeAlvo = table.Column<string>(type: "text", nullable: false),
                    ChaveOrigem = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RegistroMantidoId = table.Column<long>(type: "bigint", nullable: false),
                    RegistroRemovidoId = table.Column<long>(type: "bigint", nullable: false),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChaveExternaMesclada", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ChaveExternaMesclada_EmpresaId_EntidadeAlvo_ChaveOrigem",
                table: "ChaveExternaMesclada",
                columns: new[] { "EmpresaId", "EntidadeAlvo", "ChaveOrigem" });

            migrationBuilder.CreateIndex(
                name: "IX_ChaveExternaMesclada_EntidadeAlvo_RegistroMantidoId",
                table: "ChaveExternaMesclada",
                columns: new[] { "EntidadeAlvo", "RegistroMantidoId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ChaveExternaMesclada");

            migrationBuilder.DropColumn(
                name: "PodeMesclar",
                table: "PermissaoPerfil");

            migrationBuilder.DropColumn(
                name: "PodeMesclarNegocios",
                table: "Funil");
        }
    }
}
