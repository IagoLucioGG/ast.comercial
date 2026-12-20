using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class KitsECamposDeProduto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "EhKit",
                table: "Produto",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "PrecoPelasPartes",
                table: "Produto",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<List<long>>(
                name: "GruposProdutoReferencia",
                table: "Campo",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.AddColumn<bool>(
                name: "UsarComoFiltroProduto",
                table: "Campo",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<List<long>>(
                name: "ValeParaGruposProduto",
                table: "Campo",
                type: "bigint[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.CreateTable(
                name: "GrupoParteKit",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProdutoId = table.Column<long>(type: "bigint", nullable: false),
                    Nome = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ApenasUm = table.Column<bool>(type: "boolean", nullable: false),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GrupoParteKit", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GrupoParteKit_Produto_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produto",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ParteItem",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ItemNegocioId = table.Column<long>(type: "bigint", nullable: true),
                    ItemPropostaId = table.Column<long>(type: "bigint", nullable: true),
                    ParteKitId = table.Column<long>(type: "bigint", nullable: true),
                    ProdutoId = table.Column<long>(type: "bigint", nullable: true),
                    Nome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Codigo = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: true),
                    Grupo = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Quantidade = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    PrecoUnitario = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParteItem", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ParteItem_ItemNegocio_ItemNegocioId",
                        column: x => x.ItemNegocioId,
                        principalTable: "ItemNegocio",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ParteItem_ItemProposta_ItemPropostaId",
                        column: x => x.ItemPropostaId,
                        principalTable: "ItemProposta",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ParteKit",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProdutoId = table.Column<long>(type: "bigint", nullable: false),
                    GrupoParteKitId = table.Column<long>(type: "bigint", nullable: true),
                    ProdutoParteId = table.Column<long>(type: "bigint", nullable: false),
                    Quantidade = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    Opcional = table.Column<bool>(type: "boolean", nullable: false),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParteKit", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ParteKit_GrupoParteKit_GrupoParteKitId",
                        column: x => x.GrupoParteKitId,
                        principalTable: "GrupoParteKit",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ParteKit_Produto_ProdutoId",
                        column: x => x.ProdutoId,
                        principalTable: "Produto",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ParteKit_Produto_ProdutoParteId",
                        column: x => x.ProdutoParteId,
                        principalTable: "Produto",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_GrupoParteKit_ProdutoId",
                table: "GrupoParteKit",
                column: "ProdutoId");

            migrationBuilder.CreateIndex(
                name: "IX_ParteItem_ItemNegocioId",
                table: "ParteItem",
                column: "ItemNegocioId");

            migrationBuilder.CreateIndex(
                name: "IX_ParteItem_ItemPropostaId",
                table: "ParteItem",
                column: "ItemPropostaId");

            migrationBuilder.CreateIndex(
                name: "IX_ParteKit_GrupoParteKitId",
                table: "ParteKit",
                column: "GrupoParteKitId");

            migrationBuilder.CreateIndex(
                name: "IX_ParteKit_ProdutoId",
                table: "ParteKit",
                column: "ProdutoId");

            migrationBuilder.CreateIndex(
                name: "IX_ParteKit_ProdutoParteId",
                table: "ParteKit",
                column: "ProdutoParteId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ParteItem");

            migrationBuilder.DropTable(
                name: "ParteKit");

            migrationBuilder.DropTable(
                name: "GrupoParteKit");

            migrationBuilder.DropColumn(
                name: "EhKit",
                table: "Produto");

            migrationBuilder.DropColumn(
                name: "PrecoPelasPartes",
                table: "Produto");

            migrationBuilder.DropColumn(
                name: "GruposProdutoReferencia",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "UsarComoFiltroProduto",
                table: "Campo");

            migrationBuilder.DropColumn(
                name: "ValeParaGruposProduto",
                table: "Campo");
        }
    }
}
