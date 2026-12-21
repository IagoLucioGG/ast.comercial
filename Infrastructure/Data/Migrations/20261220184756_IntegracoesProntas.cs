using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class IntegracoesProntas : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "DeduplicarCriacao",
                table: "Usuario",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "ChaveApi",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Prefixo = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Hash = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    UsuarioId = table.Column<long>(type: "bigint", nullable: false),
                    UltimoUsoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    RevogadaEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ChaveApi", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ChaveApi_Usuario_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuario",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ConexaoRdStation",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Token = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Habilitado = table.Column<bool>(type: "boolean", nullable: false),
                    FunilId = table.Column<long>(type: "bigint", nullable: false),
                    EtapaId = table.Column<long>(type: "bigint", nullable: false),
                    ResponsavelId = table.Column<long>(type: "bigint", nullable: true),
                    UsuariosRodizio = table.Column<List<long>>(type: "bigint[]", nullable: false),
                    ContadorRodizio = table.Column<int>(type: "integer", nullable: false),
                    EtiquetaId = table.Column<long>(type: "bigint", nullable: true),
                    Duplicados = table.Column<string>(type: "text", nullable: false),
                    MapeamentoJson = table.Column<string>(type: "text", nullable: false),
                    TotalRecebidos = table.Column<int>(type: "integer", nullable: false),
                    UltimoRecebimentoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UltimoErro = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    UltimoErroEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConexaoRdStation", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ConexaoRdStation_EtapaFunil_EtapaId",
                        column: x => x.EtapaId,
                        principalTable: "EtapaFunil",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ConexaoRdStation_Etiqueta_EtiquetaId",
                        column: x => x.EtiquetaId,
                        principalTable: "Etiqueta",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ConexaoRdStation_Funil_FunilId",
                        column: x => x.FunilId,
                        principalTable: "Funil",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ConexaoRdStation_Usuario_ResponsavelId",
                        column: x => x.ResponsavelId,
                        principalTable: "Usuario",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "TokenAgenda",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UsuarioId = table.Column<long>(type: "bigint", nullable: false),
                    Token = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    UltimoAcessoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TokenAgenda", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TokenAgenda_Usuario_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuario",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "AssinaturaHook",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    UsuarioId = table.Column<long>(type: "bigint", nullable: false),
                    ChaveApiId = table.Column<long>(type: "bigint", nullable: true),
                    Evento = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Entidade = table.Column<string>(type: "text", nullable: false),
                    UrlDestino = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    SegredoProtegido = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    FalhasSeguidas = table.Column<int>(type: "integer", nullable: false),
                    UltimaEntregaEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AssinaturaHook", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AssinaturaHook_ChaveApi_ChaveApiId",
                        column: x => x.ChaveApiId,
                        principalTable: "ChaveApi",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_AssinaturaHook_Usuario_UsuarioId",
                        column: x => x.UsuarioId,
                        principalTable: "Usuario",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EventoLeadRdStation",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ConexaoRdStationId = table.Column<long>(type: "bigint", nullable: false),
                    Chave = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    ClienteId = table.Column<long>(type: "bigint", nullable: false),
                    NegocioId = table.Column<long>(type: "bigint", nullable: false),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EventoLeadRdStation", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EventoLeadRdStation_ConexaoRdStation_ConexaoRdStationId",
                        column: x => x.ConexaoRdStationId,
                        principalTable: "ConexaoRdStation",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EntregaHook",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    AssinaturaHookId = table.Column<long>(type: "bigint", nullable: false),
                    Identificador = table.Column<Guid>(type: "uuid", nullable: false),
                    Evento = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    Entidade = table.Column<string>(type: "text", nullable: false),
                    RegistroId = table.Column<long>(type: "bigint", nullable: false),
                    Corpo = table.Column<string>(type: "text", nullable: false),
                    Status = table.Column<string>(type: "text", nullable: false),
                    Tentativas = table.Column<int>(type: "integer", nullable: false),
                    ProximaTentativaEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UltimoStatusHttp = table.Column<int>(type: "integer", nullable: true),
                    UltimoErro = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    EnviadaEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EntregaHook", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EntregaHook_AssinaturaHook_AssinaturaHookId",
                        column: x => x.AssinaturaHookId,
                        principalTable: "AssinaturaHook",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AssinaturaHook_ChaveApiId",
                table: "AssinaturaHook",
                column: "ChaveApiId");

            migrationBuilder.CreateIndex(
                name: "IX_AssinaturaHook_EmpresaId_Entidade_Evento",
                table: "AssinaturaHook",
                columns: new[] { "EmpresaId", "Entidade", "Evento" });

            migrationBuilder.CreateIndex(
                name: "IX_AssinaturaHook_UsuarioId",
                table: "AssinaturaHook",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_ChaveApi_EmpresaId",
                table: "ChaveApi",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_ChaveApi_Hash",
                table: "ChaveApi",
                column: "Hash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ChaveApi_UsuarioId",
                table: "ChaveApi",
                column: "UsuarioId");

            migrationBuilder.CreateIndex(
                name: "IX_ConexaoRdStation_EmpresaId",
                table: "ConexaoRdStation",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_ConexaoRdStation_EtapaId",
                table: "ConexaoRdStation",
                column: "EtapaId");

            migrationBuilder.CreateIndex(
                name: "IX_ConexaoRdStation_EtiquetaId",
                table: "ConexaoRdStation",
                column: "EtiquetaId");

            migrationBuilder.CreateIndex(
                name: "IX_ConexaoRdStation_FunilId",
                table: "ConexaoRdStation",
                column: "FunilId");

            migrationBuilder.CreateIndex(
                name: "IX_ConexaoRdStation_ResponsavelId",
                table: "ConexaoRdStation",
                column: "ResponsavelId");

            migrationBuilder.CreateIndex(
                name: "IX_ConexaoRdStation_Token",
                table: "ConexaoRdStation",
                column: "Token",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EntregaHook_AssinaturaHookId",
                table: "EntregaHook",
                column: "AssinaturaHookId");

            migrationBuilder.CreateIndex(
                name: "IX_EntregaHook_Status_ProximaTentativaEm",
                table: "EntregaHook",
                columns: new[] { "Status", "ProximaTentativaEm" });

            migrationBuilder.CreateIndex(
                name: "IX_EventoLeadRdStation_ConexaoRdStationId_Chave",
                table: "EventoLeadRdStation",
                columns: new[] { "ConexaoRdStationId", "Chave" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TokenAgenda_Token",
                table: "TokenAgenda",
                column: "Token",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TokenAgenda_UsuarioId",
                table: "TokenAgenda",
                column: "UsuarioId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EntregaHook");

            migrationBuilder.DropTable(
                name: "EventoLeadRdStation");

            migrationBuilder.DropTable(
                name: "TokenAgenda");

            migrationBuilder.DropTable(
                name: "AssinaturaHook");

            migrationBuilder.DropTable(
                name: "ConexaoRdStation");

            migrationBuilder.DropTable(
                name: "ChaveApi");

            migrationBuilder.DropColumn(
                name: "DeduplicarCriacao",
                table: "Usuario");
        }
    }
}
