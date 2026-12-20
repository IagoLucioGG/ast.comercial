using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class FormulariosExternos : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FormularioExterno",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    Nome = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Token = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Habilitado = table.Column<bool>(type: "boolean", nullable: false),
                    Titulo = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    Introducao = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    MensagemAgradecimento = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    UrlRedirecionamento = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    FunilId = table.Column<long>(type: "bigint", nullable: false),
                    EtapaId = table.Column<long>(type: "bigint", nullable: false),
                    ResponsavelId = table.Column<long>(type: "bigint", nullable: true),
                    UsuariosRodizio = table.Column<List<long>>(type: "bigint[]", nullable: false),
                    ContadorRodizio = table.Column<int>(type: "integer", nullable: false),
                    EtiquetaId = table.Column<long>(type: "bigint", nullable: true),
                    Duplicados = table.Column<string>(type: "text", nullable: false),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FormularioExterno", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FormularioExterno_EtapaFunil_EtapaId",
                        column: x => x.EtapaId,
                        principalTable: "EtapaFunil",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormularioExterno_Etiqueta_EtiquetaId",
                        column: x => x.EtiquetaId,
                        principalTable: "Etiqueta",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_FormularioExterno_Funil_FunilId",
                        column: x => x.FunilId,
                        principalTable: "Funil",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_FormularioExterno_Usuario_ResponsavelId",
                        column: x => x.ResponsavelId,
                        principalTable: "Usuario",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "CampoFormularioExterno",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FormularioExternoId = table.Column<long>(type: "bigint", nullable: false),
                    Entidade = table.Column<string>(type: "text", nullable: false),
                    NomeCampoFixo = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    CampoId = table.Column<long>(type: "bigint", nullable: true),
                    Rotulo = table.Column<string>(type: "character varying(150)", maxLength: 150, nullable: false),
                    Obrigatorio = table.Column<bool>(type: "boolean", nullable: false),
                    Ordem = table.Column<int>(type: "integer", nullable: false),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CampoFormularioExterno", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CampoFormularioExterno_Campo_CampoId",
                        column: x => x.CampoId,
                        principalTable: "Campo",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CampoFormularioExterno_FormularioExterno_FormularioExternoId",
                        column: x => x.FormularioExternoId,
                        principalTable: "FormularioExterno",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EnvioFormularioExterno",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    FormularioExternoId = table.Column<long>(type: "bigint", nullable: false),
                    ClienteId = table.Column<long>(type: "bigint", nullable: false),
                    ClienteNome = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ClienteNovo = table.Column<bool>(type: "boolean", nullable: false),
                    PessoaContatoId = table.Column<long>(type: "bigint", nullable: true),
                    NegocioId = table.Column<long>(type: "bigint", nullable: false),
                    NegocioTitulo = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    EmpresaId = table.Column<long>(type: "bigint", nullable: false),
                    CriadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    AtualizadoEm = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Ativo = table.Column<bool>(type: "boolean", nullable: false),
                    ChaveExterna = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EnvioFormularioExterno", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EnvioFormularioExterno_FormularioExterno_FormularioExternoId",
                        column: x => x.FormularioExternoId,
                        principalTable: "FormularioExterno",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CampoFormularioExterno_CampoId",
                table: "CampoFormularioExterno",
                column: "CampoId");

            migrationBuilder.CreateIndex(
                name: "IX_CampoFormularioExterno_FormularioExternoId",
                table: "CampoFormularioExterno",
                column: "FormularioExternoId");

            migrationBuilder.CreateIndex(
                name: "IX_EnvioFormularioExterno_FormularioExternoId_CriadoEm",
                table: "EnvioFormularioExterno",
                columns: new[] { "FormularioExternoId", "CriadoEm" });

            migrationBuilder.CreateIndex(
                name: "IX_FormularioExterno_EmpresaId",
                table: "FormularioExterno",
                column: "EmpresaId");

            migrationBuilder.CreateIndex(
                name: "IX_FormularioExterno_EtapaId",
                table: "FormularioExterno",
                column: "EtapaId");

            migrationBuilder.CreateIndex(
                name: "IX_FormularioExterno_EtiquetaId",
                table: "FormularioExterno",
                column: "EtiquetaId");

            migrationBuilder.CreateIndex(
                name: "IX_FormularioExterno_FunilId",
                table: "FormularioExterno",
                column: "FunilId");

            migrationBuilder.CreateIndex(
                name: "IX_FormularioExterno_ResponsavelId",
                table: "FormularioExterno",
                column: "ResponsavelId");

            migrationBuilder.CreateIndex(
                name: "IX_FormularioExterno_Token",
                table: "FormularioExterno",
                column: "Token",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CampoFormularioExterno");

            migrationBuilder.DropTable(
                name: "EnvioFormularioExterno");

            migrationBuilder.DropTable(
                name: "FormularioExterno");
        }
    }
}
