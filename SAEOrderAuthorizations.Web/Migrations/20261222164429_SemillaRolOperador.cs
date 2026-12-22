using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SAEOrderAuthorizations.Web.Migrations
{
    /// <inheritdoc />
    public partial class SemillaRolOperador : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Los tres roles fijos (Admin, Operador, Aprobador) no se crean desde la UI: son parte del esquema.
            // Solo el rol; los usuarios de prueba van en Scripts/dev-usuarios-prueba.sql.
            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM ROL WHERE Nombre = N'Operador')
                    INSERT INTO ROL (Nombre, Descripcion, EsAdministrador, Estado)
                    VALUES (N'Operador', N'Operador', 0, 1);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
