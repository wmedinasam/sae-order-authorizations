using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace SAEOrderAuthorizations.Web.Migrations
{
    /// <inheritdoc />
    public partial class AgregarSemillaLegacy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Semillas por clave natural (no por Id): una BD legacy ya tiene sus filas y no se duplican.
            // Las claves siguen siendo MailFrom: RenombrarMailFromAMailUser la convierte en MailUser conservando su valor.
            // La guarda mira MailUser también: si ya se renombró, repetir la migración no deja una MailFrom huérfana.
            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM ROL WHERE Nombre = N'Admin')
                    INSERT INTO ROL (Nombre, Descripcion, EsAdministrador, Estado)
                    VALUES (N'Admin', N'Administrador', 1, 1);

                IF NOT EXISTS (SELECT 1 FROM WIS_USER WHERE NICK_NAME = N'admin')
                    INSERT INTO WIS_USER (FULL_NAME, NICK_NAME, PASSWORD, EMAIL, SEND_MAIL, ROL_ID, ACTIVATED_DATE, USER_ACTIVATES)
                    VALUES (N'administrador', N'admin', N'0LUgYoMMkrK9hwpKJIMogA==', N'admin@admin.com', 0,
                            (SELECT TOP 1 Id FROM ROL WHERE Nombre = N'Admin'), GETDATE(), 1);

                IF NOT EXISTS (SELECT 1 FROM WIS_CONFIGURATION WHERE [KEY] IN (N'MailFrom', N'MailUser'))
                    INSERT INTO WIS_CONFIGURATION ([KEY], [VALUE]) VALUES (N'MailFrom', N'');

                IF NOT EXISTS (SELECT 1 FROM WIS_CONFIGURATION WHERE [KEY] = N'MailPassword')
                    INSERT INTO WIS_CONFIGURATION ([KEY], [VALUE]) VALUES (N'MailPassword', N'');

                IF NOT EXISTS (SELECT 1 FROM WIS_CONFIGURATION WHERE [KEY] = N'MailSubject')
                    INSERT INTO WIS_CONFIGURATION ([KEY], [VALUE]) VALUES (N'MailSubject', N'');

                IF NOT EXISTS (SELECT 1 FROM WIS_CONFIGURATION WHERE [KEY] = N'MailBody')
                    INSERT INTO WIS_CONFIGURATION ([KEY], [VALUE]) VALUES (N'MailBody', N'');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "ROL",
                keyColumn: "Id",
                keyValue: 1);

            migrationBuilder.DeleteData(
                table: "WIS_CONFIGURATION",
                keyColumn: "Id",
                keyValue: 1);

            migrationBuilder.DeleteData(
                table: "WIS_CONFIGURATION",
                keyColumn: "Id",
                keyValue: 2);

            migrationBuilder.DeleteData(
                table: "WIS_CONFIGURATION",
                keyColumn: "Id",
                keyValue: 3);

            migrationBuilder.DeleteData(
                table: "WIS_CONFIGURATION",
                keyColumn: "Id",
                keyValue: 4);

            migrationBuilder.DeleteData(
                table: "WIS_USER",
                keyColumn: "Id",
                keyValue: 1);
        }
    }
}
