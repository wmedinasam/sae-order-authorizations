using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SAEOrderAuthorizations.Web.Migrations
{
    /// <inheritdoc />
    public partial class AgregarBloqueoOrdenes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // La tabla y el índice van en lotes separados: SQL Server compila cada lote antes de ejecutarlo.
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.WIS_ORDER_LOCK', N'U') IS NULL
                CREATE TABLE [WIS_ORDER_LOCK] (
                    [Id] int NOT NULL IDENTITY,
                    [EmpresaId] int NOT NULL,
                    [IdOrder] nvarchar(25) NOT NULL,
                    [UsuarioId] int NOT NULL,
                    [Expira] datetime2 NOT NULL,
                    [Actualizado] datetime2 NOT NULL,
                    CONSTRAINT [PK_WIS_ORDER_LOCK] PRIMARY KEY ([Id])
                );
                """);

            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_WIS_ORDER_LOCK_EmpresaId_IdOrder' AND object_id = OBJECT_ID(N'dbo.WIS_ORDER_LOCK'))
                CREATE UNIQUE INDEX [IX_WIS_ORDER_LOCK_EmpresaId_IdOrder] ON [WIS_ORDER_LOCK] ([EmpresaId], [IdOrder]);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "WIS_ORDER_LOCK");
        }
    }
}
