using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SAEOrderAuthorizations.Web.Migrations
{
    /// <inheritdoc />
    public partial class AgregarUsuarioEmpresa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WIS_USER_EMPRESA",
                columns: table => new
                {
                    UsuarioId = table.Column<int>(type: "int", nullable: false),
                    EmpresaId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WIS_USER_EMPRESA", x => new { x.UsuarioId, x.EmpresaId });
                });

            // Los usuarios conservan el acceso que tenían por su rol: se copia ROL_EMPRESA a cada usuario (sin duplicar).
            migrationBuilder.Sql("""
                INSERT INTO WIS_USER_EMPRESA (UsuarioId, EmpresaId)
                SELECT u.Id, re.EmpresaId
                FROM WIS_USER u
                JOIN ROL_EMPRESA re ON re.RolId = u.ROL_ID
                WHERE NOT EXISTS (SELECT 1 FROM WIS_USER_EMPRESA x WHERE x.UsuarioId = u.Id AND x.EmpresaId = re.EmpresaId);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WIS_USER_EMPRESA");
        }
    }
}
