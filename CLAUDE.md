# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

> Idioma: este archivo y la comunicación con el usuario van en **español**.

## Contexto de la tarea (leer primero)

Este repo tiene dos partes:
- **Proyecto principal (nuevo):** `SAEOrderAuthorizations.Web/`, Blazor Web App (Interactive Server) en **.NET 10** con EF Core + SQL Server, dentro de `SAEOrderAuthorizations.Web.slnx` (raíz). Reemplaza a la app WPF.
- **Legacy (solo backup/referencia funcional):** `ORD_SAE/` y `OrdenesSAE/OrdenesSAE.sln`, WPF / .NET Framework 4.0 (autorización de órdenes de compra sobre Aspel SAE). **No modificarlos**; leerlos para extraer reglas de negocio. WPF no compila en Linux.

Reglas:
- Todo el SQL del proyecto nuevo va con **EF Core y migraciones**; nada de SQL armado con strings.
- La BD `ORDENES_COMPRA` **ya existe**: nunca sobrescribirla ni recrearla. `Program.cs` ejecuta `Database.MigrateAsync()` (crea la BD solo si no existe y aplica solo migraciones pendientes). Las migraciones sobre tablas legacy existentes deben ir con guardas (`IF OBJECT_ID(...) IS NULL`) o baseline manual en `__EFMigrationsHistory`; sin DDL destructivo. Excepción aprobada: `QuitarSendMailUsuario` elimina `WIS_USER.SEND_MAIL` (check sin uso), con guardas en `Up`/`Down`.
- Cadena de conexión `ConnectionStrings:Default`: `appsettings.json` lleva servidor/BD/usuario **sin contraseña**; la contraseña va en **User Secrets** (dev) o en la variable `ConnectionStrings__Default` (prod).
- No hacer commits salvo que el usuario lo pida. Rama principal: `main`. Cada cambio va en una rama enlazada a un issue (`gh issue develop <n> --base main`) y entra a `main` por PR. Las ramas integradas se borran (local y GitHub).

## Comandos

```bash
dotnet build SAEOrderAuthorizations.Web.slnx
dotnet run --project SAEOrderAuthorizations.Web
dotnet ef migrations add <Nombre> --project SAEOrderAuthorizations.Web
dotnet ef database update --project SAEOrderAuthorizations.Web
dotnet test SAEOrderAuthorizations.Web.slnx --filter <Nombre>
```

Legacy: solo Windows + Visual Studio; sin tests, linter ni CI. Depende de `Newtonsoft.Json 12.0.3` vía `..\packages\` (no versionada).

## Estado del proyecto nuevo

`Data/AppDbContext.cs` mapea las 7 tablas legacy de `ORDENES_COMPRA` (`EMPRESA`, `ROL`, `ROL_EMPRESA`, `WIS_USER`, `WIS_CONFIGURATION`, `WIS_Orders`, `WIS_WorkLog`) con entidades en `Data/Entities/`. La migración `InicialLegacy` crea esas tablas y `AgregarSemillaLegacy` inserta la semilla del script maestro (rol Admin, usuario `administrador` y claves de correo vacías). `SemillaEmpresa` agrega la empresa 01 (`DB_SAE` = `SAE80Empre01`, sufijo `01`) y la asocia a los roles Admin y Aprobador en `ROL_EMPRESA`.
- **Migraciones idempotentes:** cada `CREATE` tiene guarda (`OBJECT_ID`, `sys.indexes`, `COL_LENGTH`) y cada semilla se busca por clave natural (`NICK_NAME`, `Nombre`, `KEY`), nunca por Id fijo. Así la cadena corre sobre BD inexistente, vacía o legacy ya poblada. Repetirla no duplica filas. El modelo EF ya no tiene `HasData`: las semillas viven solo en migraciones.
- Los usuarios de prueba `operador` y `aprobador` no se siembran en migraciones: están en `Scripts/dev-usuarios-prueba.sql` (solo dev).
- Ya implementado: autenticación por cookie, páginas de administración, órdenes, multimoneda, matriz de aprobación y correo (la contraseña sigue en claro, ver deuda temporal). Pendiente: vistas y SPs legacy (`WIS_viewLogView`, `Sp_GetOrders`, `Sp_OrderHeader`, `Sp_OrderDetail`; las órdenes hoy se leen con consultas parametrizadas en `OrdenesService`).
- El script maestro es la fuente de verdad del esquema; los `SCRIPTS/TABLE/*.sql` apuntan a `SAE70Empre01` y no coinciden (p. ej. `WIS_USER` usa `ROL` ahí, `ROL_ID` en el maestro).
- Una BD legacy con tablas ya existentes se migra con la cadena normal (`dotnet ef database update`): las migraciones tienen guardas y no duplican datos. Probado sobre el script maestro y sobre BD vacía.

## Arquitectura del legacy (lo que hay que portar)

Capas en `ORD_SAE/` (namespace raíz `ORD_SAE`):

- `VIEW/` — ventanas WPF (XAML + code-behind): `InicioSesion`, `LoginAccess`, `MenuPrincipal`, `Autorizaciones`, `OrdenDetalle`, `CancelReason`, `Bitacora`, `Usuarios`, `Roles`, `Empresas`, `RolEmpresa`, `Configuracion`. `MainWindow` está vacío.
- `MODEL/` — clases que **mezclan entidad + acceso a datos** (p. ej. `UserModel.GetUser()`, `ConfigurationModel.GetConfiguration()`), devuelven `ResponseModel<T>` (`Success`, `Message`, `Object`).
- `SERVICE/DataAction.cs` — todas las consultas/comandos SQL como strings (ROL, usuarios, empresas, órdenes, bitácora). Las órdenes se autorizan/rechazan con `UPDATE WIS_Orders` + `UPDATE <BD_SAE>.dbo.COMPO<sufijo>` (`BLOQ`, `STATUS`).
- `DB/DataBaseAction.cs` + `DAO/` — ejecución ADO.NET (`SqlConnection`, `DataSet`) y soporte para SPs (`DaoProcedure`, `DaoParameter`).
- `SERVICE/MailService.cs` — notificaciones por `System.Net.Mail`; destinatarios = usuarios con `SendMail` que no son administradores ni rol `OC`/`CONTA`; asunto/cuerpo/credenciales vienen de la tabla de configuración.
- `SERVICE/Seguridad.cs` + `HandleCfg.cs` — cifrado AES (extensiones `EncriptarDatos()` / `DesencriptarDatos()`) y lectura/escritura del archivo de configuración.
- `SCRIPTS/` — DDL de la BD propia `ORDENES_COMPRA` (`Script Master MultiEmpresas.sql` crea todo), tablas `WIS_*`, vistas y SPs `WIS_OrderHeader` / `WIS_OrderDetail`.

### Modelo multiempresa
Una BD propia `ORDENES_COMPRA` (tablas `EMPRESA`, `ROL`, `ROL_EMPRESA`, `WIS_USER`, `WIS_Orders`, `WIS_WorkLog`, configuración) + **una BD de Aspel SAE por empresa** (`EMPRESA.DB_SAE`, `EMPRESA.Sufijo`). Las tablas SAE se arman dinámicamente (`{db}.dbo.COMPO{sufijo}`). Roles se asocian a empresas vía `ROL_EMPRESA`.

### Configuración
`Configuration.cfg` en el directorio actual, JSON cifrado con AES (usuario/clave SQL, instancia, `BdSae`). `DaoConnection` lo lee en **cada** conexión y arma el connection string a `ORDENES_COMPRA`.

## Deuda que NO se debe replicar en el port

- SQL por interpolación de strings en `DataAction` → inyección SQL. Usar EF Core o consultas parametrizadas.
- Clave e IV AES hardcodeados en `Seguridad.cs`; contraseñas en `WIS_USER.PASSWORD` (varchar(50), probablemente reversibles). Usar secretos/User Secrets y hash de contraseñas (Identity).
- Credenciales de BD y de correo en un archivo local cifrado → mover a configuración de .NET (`appsettings` + secretos).
- Lógica de datos dentro de los `MODEL` y code-behind → separar en servicios/componentes Blazor.
- Nombres con typos heredados (`PurshaseOrderModel`, `SystemConfugurationModel`): no copiarlos.

## Autenticación (proyecto nuevo)

- Cookie auth (`AddCookie`, `LoginPath = /login`) con `FallbackPolicy` que exige sesión: todo endpoint requiere login salvo `[AllowAnonymous]`.
- `Components/Pages/Login.razor` valida contra `Usuarios` + `Roles` (rol con `Estado = true`) y firma la cookie. Login es SSR estático (`ExcludeFromInteractiveRouting`) porque `SignInAsync` necesita `HttpContext`.
- `POST /auth/logout` cierra la sesión. El dashboard es `Components/Pages/Home.razor`.
- **Deuda temporal:** la contraseña se compara en claro (`WIS_USER.PASSWORD`). Pendiente: hash. El admin semilla usa `123` (migración `SeedAdminPasswordClaro`).

## Marca y tema visual (proyecto nuevo)

- Fuente: skill `wis-brand-kit` (`~/.claude/skills/wis-brand-kit/brand/`). Assets copiados a `SAEOrderAuthorizations.Web/wwwroot/brand/` (web, fonts, logos, web-icons).
- Tema **oscuro por defecto**: `App.razor` fija `data-theme="dark"` y el `body` usa `wis-brand`. Las vistas usan las clases `wis-*` (`wis-card`, `wis-button`, `wis-input`, `wis-h2`…) y tokens `--wis-*` de `brand-tokens.css`.
- Logo por defecto en fondo oscuro: `brand/logos/svg/wis-logo-horizontal-on-dark.svg`; favicon por defecto `brand/web-icons/favicon.svg`. Son el respaldo cuando la empresa no sube nada.
- **Marca personalizable** (Configuración → Marca, solo admin): logo del menú lateral, logo del login, favicon y nombre de la empresa. Los archivos van en la tabla `WIS_BRANDING` (`Data/Entities/Marca.cs`, `varbinary(max)`, soft delete con `Estado`); el nombre en la clave `CompanyName` de `WIS_CONFIGURATION`.
- `Services/MarcaService.cs`: `ObtenerAsync()` (caché `IMemoryCache`, invalidada al guardar o restaurar), `GuardarAsync` (valida por firma del archivo: PNG, JPG, WebP; ICO solo en favicon; límites 512 KB logos y 128 KB favicon), `RestaurarAsync`, `GuardarNombreAsync`. Sin SVG: un SVG del mismo origen puede ejecutar scripts.
- Endpoint `GET /branding/{slot}` (`Program.cs`) con `AllowAnonymous` para que el login vea el logo. Sirve `nosniff`, caché inmutable con `?v=` (ticks de `Actualizado`) y ETag. Está excluido de `UseStatusCodePagesWithReExecute` para que un slot vacío dé 404 real.
- Títulos de pestaña con `Components/Shared/TituloPagina.razor` (`Texto · NombreEmpresa`); no usar `PageTitle` literal.
- `UseStaticFiles()` va antes de `UseAuthentication()` para que los assets de marca sean públicos; el resto de rutas sigue protegido.

## Sistema de UI

- Componentes compartidos en `Components/Shared/`: `PaginaEncabezado` (título + acciones, sin caja), `EstadoBadge` (activo/inactivo/pendiente/autorizada/rechazada, siempre con texto), `EstadoVacio` (fila vacía de tabla), `Icono` (SVG inline; lo usan `IconButton` y `NavMenu`).
- Páginas de lista: `PaginaEncabezado` → `.wis-toolbar` (filtros, `.wis-check`) → alerta (`.wis-alert-ok` / `.wis-alert-error`) → `.wis-card.wis-seccion-tabla` con `.wis-table.wis-table--cards` (en móvil se apila; cada `td` lleva `data-label`). Acciones de fila dentro de `.wis-acciones`; formularios de modal usan `.wis-form-acciones`.
- `wwwroot/app.js` (sin interop): menú móvil (`data-nav-open` en `.wis-app`), trampa de foco en `.wis-modal`, mostrar contraseña (`data-toggle-password`) y `aria-busy` en formularios con `data-busy-on-submit`.
- Movimiento solo dentro de `@media (prefers-reduced-motion: no-preference)`. Colores semánticos y `--wis-on-solid`/`--wis-overlay` en `app.css`; no hardcodear colores.
- Bootstrap se eliminó (no se usaba).
- Fechas en pantalla: siempre con `Services/FormatoFecha` (día, mes abreviado en español y año, p. ej. 31/Oct/2026). No usar `ToString("d")` ni formatos numéricos. Los correos aún usan `dd/MM/yyyy`.

## Menú y autorización por rol (proyecto nuevo)

- Política `Administrador` = claim `EsAdministrador` = `True` (lo emite `Login.razor` desde `Rol.EsAdministrador`). Las páginas de administración (`Empresas`, `Usuarios`, `Roles`, `Configuracion`) llevan `[Authorize(Policy = "Administrador")]`. Un usuario sin permiso va a `/acceso-denegado`.
- Layouts: `AuthLayout` (login, solo cabecera con logo) y `MainLayout` (barra lateral `NavMenu` + contenido). Todo módulo nuevo usa `MainLayout` por defecto.
- El claim se fija al iniciar sesión: si cambia el rol de un usuario, debe volver a ingresar.
- Usuario o rol desactivados: `SesionService.EsActivaAsync` se consulta en cada petición (`OnValidatePrincipal` de la cookie) y cada minuto por circuito (`RevalidacionSesionProvider`). `ProcesarAsync` también valida usuario, rol y empresa activos.
- `Routes.razor` usa `AuthorizeRouteView`; el `NotAuthorized` lo maneja `Components/Shared/RedirigirAcceso.razor`.
- El menú oculta los enlaces de administración, pero la protección real está en la política de cada página.
- Usuarios de prueba (dev, contraseña `123` en claro): `admin` (rol Admin, acceso total, sembrado por migración) y `operador` (rol Operador, sin acceso a módulos de administración). `operador` y `aprobador` se crean con `Scripts/dev-usuarios-prueba.sql`, a mano y solo en dev.

## Órdenes y autorización (proyecto nuevo)

- Rol `Aprobador` (usuario `aprobador` / `123`, dev) es el único que autoriza o rechaza (`OrdenesService.ProcesarAsync` valida el rol en servidor). `admin` y `operador` solo consultan.
- `Services/OrdenesService.cs` lee órdenes desde SAE con `SqlQueryRaw` (valores como parámetros). El nombre de BD y el sufijo de `EMPRESA` se validan con regex antes de armar `[BD].dbo.[TABLA{sufijo}]`. No copiar el SQL concatenado del legacy (`ORD_SAE/SERVICE/DataAction.cs`).
- Autorizar/rechazar corre en una transacción: `WIS_Orders.Status` (`P`→`O`/`R`, con filtro `Status='P'` para evitar doble proceso), `COMPO{sufijo}.BLOQ='N'` (y `STATUS='C'` al rechazar) y una entrada en `WIS_WorkLog` (`BitacoraEntrada`). El rechazo exige comentario (máx. 150).
- PopUp en `Components/Orders/OrdenModal.razor` (pestañas Partidas e Historial). Es Interactive Server; el resto de páginas siguen SSR.
- Datos de prueba de SAE: `SAEOrderAuthorizations.Web/Scripts/dev-ordenes-prueba.sql`, se ejecuta a mano y solo en dev.

- Refresco automático: `Services/OrdenesMonitor.cs` (singleton `BackgroundService`) avisa cada `OrdenesRefreshSegundos` (clave de `WIS_CONFIGURATION`, default 30 s, mínimo 5; se lee en cada ciclo) y cada lista abierta recarga su empresa sin reiniciar la página ni cerrar la orden abierta. Después de avisar, el mismo ciclo llama `SolicitudAprobacionService.ProcesarPendientesAsync`.

## Multimoneda (órdenes)

- SAE guarda todos los montos en la moneda principal de la empresa (`NUM_MONED` 1: GTQ o MXN). Cada documento trae `COMPO.NUM_MONED` y `COMPO.TIPCAMB`. El monto en la moneda del documento es `CAN_TOT / TIPCAMB` (`Monto.EnMonedaDocumento`, `Services/OrdenesModels.cs`). `TIPCAMB` nulo o 0 no convierte.
- En partidas se convierten `PREC`, `TOTIMP4` y `TOT_PARTIDA`. `DESCU` es porcentaje y no se convierte.
- Sin `NUM_MONED` se asume la moneda principal (`ISNULL(NUM_MONED, 1)`). La clave de moneda sale de `MONED` (`CVE_MONED`, o `DESCR` si está vacía).
- Las consultas de SAE van en `SaeTablas.Nombre(empresa, tabla)` (valida BD y sufijo). Nunca concatenar nombres a mano.

## Matriz de aprobación (proyecto nuevo)

- Tablas `WIS_APPROVAL_MATRIX` (reglas por empresa, moneda `NumMoneda`, rango `MontoDesde`/`MontoHasta` sin tope si es null, correos) y `WIS_APPROVAL_REQUEST` (una fila por orden: `Enviada`, `Intentos`, `Error`; índice único `EmpresaId`+`IdOrder`).
- Solo el administrador la administra en `/matriz-aprobacion` (`Components/Pages/MatrizAprobacion.razor`, `Services/MatrizAprobacionService.cs`). Baja lógica con `Estado`.
- Coincidencia: misma moneda y total dentro del rango, extremos incluidos. Se envía a la unión de los correos que coinciden (sin duplicados). Sin coincidencia, va a `MailTo`. Lógica pura en `MatrizAprobacionService.DestinatariosPara`, con pruebas en `MatrizAprobacionTests`.
- La solicitud se reclama (fila creada) antes de enviar. Tras 3 fallos la orden queda con su error y no se reintenta. No se envía en modo solo lectura ni sin SMTP válido.
- Las órdenes que ya estaban pendientes al migrar (`AgregarMatrizAprobacion`) se marcan como notificadas: no sale una ráfaga de correos.
- Plantilla de la solicitud: clave `MailBodySolicitud` en Configuración → Correo. Si no existe, se usa `CorreoOrdenService.PlantillaSolicitud`. Sin `Reply-To`; el remitente visible es "Sistema de órdenes".
- Un solo aprobador por orden: `WIS_ORDER_LOCK` (índice único `EmpresaId`+`IdOrder`). Al abrir el PopUp se reserva (`OrdenesService.ReservarAsync`, TTL 5 min, latido cada minuto desde `OrdenModal`); otro aprobador ve "En revisión por X" en solo lectura. `ProcesarAsync` exige la reserva vigente del usuario y la borra al terminar; al cerrar el modal se libera.

## Correo de autorización (proyecto nuevo)

- Claves en `WIS_CONFIGURATION`, editadas en Configuración → Correo (no en la tabla genérica): `MailHost`, `MailPort` (465 SSL, otro STARTTLS), `MailUser` (cuenta SMTP que autentica), `MailPassword` (contraseña de aplicación, nunca sale a la UI), `MailTo` (destinatario), `MailToCC` (copias separadas por coma o punto y coma), `MailBody` (plantilla HTML con etiquetas). `MailSubject` queda oculta y sin uso.
- Remitente: Gmail/Outlook reescriben el *De* a la cuenta SMTP, así que el correo sale como `Nombre del usuario <MailUser>` y el Reply-To es el correo del usuario que autorizó o rechazó.
- Cuenta única: todos los correos (solicitudes y resultados) salen de la cuenta general. No hay correo por usuario: SAE no guarda qué usuario capturó la orden, y la solicitud la envía el proceso de fondo. Por eso `WIS_USER` ya no tiene check de envío.
- `Services/CorreoOrdenService.cs` envía con MailKit. Nunca lanza: un fallo no revierte la orden; el motivo se muestra en pantalla.
- Etiquetas visibles (`CorreoOrdenService.Marcadores`): `{Número de Orden de Compra}`, `{Empresa}` (empresa dueña de la orden, no la de la sesión), `{Estado de la Orden}` (Aprobada, Rechazada o Pendiente), `{Usuario que Procesó}`, `{Observación}`, `{Proveedor}`, `{Moneda}` y `{Total de la Orden}` (en la moneda del documento), `{Fecha de la Orden}`, `{Fecha de Resolución}`. El nombre visible es el de negocio; el campo de origen va en el comentario de `DatosCorreo`.
- La plantilla admite HTML libre. Se sanea con `HtmlSanitizer` (lista blanca de etiquetas y atributos; sin scripts, formularios ni iframes). Las imágenes van por URL pública (`<img src="https://…">`). Los valores se codifican antes de insertarse. La vista previa es un `iframe sandbox`.
- Las plantillas de texto plano heredadas siguen funcionando; la migración `RenombrarEtiquetasCorreo` convierte las etiquetas antiguas. `AgregarEtiquetaMoneda` agrega `{Moneda}` a la plantilla de resultado guardada.

## Módulos de administración (proyecto nuevo)

- Los servicios de `Services/` inyectan `IDbContextFactory<AppDbContext>` y abren un contexto por operación (`await using var db = await dbFactory.CreateDbContextAsync();`), nunca `AppDbContext` directo: Blazor carga componentes en paralelo y EF no admite dos operaciones a la vez sobre el mismo contexto. `Login.razor` es la excepción (SSR, una consulta).

- Empresas, Roles, Usuarios y Configuración: solo alta y edición, con **soft delete** (`Estado = false`). No hay `Remove`/`DELETE`; la única eliminación es el reemplazo de filas de `ROL_EMPRESA` al guardar un rol (tabla de relación sin estado). La columna `Estado` en `WIS_USER` y `WIS_CONFIGURATION` la agrega la migración `AgregarEstadoUsuarioYConfiguracion`.
- Cada servicio valida permisos (`EsAdministrador()`), longitudes y unicidad en servidor; la UI solo ayuda.
- Salvaguardas: no renombrar `Admin` ni `Aprobador`; no desactivar roles con usuarios activos; no quitar el último administrador activo; un usuario no puede desactivarse a sí mismo; las claves base del correo no se desactivan; `MailPassword` nunca sale a la UI.
- Los servicios en `Services/` que terminen en `Service` se registran solos (`Program.cs`).
- Estado de pruebas: ver `CHECKLIST-MODULOS.md`. Sin índice único en `WIS_USER.NICK_NAME`, `WIS_CONFIGURATION.KEY` ni `EMPRESA(DB_SAE, SUFIJO)`: la unicidad es solo de aplicación.
- Acciones de tabla y modales: usar `Components/Shared/IconButton.razor` (ícono con `aria-label` y tooltip). Colores semánticos en `app.css`: verde agregar/autorizar, rojo inactivar/rechazar, amarillo reactivar, azul editar/ver/guardar. Autorizar y Rechazar llevan texto (`MostrarTexto`).
