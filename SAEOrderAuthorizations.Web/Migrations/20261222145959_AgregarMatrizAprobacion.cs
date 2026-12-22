using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SAEOrderAuthorizations.Web.Migrations
{
    /// <inheritdoc />
    public partial class AgregarMatrizAprobacion : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Tablas nuevas, cada una con guarda. La tabla y su índice van en lotes separados (SQL Server compila por lote).
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.WIS_APPROVAL_MATRIX', N'U') IS NULL
                CREATE TABLE [WIS_APPROVAL_MATRIX] (
                    [Id] int NOT NULL IDENTITY,
                    [EmpresaId] int NOT NULL,
                    [NumMoneda] int NOT NULL,
                    [MontoDesde] decimal(18,2) NOT NULL,
                    [MontoHasta] decimal(18,2) NULL,
                    [Destinatarios] nvarchar(500) NOT NULL,
                    [Estado] bit NOT NULL DEFAULT CAST(1 AS bit),
                    [Actualizado] datetime2 NOT NULL,
                    CONSTRAINT [PK_WIS_APPROVAL_MATRIX] PRIMARY KEY ([Id])
                );
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.WIS_APPROVAL_REQUEST', N'U') IS NULL
                CREATE TABLE [WIS_APPROVAL_REQUEST] (
                    [Id] int NOT NULL IDENTITY,
                    [EmpresaId] int NOT NULL,
                    [IdOrder] nvarchar(25) NOT NULL,
                    [Enviada] datetime2 NULL,
                    [Intentos] int NOT NULL,
                    [Error] nvarchar(500) NULL,
                    CONSTRAINT [PK_WIS_APPROVAL_REQUEST] PRIMARY KEY ([Id])
                );
                """);

            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_WIS_APPROVAL_REQUEST_EmpresaId_IdOrder' AND object_id = OBJECT_ID(N'dbo.WIS_APPROVAL_REQUEST'))
                CREATE UNIQUE INDEX [IX_WIS_APPROVAL_REQUEST_EmpresaId_IdOrder] ON [WIS_APPROVAL_REQUEST] ([EmpresaId], [IdOrder]);
                """);

            // Las órdenes que ya estaban pendientes se marcan como notificadas: al instalar la matriz no sale una ráfaga de correos.
            // La clave es IdOrder sin espacios, igual que en la app.
            migrationBuilder.Sql("""
                INSERT INTO WIS_APPROVAL_REQUEST (EmpresaId, IdOrder, Enviada, Intentos, Error)
                SELECT x.EmpresaId, x.IdOrder, GETDATE(), 0, NULL
                FROM (
                    SELECT DISTINCT wo.EmpresaId, LTRIM(RTRIM(wo.IdOrder)) AS IdOrder
                    FROM WIS_Orders wo
                    WHERE wo.Status = 'P' AND wo.EmpresaId IS NOT NULL
                ) x
                WHERE NOT EXISTS (SELECT 1 FROM WIS_APPROVAL_REQUEST r WHERE r.EmpresaId = x.EmpresaId AND r.IdOrder = x.IdOrder);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WIS_APPROVAL_MATRIX");

            migrationBuilder.DropTable(
                name: "WIS_APPROVAL_REQUEST");
        }
    }
}
