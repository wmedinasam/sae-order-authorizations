using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SAEOrderAuthorizations.Web.Migrations
{
    /// <inheritdoc />
    public partial class AgregarLicencia : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.WIS_LICENCIA', N'U') IS NULL
                CREATE TABLE [WIS_LICENCIA] (
                    [Id] int NOT NULL IDENTITY,
                    [LicenseId] uniqueidentifier NOT NULL,
                    [Serial] bigint NOT NULL,
                    [Cliente] nvarchar(100) NOT NULL,
                    [Plan] nvarchar(10) NOT NULL,
                    [Edicion] nvarchar(20) NOT NULL,
                    [MaxEmpresas] int NOT NULL,
                    [MaxUsuarios] int NOT NULL,
                    [Emitida] datetime2 NOT NULL,
                    [ValidFrom] datetime2 NOT NULL,
                    [ValidTo] datetime2 NULL,
                    [GraceDays] int NOT NULL,
                    [MaxVersionMayor] int NULL,
                    [Archivo] varbinary(max) NOT NULL,
                    [CargadaUtc] datetime2 NOT NULL,
                    [CargadaPor] int NOT NULL,
                    CONSTRAINT [PK_WIS_LICENCIA] PRIMARY KEY ([Id])
                );
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.WIS_LICENCIA_INSTALACION', N'U') IS NULL
                CREATE TABLE [WIS_LICENCIA_INSTALACION] (
                    [Id] int NOT NULL IDENTITY,
                    [InstallationId] uniqueidentifier NOT NULL,
                    [UltimoVisto] datetime2 NULL,
                    CONSTRAINT [PK_WIS_LICENCIA_INSTALACION] PRIMARY KEY ([Id])
                );
                """);

            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_WIS_LICENCIA_LicenseId_Serial' AND object_id = OBJECT_ID(N'dbo.WIS_LICENCIA'))
                CREATE UNIQUE INDEX [IX_WIS_LICENCIA_LicenseId_Serial] ON [WIS_LICENCIA] ([LicenseId], [Serial]);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WIS_LICENCIA");

            migrationBuilder.DropTable(
                name: "WIS_LICENCIA_INSTALACION");
        }
    }
}
