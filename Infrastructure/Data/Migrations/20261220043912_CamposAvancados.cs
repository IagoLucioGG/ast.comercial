using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class CamposAvancados : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<List<long>>(
                name: "VisivelParaEquipes",
                table: "SecaoFormulario",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<List<long>>(
                name: "VisivelParaPerfis",
                table: "SecaoFormulario",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<List<long>>(
                name: "VisivelParaUsuarios",
                table: "SecaoFormulario",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<bool>(
                name: "Inativa",
                table: "OpcaoCampo",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<long>(
                name: "ItemListaOpcoesId",
                table: "OpcaoCampo",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ArquivoTamanhoMaximoMb",
                table: "Campo",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<List<string>>(
                name: "ArquivoTiposPermitidos",
                table: "Campo",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<string>(
                name: "FiltroItens",
                table: "Campo",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FormulaFiltroItens",
                table: "Campo",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "ListaOpcoesId",
                table: "Campo",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ArquivoCampo",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    CampoId = table.Column<long>(type: "bigint", nullable: false),
                    NomeOriginal = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    TipoConteudo = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Tamanho = table.Column<long>(type: "bigint", nullable: false),
                    ChaveArmazenamento = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    EnviadoPorUsuarioId = table.Column<long>(type: "bigint", nullable: true),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArquivoCampo", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ArquivoCampo_Campo_CampoId",
                        column: x => x.CampoId,
                        principalTable: "Campo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ListaOpcoes",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Descricao = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ListaOpcoes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ItemListaOpcoes",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ListaOpcoesId = table.Column<long>(type: "bigint", nullable: false),
                    Rotulo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    Cor = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    Inativo = table.Column<bool>(type: "boolean", nullable: false),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ItemListaOpcoes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ItemListaOpcoes_ListaOpcoes_ListaOpcoesId",
                        column: x => x.ListaOpcoesId,
                        principalTable: "ListaOpcoes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OpcaoCampo_ItemListaOpcoesId",
                table: "OpcaoCampo",
                column: "ItemListaOpcoesId");

            migrationBuilder.CreateIndex(
                name: "IX_Campo_ListaOpcoesId",
                table: "Campo",
                column: "ListaOpcoesId");

            migrationBuilder.CreateIndex(
                name: "IX_ArquivoCampo_CampoId",
                table: "ArquivoCampo",
                column: "CampoId");

            migrationBuilder.CreateIndex(
                name: "IX_ItemListaOpcoes_ListaOpcoesId_Ordem",
                table: "ItemListaOpcoes",
                columns: new[] { "ListaOpcoesId", "Ordem" });

            migrationBuilder.CreateIndex(
                name: "IX_ListaOpcoes_EmpresaId_Nome",
                table: "ListaOpcoes",
                columns: new[] { "EmpresaId", "Nome" });

            migrationBuilder.AddForeignKey(
                name: "FK_Campo_ListaOpcoes_ListaOpcoesId",
                table: "Campo",
                column: "ListaOpcoesId",
                principalTable: "ListaOpcoes",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Campo_ListaOpcoes_ListaOpcoesId",
                table: "Campo");

            migrationBuilder.DropTable(
                name: "ArquivoCampo");

            migrationBuilder.DropTable(
                name: "ItemListaOpcoes");

            migrationBuilder.DropTable(
                name: "ListaOpcoes");

            migrationBuilder.DropIndex(
                name: "IX_OpcaoCampo_ItemListaOpcoesId",
                table: "OpcaoCampo");

            migrationBuilder.DropIndex(
                name: "IX_Campo_ListaOpcoesId",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "VisivelParaEquipes",
                table: "SecaoFormulario");

            migrationBuilder.DropColumn(
                name: "VisivelParaPerfis",
                table: "SecaoFormulario");

            migrationBuilder.DropColumn(
                name: "VisivelParaUsuarios",
                table: "SecaoFormulario");

            migrationBuilder.DropColumn(
                name: "Inativa",
                table: "OpcaoCampo");

            migrationBuilder.DropColumn(
                name: "ItemListaOpcoesId",
                table: "OpcaoCampo");

            migrationBuilder.DropColumn(
                name: "ArquivoTamanhoMaximoMb",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "ArquivoTiposPermitidos",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "FiltroItens",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "FormulaFiltroItens",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "ListaOpcoesId",
                table: "Campo");
        }
    }
}
