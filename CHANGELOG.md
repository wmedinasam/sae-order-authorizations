# Changelog

Formato basado en [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/). Versiones según [Versionado Semántico](https://semver.org/lang/es/).

## [1.1.1] - 2026-12-22

Issue: [#18](https://github.com/wmedinasam/sae-order-authorizations/issues/18)

### Agregado

- `README.md` con arquitectura, stack, flujo de colaboración y manual de instalación en producción (Windows con IIS y Linux con systemd).
- Verificación de licencia documentada: datos a enviar al emisor, configuración de `Licencia:ClavePublica` y `Licencia:AppSecret`, y tabla de estados.
- Pipeline `ci` en cada PR a `main`: compila, prueba y exige una versión mayor y su sección en este CHANGELOG.
- Pipeline `release` al integrar en `main`: crea el tag `vX.Y.Z` y publica el ZIP con su `.sha256` como release de GitHub.

### Notas de actualización

- Sin cambios de comportamiento en la aplicación.

Issue: [#10](https://github.com/wmedinasam/sae-order-authorizations/issues/10)

### Agregado

- **Matriz de aprobación** por empresa, moneda y monto (`/matriz-aprobacion`, solo administrador). Cada regla define su rango de monto (sin tope opcional) y los correos que reciben la solicitud.
- **Solicitud de aprobación** por correo para cada orden pendiente. Va a los correos de las reglas que coinciden, o al correo general si ninguna coincide. Si el envío falla, se reintenta hasta 3 veces y el error queda registrado.
- Plantilla de la solicitud de aprobación en Configuración → Correo.
- Etiqueta `{Moneda}` en las plantillas de correo.
- Script `Scripts/dev-usuarios-prueba.sql` (solo dev) para los usuarios de prueba `operador` y `aprobador`.

### Cambiado

- **Multimoneda:** la lista, el detalle y los correos muestran la moneda del documento y su monto en esa moneda (`CAN_TOT / TIPCAMB`). Antes se mostraba el monto en moneda principal y sin moneda.
- El total de la lista sale de SAE (`CAN_TOT`), no de `WIS_Orders.Total`.
- **Migraciones idempotentes:** la cadena funciona sobre una BD inexistente, vacía o legacy ya poblada. Las semillas se buscan por clave natural, no por Id fijo.
- El modelo de EF ya no tiene datos semilla. Las semillas viven solo en migraciones.
- Los usuarios de prueba `operador` y `aprobador` ya no se crean en las migraciones.

### Corregido

- Repetir las migraciones sobre una BD ya poblada no duplica filas ni deja una clave `MailFrom` huérfana.
- Sobre una BD legacy de `ORDENES_COMPRA`, las migraciones ya no fallan al crear tablas que existen.

### Notas de actualización

- Al migrar una BD existente, las órdenes que ya estaban pendientes se marcan como notificadas. No recibirán solicitud de aprobación.
- Si el usuario `admin` tiene la contraseña semilla del script maestro, la migración `SeedAdminPasswordClaro` la cambia a `123`. Cámbiala después de migrar.
- La aplicación aplica las migraciones pendientes al iniciar. Respaldar la BD antes de actualizar.
