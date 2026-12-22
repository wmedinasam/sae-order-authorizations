-- SOLO DEV. Crea el rol Operador y los usuarios de prueba operador y aprobador (contraseña 123, en claro).
-- Ejecutar a mano sobre ORDENES_COMPRA. No lo aplica la app ni las migraciones. Idempotente.
-- Requiere que el rol Aprobador ya exista (lo crea la migración SemillaAprobador).

USE ORDENES_COMPRA;
GO

IF NOT EXISTS (SELECT 1 FROM ROL WHERE Nombre = N'Operador')
    INSERT INTO ROL (Nombre, Descripcion, EsAdministrador, Estado)
    VALUES (N'Operador', N'Operador', 0, 1);
GO

INSERT INTO ROL_EMPRESA (RolId, EmpresaId)
SELECT r.Id, e.Id
FROM ROL r CROSS JOIN EMPRESA e
WHERE r.Nombre = N'Operador'
  AND NOT EXISTS (SELECT 1 FROM ROL_EMPRESA re WHERE re.RolId = r.Id AND re.EmpresaId = e.Id);
GO

IF NOT EXISTS (SELECT 1 FROM WIS_USER WHERE NICK_NAME = N'operador')
    INSERT INTO WIS_USER (FULL_NAME, NICK_NAME, PASSWORD, EMAIL, SEND_MAIL, ROL_ID, ACTIVATED_DATE, USER_ACTIVATES, ESTADO)
    VALUES (N'operador', N'operador', N'123', N'operador@admin.com', 0,
            (SELECT TOP 1 Id FROM ROL WHERE Nombre = N'Operador'), GETDATE(), 1, 1);
GO

IF NOT EXISTS (SELECT 1 FROM WIS_USER WHERE NICK_NAME = N'aprobador')
    INSERT INTO WIS_USER (FULL_NAME, NICK_NAME, PASSWORD, EMAIL, SEND_MAIL, ROL_ID, ACTIVATED_DATE, USER_ACTIVATES, ESTADO)
    VALUES (N'aprobador', N'aprobador', N'123', N'aprobador@admin.com', 0,
            (SELECT TOP 1 Id FROM ROL WHERE Nombre = N'Aprobador'), GETDATE(), 1, 1);
GO
