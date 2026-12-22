using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SAEOrderAuthorizations.Web.Migrations
{
    /// <inheritdoc />
    public partial class SemillaAprobador : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Solo el rol: el código lo exige (política Aprobador). Los usuarios de prueba van en Scripts/dev-usuarios-prueba.sql.
            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM ROL WHERE Nombre = N'Aprobador')
                    INSERT INTO ROL (Nombre, Descripcion, EsAdministrador, Estado)
                    VALUES (N'Aprobador', N'Aprobador de órdenes', 0, 1);

                INSERT INTO ROL_EMPRESA (RolId, EmpresaId)
                SELECT r.Id, e.Id
                FROM ROL r CROSS JOIN EMPRESA e
                WHERE r.Nombre = N'Aprobador'
                  AND NOT EXISTS (SELECT 1 FROM ROL_EMPRESA re WHERE re.RolId = r.Id AND re.EmpresaId = e.Id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "ROL",
                keyColumn: "Id",
                keyValue: 3);

            migrationBuilder.DeleteData(
                table: "ROL_EMPRESA",
                keyColumns: new[] { "EmpresaId", "RolId" },
                keyValues: new object[] { 1, 3 });

            migrationBuilder.DeleteData(
                table: "WIS_USER",
                keyColumn: "Id",
                keyValue: 3);
        }
    }
}
