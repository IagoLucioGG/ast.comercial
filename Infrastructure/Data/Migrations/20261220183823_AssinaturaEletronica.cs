using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AssinaturaEletronica : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ConfiguracaoAssinatura",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Habilitado = table.Column<bool>(type: "boolean", nullable: false),
                    Provedor = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Producao = table.Column<bool>(type: "boolean", nullable: false),
                    Cofre = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    TokenCifrado = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    ChaveSecretaCifrada = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    SegredoWebhookCifrado = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConfiguracaoAssinatura", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EnvelopeAssinatura",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    PropostaId = table.Column<long>(type: "bigint", nullable: false),
                    Provedor = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    EnvelopeIdExterno = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    DocumentoHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    UsuarioId = table.Column<long>(type: "bigint", nullable: true),
                    UsuarioNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    ConcluidoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    MotivoRecusa = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    PdfAssinadoChave = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    PdfAssinadoNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    UltimaConsultaEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnvelopeAssinatura", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EnvelopeAssinatura_Proposta_PropostaId",
                        column: x => x.PropostaId,
                        principalTable: "Proposta",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SignatarioAssinatura",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    EnvelopeAssinaturaId = table.Column<long>(type: "bigint", nullable: false),
                    Nome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Email = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: false),
                    Papel = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    AssinadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    IdExterno = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SignatarioAssinatura", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SignatarioAssinatura_EnvelopeAssinatura_EnvelopeAssinaturaId",
                        column: x => x.EnvelopeAssinaturaId,
                        principalTable: "EnvelopeAssinatura",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ConfiguracaoAssinatura_EmpresaId",
                table: "ConfiguracaoAssinatura",
                column: "EmpresaId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EnvelopeAssinatura_EmpresaId_PropostaId_CriadoEm",
                table: "EnvelopeAssinatura",
                columns: new[] { "EmpresaId", "PropostaId", "CriadoEm" });

            migrationBuilder.CreateIndex(
                name: "IX_EnvelopeAssinatura_PropostaId",
                table: "EnvelopeAssinatura",
                column: "PropostaId");

            migrationBuilder.CreateIndex(
                name: "IX_EnvelopeAssinatura_Provedor_EnvelopeIdExterno",
                table: "EnvelopeAssinatura",
                columns: new[] { "Provedor", "EnvelopeIdExterno" });

            migrationBuilder.CreateIndex(
                name: "IX_EnvelopeAssinatura_Status",
                table: "EnvelopeAssinatura",
                column: "Status");

            migrationBuilder.CreateIndex(
                name: "IX_SignatarioAssinatura_EnvelopeAssinaturaId",
                table: "SignatarioAssinatura",
                column: "EnvelopeAssinaturaId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ConfiguracaoAssinatura");

            migrationBuilder.DropTable(
                name: "SignatarioAssinatura");

            migrationBuilder.DropTable(
                name: "EnvelopeAssinatura");
        }
    }
}
