using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SAEOrderAuthorizations.Web.Migrations
{
    /// <inheritdoc />
    public partial class AgregarEtiquetaMoneda : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Idempotente: la etiqueta {Moneda} se agrega solo si la plantilla aún no la tiene.
            migrationBuilder.Sql("""
                UPDATE WIS_CONFIGURATION
                SET [VALUE] = REPLACE([VALUE], N'{Total de la Orden}', N'{Moneda} {Total de la Orden}')
                WHERE [KEY] = 'MailBody'
                  AND [VALUE] LIKE N'%{Total de la Orden}%'
                  AND [VALUE] NOT LIKE N'%{Moneda}%';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
