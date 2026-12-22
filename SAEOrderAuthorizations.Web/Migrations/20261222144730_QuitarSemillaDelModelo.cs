using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SAEOrderAuthorizations.Web.Migrations
{
    /// <inheritdoc />
    public partial class QuitarSemillaDelModelo : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Solo cambia el modelo de EF: las semillas ya están en migraciones con guardas.
            // No se borran filas: son datos de producción y pueden llevar cambios del admin.
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Sin acción: no se vuelven a insertar semillas con Id fijo.
        }
    }
}
