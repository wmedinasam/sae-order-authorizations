using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SAEOrderAuthorizations.Web.Migrations
{
    /// <inheritdoc />
    public partial class QuitarSendMailUsuario : Migration
    {
        // Con guardas: si la columna ya no existe no falla, y quita antes su DEFAULT si lo tuviera.
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF COL_LENGTH('WIS_USER', 'SEND_MAIL') IS NOT NULL
BEGIN
    DECLARE @df sysname = (SELECT d.name FROM sys.default_constraints d
        JOIN sys.columns c ON c.default_object_id = d.object_id
        WHERE c.object_id = OBJECT_ID('WIS_USER') AND c.name = 'SEND_MAIL');
    IF @df IS NOT NULL EXEC('ALTER TABLE WIS_USER DROP CONSTRAINT [' + @df + ']');
    ALTER TABLE WIS_USER DROP COLUMN SEND_MAIL;
END");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF COL_LENGTH('WIS_USER', 'SEND_MAIL') IS NULL
    ALTER TABLE WIS_USER ADD SEND_MAIL bit NULL;");
        }
    }
}
