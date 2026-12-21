using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Marcadores por entidade com descrição (Etiqueta.Descricao e ValePara; vazio = vale para todas) e tipos de registro de
    /// interação configuráveis por empresa. Cria os tipos iniciais em cada empresa e converte os registros de interação
    /// existentes (ação CriarRegistroInteracao das automações) para o tipo padrão.
    /// </summary>
    public partial class InteracoesMarcadoresAutomacao : Migration
    {
        /// <summary>Tipos iniciais (mesmos valores de TipoInteracao.Iniciais; Nota é o padrão) para as empresas que ainda não têm nenhum.</summary>
        public const string SqlTiposIniciais = """
            INSERT INTO "TipoInteracao" ("EmpresaId", "Nome", "Icone", "Cor", "Ordem", "Padrao", "CriadoEm", "Ativo")
            SELECT e."Id", t.nome, t.icone, t.cor, t.ordem, t.ordem = 1, NOW(), true
            FROM "Empresa" e
            CROSS JOIN (VALUES
                ('Nota', 'mdi-note-text-outline', '#64748b', 1),
                ('Ligação feita', 'mdi-phone-outline', '#22c55e', 2),
                ('Visita', 'mdi-car-outline', '#a855f7', 3),
                ('WhatsApp', 'mdi-whatsapp', '#16a34a', 4),
                ('E-mail enviado', 'mdi-email-outline', '#f59e0b', 5),
                ('Reunião realizada', 'mdi-account-group-outline', '#3b82f6', 6)
            ) AS t(nome, icone, cor, ordem)
            WHERE NOT EXISTS (SELECT 1 FROM "TipoInteracao" x WHERE x."EmpresaId" = e."Id");
            """;

        /// <summary>Registros de interação já gravados (sem tipo) passam para o tipo padrão da empresa deles.</summary>
        public const string SqlConverterRegistros = """
            UPDATE "RegistroAlteracao" r SET "TipoInteracaoId" = t."Id"
            FROM "TipoInteracao" t
            WHERE r."Acao" = 'AutomacaoExecutada' AND r."TipoInteracaoId" IS NULL
              AND t."EmpresaId" = r."EmpresaId" AND t."Padrao" AND t."Ativo";
            """;

        /// <summary>Ação CriarRegistroInteracao com {"tipo": "Visita"} (texto livre antigo) vira {"tipoInteracaoId": id} quando o nome bate.</summary>
        public const string SqlConverterAcoes = """
            UPDATE "AcaoAutomacao" ac
            SET "Configuracao" = (ac."Configuracao" - 'tipo') || jsonb_build_object('tipoInteracaoId', t."Id")
            FROM "TipoInteracao" t
            WHERE ac."Tipo" = 'CriarRegistroInteracao'
              AND jsonb_typeof(ac."Configuracao") = 'object'
              AND jsonb_typeof(ac."Configuracao" -> 'tipo') = 'string'
              AND t."EmpresaId" = ac."EmpresaId" AND t."Ativo"
              AND lower(t."Nome") = lower(trim(ac."Configuracao" ->> 'tipo'));
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "TipoInteracaoId",
                table: "RegistroAlteracao",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Descricao",
                table: "Etiqueta",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<List<string>>(
                name: "ValePara",
                table: "Etiqueta",
                type: "text[]",
                nullable: false,
                defaultValueSql: "'{}'");

            migrationBuilder.CreateTable(
                name: "TipoInteracao",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Icone = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    Cor = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: true),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    Padrao = table.Column<bool>(type: "boolean", nullable: false),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TipoInteracao", x => x.Id);
                });

            migrationBuilder.Sql(SqlTiposIniciais);
            migrationBuilder.Sql(SqlConverterRegistros);
            migrationBuilder.Sql(SqlConverterAcoes);

            migrationBuilder.CreateIndex(
                name: "IX_RegistroAlteracao_TipoInteracaoId",
                table: "RegistroAlteracao",
                column: "TipoInteracaoId");

            migrationBuilder.CreateIndex(
                name: "IX_TipoInteracao_EmpresaId_Ordem",
                table: "TipoInteracao",
                columns: new[] { "EmpresaId", "Ordem" });

            migrationBuilder.AddForeignKey(
                name: "FK_RegistroAlteracao_TipoInteracao_TipoInteracaoId",
                table: "RegistroAlteracao",
                column: "TipoInteracaoId",
                principalTable: "TipoInteracao",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_RegistroAlteracao_TipoInteracao_TipoInteracaoId",
                table: "RegistroAlteracao");

            migrationBuilder.DropTable(
                name: "TipoInteracao");

            migrationBuilder.DropIndex(
                name: "IX_RegistroAlteracao_TipoInteracaoId",
                table: "RegistroAlteracao");

            migrationBuilder.DropColumn(
                name: "TipoInteracaoId",
                table: "RegistroAlteracao");

            migrationBuilder.DropColumn(
                name: "Descricao",
                table: "Etiqueta");

            migrationBuilder.DropColumn(
                name: "ValePara",
                table: "Etiqueta");
        }
    }
}
