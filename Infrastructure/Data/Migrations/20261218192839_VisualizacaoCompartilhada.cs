using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AST.Comercial.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class VisualizacaoCompartilhada : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "EquipesVisiveis",
                table: "VisualizacaoSalva",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "SomenteDonoEdita",
                table: "VisualizacaoSalva",
                type: "boolean",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "EquipesVisiveis",
                table: "VisualizacaoSalva");

            migrationBuilder.DropColumn(
                name: "SomenteDonoEdita",
                table: "VisualizacaoSalva");
        }
    }
}
