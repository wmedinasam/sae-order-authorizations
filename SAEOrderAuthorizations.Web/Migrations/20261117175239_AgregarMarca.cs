using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SAEOrderAuthorizations.Web.Migrations
{
    /// <inheritdoc />
    public partial class AgregarMarca : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.WIS_BRANDING', N'U') IS NULL
                CREATE TABLE [WIS_BRANDING] (
                    [Slot] nvarchar(20) NOT NULL,
                    [Contenido] varbinary(max) NULL,
                    [TipoMime] nvarchar(50) NULL,
                    [NombreArchivo] nvarchar(255) NULL,
                    [Actualizado] datetime2 NOT NULL,
                    [Estado] bit NOT NULL DEFAULT CAST(1 AS bit),
                    CONSTRAINT [PK_WIS_BRANDING] PRIMARY KEY ([Slot])
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WIS_BRANDING");
        }
    }
}
