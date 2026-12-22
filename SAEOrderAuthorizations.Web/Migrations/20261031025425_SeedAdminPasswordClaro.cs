using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SAEOrderAuthorizations.Web.Migrations
{
    /// <inheritdoc />
    public partial class SeedAdminPasswordClaro : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Solo cambia la semilla AES conocida. Una contraseña que el admin ya modificó no se toca.
            migrationBuilder.Sql("""
                UPDATE WIS_USER SET PASSWORD = N'123'
                WHERE NICK_NAME = N'admin' AND PASSWORD = N'0LUgYoMMkrK9hwpKJIMogA==';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "WIS_USER",
                keyColumn: "Id",
                keyValue: 1,
                column: "PASSWORD",
                value: "0LUgYoMMkrK9hwpKJIMogA==");
        }
    }
}
