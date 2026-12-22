using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SAEOrderAuthorizations.Web.Migrations
{
    /// <inheritdoc />
    public partial class SemillaEmpresa : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // La empresa 01 solo se crea si no hay ninguna. El rol Admin ve todas las empresas existentes.
            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM EMPRESA)
                    INSERT INTO EMPRESA (Nombre, Direccion, DB_SAE, Sufijo, Estado)
                    VALUES (N'Empresa 01', NULL, N'SAE80Empre01', N'01', 1);

                INSERT INTO ROL_EMPRESA (RolId, EmpresaId)
                SELECT r.Id, e.Id
                FROM ROL r CROSS JOIN EMPRESA e
                WHERE r.Nombre = N'Admin'
                  AND NOT EXISTS (SELECT 1 FROM ROL_EMPRESA re WHERE re.RolId = r.Id AND re.EmpresaId = e.Id);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "EMPRESA",
                keyColumn: "Id",
                keyValue: 1);

            migrationBuilder.DeleteData(
                table: "ROL_EMPRESA",
                keyColumns: new[] { "EmpresaId", "RolId" },
                keyValues: new object[] { 1, 1 });
        }
    }
}
