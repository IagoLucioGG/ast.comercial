using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AparenciaRegionalSuporte : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CorDestaque",
                table: "Empresa",
                type: "character varying(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CorPrincipal",
                table: "Empresa",
                type: "character varying(7)",
                maxLength: 7,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "EmailCopiaOculta",
                table: "Empresa",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FaviconChave",
                table: "Empresa",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "FaviconTipo",
                table: "Empresa",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Idioma",
                table: "Empresa",
                type: "character varying(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "pt-BR");

            migrationBuilder.AddColumn<string>(
                name: "LogoChave",
                table: "Empresa",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LogoTipo",
                table: "Empresa",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "MarcaToken",
                table: "Empresa",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "MarcaVersao",
                table: "Empresa",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "NomeSistema",
                table: "Empresa",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaisPadrao",
                table: "Empresa",
                type: "character varying(2)",
                maxLength: 2,
                nullable: false,
                defaultValue: "BR");

            migrationBuilder.AddColumn<string>(
                name: "SuportePolitica",
                table: "Empresa",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "PedirLiberacao");

            migrationBuilder.CreateTable(
                name: "EventoSuporte",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    LiberacaoSuporteId = table.Column<long>(type: "bigint", nullable: true),
                    Em = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Tipo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Autor = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Detalhe = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventoSuporte", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "LiberacaoSuporte",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    LiberadoPorId = table.Column<long>(type: "bigint", nullable: false),
                    LiberadoPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Motivo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Modo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    InicioEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    ExpiraEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RevogadaEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RevogadaPorNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PorPolitica = table.Column<bool>(type: "boolean", nullable: false),
                    UltimoAcessoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LiberacaoSuporte", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "RegistroEmail",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Para = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    Copia = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    CopiaOculta = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                    Assunto = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    Origem = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Situacao = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Erro = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    QuantidadeAnexos = table.Column<int>(type: "integer", nullable: false),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RegistroEmail", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Empresa_MarcaToken",
                table: "Empresa",
                column: "MarcaToken",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EventoSuporte_EmpresaId_Em",
                table: "EventoSuporte",
                columns: new[] { "EmpresaId", "Em" });

            migrationBuilder.CreateIndex(
                name: "IX_EventoSuporte_LiberacaoSuporteId",
                table: "EventoSuporte",
                column: "LiberacaoSuporteId");

            migrationBuilder.CreateIndex(
                name: "IX_LiberacaoSuporte_EmpresaId_ExpiraEm",
                table: "LiberacaoSuporte",
                columns: new[] { "EmpresaId", "ExpiraEm" });

            migrationBuilder.CreateIndex(
                name: "IX_RegistroEmail_EmpresaId_CriadoEm",
                table: "RegistroEmail",
                columns: new[] { "EmpresaId", "CriadoEm" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EventoSuporte");

            migrationBuilder.DropTable(
                name: "LiberacaoSuporte");

            migrationBuilder.DropTable(
                name: "RegistroEmail");

            migrationBuilder.DropIndex(
                name: "IX_Empresa_MarcaToken",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "CorDestaque",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "CorPrincipal",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "EmailCopiaOculta",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "FaviconChave",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "FaviconTipo",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "Idioma",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "LogoChave",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "LogoTipo",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "MarcaToken",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "MarcaVersao",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "NomeSistema",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "PaisPadrao",
                table: "Empresa");

            migrationBuilder.DropColumn(
                name: "SuportePolitica",
                table: "Empresa");
        }
    }
}
