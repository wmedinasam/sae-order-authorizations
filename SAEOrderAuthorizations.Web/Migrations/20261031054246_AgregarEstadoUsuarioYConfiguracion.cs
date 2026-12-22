using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SAEOrderAuthorizations.Web.Migrations
{
    /// <inheritdoc />
    public partial class AgregarEstadoUsuarioYConfiguracion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Con guarda: una BD legacy no tiene ESTADO. El default 1 deja activas las filas existentes.
            migrationBuilder.Sql("""
                IF COL_LENGTH(N'dbo.WIS_USER', N'ESTADO') IS NULL
                    ALTER TABLE WIS_USER ADD ESTADO bit NOT NULL DEFAULT CAST(1 AS bit);
                """);

            migrationBuilder.Sql("""
                IF COL_LENGTH(N'dbo.WIS_CONFIGURATION', N'ESTADO') IS NULL
                    ALTER TABLE WIS_CONFIGURATION ADD ESTADO bit NOT NULL DEFAULT CAST(1 AS bit);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ESTADO",
                table: "WIS_USER");

            migrationBuilder.DropColumn(
                name: "ESTADO",
                table: "WIS_CONFIGURATION");
        }
    }
}
