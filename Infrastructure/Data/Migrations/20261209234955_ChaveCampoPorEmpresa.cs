using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ChaveCampoPorEmpresa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Campo_EntidadeAlvo_Chave",
                table: "Campo");

            migrationBuilder.CreateIndex(
                name: "IX_Campo_EmpresaId_EntidadeAlvo_Chave",
                table: "Campo",
                columns: new[] { "EmpresaId", "EntidadeAlvo", "Chave" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Campo_EmpresaId_EntidadeAlvo_Chave",
                table: "Campo");

            migrationBuilder.CreateIndex(
                name: "IX_Campo_EntidadeAlvo_Chave",
                table: "Campo",
                columns: new[] { "EntidadeAlvo", "Chave" },
                unique: true);
        }
    }
}
