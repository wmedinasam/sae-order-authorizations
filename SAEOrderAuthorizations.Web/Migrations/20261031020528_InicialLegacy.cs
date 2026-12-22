using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SAEOrderAuthorizations.Web.Migrations
{
    /// <inheritdoc />
    public partial class InicialLegacy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Tablas legacy: cada una se crea solo si no existe. Sobre una BD legacy ya poblada no hace nada.
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.EMPRESA', N'U') IS NULL
                CREATE TABLE [EMPRESA] (
                    [Id] int NOT NULL IDENTITY,
                    [Nombre] nvarchar(50) NULL,
                    [Direccion] nvarchar(50) NULL,
                    [DB_SAE] nvarchar(50) NULL,
                    [Sufijo] nvarchar(10) NULL,
                    [Estado] bit NULL,
                    CONSTRAINT [PK_EMPRESA] PRIMARY KEY ([Id])
                );
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.ROL', N'U') IS NULL
                CREATE TABLE [ROL] (
                    [Id] int NOT NULL IDENTITY,
                    [Nombre] nvarchar(50) NULL,
                    [Descripcion] nvarchar(50) NULL,
                    [EsAdministrador] bit NULL,
                    [Estado] bit NULL,
                    CONSTRAINT [PK_ROL] PRIMARY KEY ([Id])
                );
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.ROL_EMPRESA', N'U') IS NULL
                CREATE TABLE [ROL_EMPRESA] (
                    [RolId] int NOT NULL,
                    [EmpresaId] int NOT NULL,
                    CONSTRAINT [PK_ROL_EMPRESA] PRIMARY KEY ([RolId], [EmpresaId])
                );
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.WIS_CONFIGURATION', N'U') IS NULL
                CREATE TABLE [WIS_CONFIGURATION] (
                    [Id] int NOT NULL IDENTITY,
                    [KEY] nvarchar(25) NULL,
                    [VALUE] nvarchar(255) NULL,
                    CONSTRAINT [PK_WIS_CONFIGURATION] PRIMARY KEY ([Id])
                );
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.WIS_Orders', N'U') IS NULL
                CREATE TABLE [WIS_Orders] (
                    [Id] int NOT NULL IDENTITY,
                    [EmpresaId] int NULL,
                    [IdOrder] nvarchar(20) NOT NULL,
                    [IdSupplier] nvarchar(10) NOT NULL,
                    [OrdDate] datetime2 NOT NULL,
                    [Status] nvarchar(1) NOT NULL,
                    [Total] float NOT NULL,
                    CONSTRAINT [PK_WIS_Orders] PRIMARY KEY ([Id])
                );
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.WIS_USER', N'U') IS NULL
                CREATE TABLE [WIS_USER] (
                    [Id] int NOT NULL IDENTITY,
                    [FULL_NAME] nvarchar(50) NULL,
                    [NICK_NAME] nvarchar(15) NULL,
                    [PASSWORD] nvarchar(50) NULL,
                    [EMAIL] nvarchar(50) NULL,
                    [SEND_MAIL] bit NULL,
                    [ROL_ID] int NULL,
                    [ACTIVATED_DATE] datetime2 NULL,
                    [USER_ACTIVATES] int NULL,
                    CONSTRAINT [PK_WIS_USER] PRIMARY KEY ([Id])
                );
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID(N'dbo.WIS_WorkLog', N'U') IS NULL
                CREATE TABLE [WIS_WorkLog] (
                    [Id] int NOT NULL IDENTITY,
                    [EmpresaId] int NULL,
                    [CorrelatorId] nvarchar(250) NOT NULL,
                    [LogDate] datetime2 NOT NULL,
                    [IdOrder] nvarchar(25) NOT NULL,
                    [Descr] nvarchar(250) NOT NULL,
                    [UserId] nvarchar(50) NOT NULL,
                    [IdSupplier] nchar(10) NULL,
                    CONSTRAINT [PK_WIS_WorkLog] PRIMARY KEY ([Id])
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EMPRESA");

            migrationBuilder.DropTable(
                name: "ROL");

            migrationBuilder.DropTable(
                name: "ROL_EMPRESA");

            migrationBuilder.DropTable(
                name: "WIS_CONFIGURATION");

            migrationBuilder.DropTable(
                name: "WIS_Orders");

            migrationBuilder.DropTable(
                name: "WIS_USER");

            migrationBuilder.DropTable(
                name: "WIS_WorkLog");
        }
    }
}
