using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class PerfisDeAcessoEEscopoPorAcao : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PermissaoPerfil_EmpresaId_Perfil_Entidade",
                table: "PermissaoPerfil");

            migrationBuilder.AddColumn<long>(
                name: "PerfilAcessoId",
                table: "Usuario",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EscopoEditar",
                table: "PermissaoPerfil",
                type: "text",
                nullable: false,
                defaultValue: "Todos");

            migrationBuilder.AddColumn<string>(
                name: "EscopoExcluir",
                table: "PermissaoPerfil",
                type: "text",
                nullable: false,
                defaultValue: "Todos");

            migrationBuilder.AddColumn<long>(
                name: "PerfilAcessoId",
                table: "PermissaoPerfil",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "PodeGanharPerder",
                table: "PermissaoPerfil",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "PodeReabrir",
                table: "PermissaoPerfil",
                type: "boolean",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<long>(
                name: "ResponsavelId",
                table: "Cliente",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PerfilAcesso",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nome = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    Descricao = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    Administrador = table.Column<bool>(type: "boolean", nullable: false),
                    Base = table.Column<string>(type: "text", nullable: false),
                    Padrao = table.Column<bool>(type: "boolean", nullable: false),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PerfilAcesso", x => x.Id);
                });

            // Dados: um perfil padrão por tipo base em cada empresa; matriz e usuários existentes
            // passam a apontar para o perfil do mesmo tipo. Escopos de editar/excluir herdam o de ver.
            migrationBuilder.Sql("""
                INSERT INTO "PerfilAcesso" ("Nome", "Descricao", "Ordem", "Administrador", "Base", "Padrao", "EmpresaId", "CriadoEm", "Ativo")
                SELECT p.nome, p.descricao, p.ordem, p.base = 'Administrador', p.base, TRUE, e."Id", now(), TRUE
                FROM "Empresa" e
                CROSS JOIN (VALUES
                    ('Administrador', 'Administrador', 'Acesso total, inclusive às configurações.', 1),
                    ('Gerente', 'Gestor comercial', 'Vê e gerencia todos os registros comerciais; consulta as configurações.', 2),
                    ('Vendedor', 'Vendedor', 'Trabalha os próprios negócios e atividades; consulta clientes e produtos.', 3),
                    ('Visualizador', 'Visualizador', 'Somente leitura dos registros comerciais.', 4)
                ) AS p(base, nome, descricao, ordem);

                UPDATE "PermissaoPerfil" pp
                SET "PerfilAcessoId" = pa."Id",
                    "EscopoEditar" = pp."Escopo",
                    "EscopoExcluir" = pp."Escopo"
                FROM "PerfilAcesso" pa
                WHERE pa."EmpresaId" = pp."EmpresaId" AND pa."Padrao" AND pa."Base" = pp."Perfil";

                UPDATE "PermissaoPerfil"
                SET "PodeGanharPerder" = "PodeEditar",
                    "PodeReabrir" = "Perfil" IN ('Administrador', 'Gerente')
                WHERE "Entidade" = 'Negocio';

                UPDATE "Usuario" u
                SET "PerfilAcessoId" = pa."Id"
                FROM "PerfilAcesso" pa
                WHERE pa."EmpresaId" = u."EmpresaId" AND pa."Padrao" AND pa."Base" = u."Perfil";
                """);

            migrationBuilder.CreateIndex(
                name: "IX_Usuario_PerfilAcessoId",
                table: "Usuario",
                column: "PerfilAcessoId");

            migrationBuilder.CreateIndex(
                name: "IX_PermissaoPerfil_EmpresaId_PerfilAcessoId_Entidade",
                table: "PermissaoPerfil",
                columns: new[] { "EmpresaId", "PerfilAcessoId", "Entidade" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PermissaoPerfil_PerfilAcessoId",
                table: "PermissaoPerfil",
                column: "PerfilAcessoId");

            migrationBuilder.CreateIndex(
                name: "IX_Cliente_ResponsavelId",
                table: "Cliente",
                column: "ResponsavelId");

            migrationBuilder.CreateIndex(
                name: "IX_PerfilAcesso_EmpresaId_Nome",
                table: "PerfilAcesso",
                columns: new[] { "EmpresaId", "Nome" });

            migrationBuilder.AddForeignKey(
                name: "FK_Cliente_Usuario_ResponsavelId",
                table: "Cliente",
                column: "ResponsavelId",
                principalTable: "Usuario",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_PermissaoPerfil_PerfilAcesso_PerfilAcessoId",
                table: "PermissaoPerfil",
                column: "PerfilAcessoId",
                principalTable: "PerfilAcesso",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Usuario_PerfilAcesso_PerfilAcessoId",
                table: "Usuario",
                column: "PerfilAcessoId",
                principalTable: "PerfilAcesso",
                principalColumn: "Id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Cliente_Usuario_ResponsavelId",
                table: "Cliente");

            migrationBuilder.DropForeignKey(
                name: "FK_PermissaoPerfil_PerfilAcesso_PerfilAcessoId",
                table: "PermissaoPerfil");

            migrationBuilder.DropForeignKey(
                name: "FK_Usuario_PerfilAcesso_PerfilAcessoId",
                table: "Usuario");

            migrationBuilder.DropTable(
                name: "PerfilAcesso");

            migrationBuilder.DropIndex(
                name: "IX_Usuario_PerfilAcessoId",
                table: "Usuario");

            migrationBuilder.DropIndex(
                name: "IX_PermissaoPerfil_EmpresaId_PerfilAcessoId_Entidade",
                table: "PermissaoPerfil");

            migrationBuilder.DropIndex(
                name: "IX_PermissaoPerfil_PerfilAcessoId",
                table: "PermissaoPerfil");

            migrationBuilder.DropIndex(
                name: "IX_Cliente_ResponsavelId",
                table: "Cliente");

            migrationBuilder.DropColumn(
                name: "PerfilAcessoId",
                table: "Usuario");

            migrationBuilder.DropColumn(
                name: "EscopoEditar",
                table: "PermissaoPerfil");

            migrationBuilder.DropColumn(
                name: "EscopoExcluir",
                table: "PermissaoPerfil");

            migrationBuilder.DropColumn(
                name: "PerfilAcessoId",
                table: "PermissaoPerfil");

            migrationBuilder.DropColumn(
                name: "PodeGanharPerder",
                table: "PermissaoPerfil");

            migrationBuilder.DropColumn(
                name: "PodeReabrir",
                table: "PermissaoPerfil");

            migrationBuilder.DropColumn(
                name: "ResponsavelId",
                table: "Cliente");

            migrationBuilder.CreateIndex(
                name: "IX_PermissaoPerfil_EmpresaId_Perfil_Entidade",
                table: "PermissaoPerfil",
                columns: new[] { "EmpresaId", "Perfil", "Entidade" },
                unique: true);
        }
    }
}
