using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ModelosPorTipoEFormulario : Migration
    {
        /// <summary>Tipo pelo uso atual: só vira Documento o modelo usado apenas por documentos. Termina sem ";" para o teste filtrar por modelo.</summary>
        public const string SqlTipoPeloUso = @"
UPDATE ""ModeloDocumento"" m SET ""Tipo"" = 'Documento'
WHERE EXISTS (SELECT 1 FROM ""Proposta"" p WHERE p.""ModeloDocumentoId"" = m.""Id"" AND p.""Tipo"" = 'Documento')
  AND NOT EXISTS (SELECT 1 FROM ""Proposta"" p WHERE p.""ModeloDocumentoId"" = m.""Id"" AND p.""Tipo"" <> 'Documento')";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "FormularioId",
                table: "ModeloDocumento",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Tipo",
                table: "ModeloDocumento",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValueSql: "'Proposta'");

            // Modelos existentes recebem o tipo pelo uso atual: só viram Documento os modelos usados apenas por
            // documentos (nenhuma proposta comercial os usa). Sem uso, ou com uso misto, ficam Proposta (o padrão da coluna).
            migrationBuilder.Sql(SqlTipoPeloUso + ";");
            migrationBuilder.CreateIndex(
                name: "IX_ModeloDocumento_FormularioId",
                table: "ModeloDocumento",
                column: "FormularioId");

            migrationBuilder.AddForeignKey(
                name: "FK_ModeloDocumento_Formulario_FormularioId",
                table: "ModeloDocumento",
                column: "FormularioId",
                principalTable: "Formulario",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_ModeloDocumento_Formulario_FormularioId",
                table: "ModeloDocumento");

            migrationBuilder.DropIndex(
                name: "IX_ModeloDocumento_FormularioId",
                table: "ModeloDocumento");

            migrationBuilder.DropColumn(
                name: "FormularioId",
                table: "ModeloDocumento");

            migrationBuilder.DropColumn(
                name: "Tipo",
                table: "ModeloDocumento");
        }
    }
}
