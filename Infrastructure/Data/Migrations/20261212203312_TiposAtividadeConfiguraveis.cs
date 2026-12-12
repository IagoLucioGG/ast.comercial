using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <summary>
    /// Troca o enum fixo Atividade.Tipo (Tarefa, Ligacao, Email, Reuniao, Nota) pelo cadastro TipoAtividade por empresa.
    /// Cria os 5 tipos iniciais em cada empresa e converte, pelo nome antigo, as atividades, a ação CriarTarefa das
    /// automações, os filtros de automação e de gráficos sobre o tipo, o campo nativo e os formulários.
    /// </summary>
    public partial class TiposAtividadeConfiguraveis : Migration
    {
        /// <summary>Nome antigo do enum (ou o número) → ordem do tipo inicial correspondente.</summary>
        private const string CriarMapa = """
            CREATE TEMP TABLE _mapa_tipo_atividade (chave text PRIMARY KEY, ordem int NOT NULL);
            INSERT INTO _mapa_tipo_atividade VALUES
                ('tarefa', 1), ('0', 1),
                ('ligacao', 2), ('ligação', 2), ('1', 2),
                ('email', 3), ('e-mail', 3), ('2', 3),
                ('reuniao', 4), ('reunião', 4), ('3', 4),
                ('nota', 5), ('4', 5);
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TipoAtividade",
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
                    table.PrimaryKey("PK_TipoAtividade", x => x.Id);
                });

            // Mesmos valores de TipoAtividade.Iniciais (Tarefa é o padrão).
            migrationBuilder.Sql("""
                INSERT INTO "TipoAtividade" ("EmpresaId", "Nome", "Icone", "Cor", "Ordem", "Padrao", "CriadoEm", "Ativo")
                SELECT e."Id", t.nome, t.icone, t.cor, t.ordem, t.ordem = 1, NOW(), true
                FROM "Empresa" e
                CROSS JOIN (VALUES
                    ('Tarefa', 'mdi-checkbox-marked-circle-outline', '#3b82f6', 1),
                    ('Ligação', 'mdi-phone-outline', '#22c55e', 2),
                    ('E-mail', 'mdi-email-outline', '#f59e0b', 3),
                    ('Reunião', 'mdi-account-group-outline', '#a855f7', 4),
                    ('Nota', 'mdi-note-text-outline', '#64748b', 5)
                ) AS t(nome, icone, cor, ordem);
                """);

            migrationBuilder.AddColumn<long>(
                name: "TipoAtividadeId",
                table: "Atividade",
                type: "bigint",
                nullable: true);

            migrationBuilder.Sql(CriarMapa);

            // Atividades: pelo nome antigo; valor desconhecido vira Tarefa.
            migrationBuilder.Sql("""
                UPDATE "Atividade" a SET "TipoAtividadeId" = t."Id"
                FROM "TipoAtividade" t
                WHERE t."EmpresaId" = a."EmpresaId"
                  AND t."Ordem" = COALESCE((SELECT m.ordem FROM _mapa_tipo_atividade m WHERE m.chave = lower(trim(a."Tipo"))), 1);
                """);

            // Ação CriarTarefa: {"tipo":"Ligacao"} vira {"tipoAtividadeId": <id>}.
            migrationBuilder.Sql("""
                UPDATE "AcaoAutomacao" ac
                SET "Configuracao" = (ac."Configuracao" - 'tipo') || jsonb_build_object('tipoAtividadeId', t."Id")
                FROM "TipoAtividade" t
                WHERE ac."Tipo" = 'CriarTarefa'
                  AND jsonb_typeof(ac."Configuracao") = 'object'
                  AND jsonb_typeof(ac."Configuracao" -> 'tipo') = 'string'
                  AND t."EmpresaId" = ac."EmpresaId"
                  AND t."Ordem" = COALESCE((SELECT m.ordem FROM _mapa_tipo_atividade m WHERE m.chave = lower(trim(ac."Configuracao" ->> 'tipo'))), 1);
                UPDATE "AcaoAutomacao" SET "Configuracao" = "Configuracao" - 'tipo'
                WHERE "Tipo" = 'CriarTarefa' AND jsonb_typeof("Configuracao") = 'object' AND "Configuracao" -> 'tipo' IS NOT NULL;
                """);

            // Filtros de automação de atividade sobre o tipo: campo e valores passam a ser o id.
            migrationBuilder.Sql("""
                UPDATE "FiltroAutomacao" f
                SET "CampoReferencia" = 'TipoAtividadeId',
                    "Valor" = COALESCE((SELECT t."Id"::text FROM "TipoAtividade" t JOIN _mapa_tipo_atividade m ON m.ordem = t."Ordem"
                                        WHERE t."EmpresaId" = f."EmpresaId" AND m.chave = lower(trim(f."Valor"))), f."Valor"),
                    "ValorAnterior" = COALESCE((SELECT t."Id"::text FROM "TipoAtividade" t JOIN _mapa_tipo_atividade m ON m.ordem = t."Ordem"
                                        WHERE t."EmpresaId" = f."EmpresaId" AND m.chave = lower(trim(f."ValorAnterior"))), f."ValorAnterior")
                FROM "Automacao" au
                WHERE au."Id" = f."AutomacaoId" AND au."EntidadeAlvo" = 'Atividade' AND f."CampoReferencia" = 'Tipo';
                """);

            // Filtros de gráficos de atividades sobre o tipo: o valor passa a ser o id (texto, como os demais filtros por id).
            migrationBuilder.Sql("""
                UPDATE "GraficoRelatorio" g
                SET "FiltroJson" = jsonb_set(g."FiltroJson"::jsonb, '{filtros}', COALESCE((
                    SELECT jsonb_agg(CASE WHEN x.f ->> 'campo' = 'Tipo' AND t."Id" IS NOT NULL
                                          THEN jsonb_set(x.f, '{valor}', to_jsonb(t."Id"::text)) ELSE x.f END ORDER BY x.ord)
                    FROM jsonb_array_elements(g."FiltroJson"::jsonb -> 'filtros') WITH ORDINALITY AS x(f, ord)
                    LEFT JOIN _mapa_tipo_atividade m ON m.chave = lower(trim(x.f ->> 'valor'))
                    LEFT JOIN "TipoAtividade" t ON t."EmpresaId" = g."EmpresaId" AND t."Ordem" = m.ordem
                ), '[]'::jsonb))::text
                WHERE g."Entidade" = 'Atividade' AND g."FiltroJson" LIKE '%"Tipo"%'
                  AND jsonb_typeof(g."FiltroJson"::jsonb -> 'filtros') = 'array';
                """);

            // Campo nativo e formulários: a propriedade agora é TipoAtividadeId.
            migrationBuilder.Sql("""
                UPDATE "Campo" SET "Chave" = 'Atividade_TipoAtividadeId', "Tipo" = 'Numero'
                WHERE "EntidadeAlvo" = 'Atividade' AND "Chave" = 'Atividade_Tipo';
                UPDATE "CampoFormulario" cf SET "NomeCampoFixo" = 'TipoAtividadeId'
                FROM "Formulario" fo
                WHERE fo."Id" = cf."FormularioId" AND fo."EntidadeAlvo" = 'Atividade' AND cf."NomeCampoFixo" = 'Tipo';
                UPDATE "ConfiguracaoCampo" SET "NomeCampoFixo" = 'TipoAtividadeId'
                WHERE "EntidadeAlvo" = 'Atividade' AND "NomeCampoFixo" = 'Tipo';
                DROP TABLE _mapa_tipo_atividade;
                """);

            migrationBuilder.DropColumn(
                name: "Tipo",
                table: "Atividade");

            migrationBuilder.CreateIndex(
                name: "IX_Atividade_TipoAtividadeId",
                table: "Atividade",
                column: "TipoAtividadeId");

            migrationBuilder.CreateIndex(
                name: "IX_TipoAtividade_EmpresaId_Ordem",
                table: "TipoAtividade",
                columns: new[] { "EmpresaId", "Ordem" });

            migrationBuilder.AddForeignKey(
                name: "FK_Atividade_TipoAtividade_TipoAtividadeId",
                table: "Atividade",
                column: "TipoAtividadeId",
                principalTable: "TipoAtividade",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <summary>Volta ao enum pela ordem do tipo (tipos criados depois viram Tarefa). Automações e gráficos não são revertidos.</summary>
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Tipo",
                table: "Atividade",
                type: "text",
                nullable: false,
                defaultValue: "Tarefa");

            migrationBuilder.Sql("""
                UPDATE "Atividade" a SET "Tipo" = CASE t."Ordem" WHEN 2 THEN 'Ligacao' WHEN 3 THEN 'Email' WHEN 4 THEN 'Reuniao' WHEN 5 THEN 'Nota' ELSE 'Tarefa' END
                FROM "TipoAtividade" t WHERE t."Id" = a."TipoAtividadeId";
                UPDATE "Campo" SET "Chave" = 'Atividade_Tipo', "Tipo" = 'Texto'
                WHERE "EntidadeAlvo" = 'Atividade' AND "Chave" = 'Atividade_TipoAtividadeId';
                UPDATE "CampoFormulario" cf SET "NomeCampoFixo" = 'Tipo'
                FROM "Formulario" fo
                WHERE fo."Id" = cf."FormularioId" AND fo."EntidadeAlvo" = 'Atividade' AND cf."NomeCampoFixo" = 'TipoAtividadeId';
                UPDATE "ConfiguracaoCampo" SET "NomeCampoFixo" = 'Tipo'
                WHERE "EntidadeAlvo" = 'Atividade' AND "NomeCampoFixo" = 'TipoAtividadeId';
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_Atividade_TipoAtividade_TipoAtividadeId",
                table: "Atividade");

            migrationBuilder.DropIndex(
                name: "IX_Atividade_TipoAtividadeId",
                table: "Atividade");

            migrationBuilder.DropColumn(
                name: "TipoAtividadeId",
                table: "Atividade");

            migrationBuilder.DropTable(
                name: "TipoAtividade");
        }
    }
}
