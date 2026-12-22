# SAE Order Authorizations

Aplicación web interna para **autorizar o rechazar órdenes de compra** de Aspel SAE. Reemplaza a la app WPF legacy (`ORD_SAE/`, referencia funcional, no se modifica).

- **Versión actual:** 1.1.0 (ver [CHANGELOG.md](CHANGELOG.md))
- **Instalación en producción:** ver [Manual de instalación](#manual-de-instalación-en-producción)
- **Descargar release:** sección *Releases* de GitHub (archivo `sae-order-authorizations-X.Y.Z.zip`)

---

## Índice

1. [Stack y lenguajes](#stack-y-lenguajes)
2. [Arquitectura](#arquitectura)
3. [Desarrollo local](#desarrollo-local)
4. [Colaboración y flujo de ramas](#colaboración-y-flujo-de-ramas)
5. [Releases](#releases)
6. [Manual de instalación en producción](#manual-de-instalación-en-producción)
7. [Licencia: datos, emisión y configuración](#licencia-datos-emisión-y-configuración)
8. [Actualizar y revertir](#actualizar-y-revertir)
9. [Solución de problemas](#solución-de-problemas)
10. [Limitaciones conocidas](#limitaciones-conocidas)

---

## Stack y lenguajes

| Capa | Tecnología |
|---|---|
| Lenguaje de servidor | C# sobre **.NET 10** (`net10.0`) |
| UI | **Blazor Web App** con render interactivo en servidor (Blazor Server), Razor (`.razor`) |
| Estilos | CSS propio con tokens (`wwwroot/app.css`, `brand-tokens.css`), sin Bootstrap |
| Scripts de cliente | JavaScript mínimo sin frameworks (`wwwroot/app.js`: menú móvil, foco en modales, visibilidad de contraseña) |
| Acceso a datos | **EF Core 10** + **SQL Server**. Migraciones en `Migrations/` |
| SQL de apoyo | T-SQL en `Scripts/` (solo datos de prueba de desarrollo) |
| Correo | **MailKit** (SMTP) |
| Sanitización | **HtmlSanitizer** (plantillas de correo con HTML libre) |
| Pruebas | **xUnit** (`SAEOrderAuthorizations.Tests`) |
| Licencias | ECDSA P-256 (firma) + AES-256-GCM (cifrado), solo `System.Security.Cryptography` |

Dependencias NuGet: `Microsoft.EntityFrameworkCore.SqlServer`, `Microsoft.EntityFrameworkCore.Design`, `MailKit`, `HtmlSanitizer`.

---

## Arquitectura

### Vista general

```
 Navegador (Blazor Server, WebSocket)
        │  HTTPS
        ▼
 ┌──────────────────────────────────────────────┐
 │ SAEOrderAuthorizations.Web (Kestrel / IIS)   │
 │                                              │
 │  Components/ (páginas y componentes Blazor)  │
 │  Services/   (lógica de negocio, *Service)   │
 │  Data/       (AppDbContext + entidades)      │
 │  OrdenesMonitor (BackgroundService)          │
 └───────┬──────────────────────┬───────────────┘
         │ EF Core              │ SqlQueryRaw (parametrizado)
         ▼                      ▼
 ┌───────────────────┐   ┌──────────────────────────┐
 │ ORDENES_COMPRA    │   │ BD Aspel SAE por empresa │
 │ (BD propia)       │   │ (p. ej. SAE80Empre01)    │
 │ usuarios, roles,  │   │ COMPO{sufijo}, órdenes   │
 │ matriz, bitácora, │   │ (solo lectura + BLOQ /   │
 │ licencia, marca   │   │  STATUS al autorizar)    │
 └───────────────────┘   └──────────────────────────┘
         │
         └── SMTP (MailKit): solicitudes y resultados de autorización
```

### Carpetas

| Ruta | Contenido |
|---|---|
| `SAEOrderAuthorizations.Web/Components/Pages/` | Páginas: Login, Home, Órdenes, Matriz de aprobación, Empresas, Usuarios, Roles, Configuración, Licencia |
| `SAEOrderAuthorizations.Web/Components/Orders/` | `OrdenModal`: detalle de orden con pestañas Partidas e Historial |
| `SAEOrderAuthorizations.Web/Components/Shared/` | Componentes reutilizables (`PaginaEncabezado`, `EstadoBadge`, `IconButton`, `WisModal`, …) |
| `SAEOrderAuthorizations.Web/Services/` | Lógica de negocio. Todo `*Service` se registra solo en `Program.cs` |
| `SAEOrderAuthorizations.Web/Data/` | `AppDbContext` y entidades |
| `SAEOrderAuthorizations.Web/Migrations/` | Migraciones EF (idempotentes, ver [Desarrollo local](#desarrollo-local)) |
| `SAEOrderAuthorizations.Web/Scripts/` | SQL **solo para desarrollo**: órdenes de prueba, usuarios de prueba, plantilla de correo |
| `SAEOrderAuthorizations.Web/wwwroot/` | Estáticos y marca (`brand/`) |
| `SAEOrderAuthorizations.Tests/` | Pruebas unitarias (licencia, matriz de aprobación, moneda) |
| `ORD_SAE/`, `OrdenesSAE/` | Legacy WPF. Solo referencia; no compila en Linux |

### Puntos clave del diseño

- **Multiempresa.** Una BD propia `ORDENES_COMPRA` y una BD de Aspel SAE por empresa (`EMPRESA.DB_SAE`, sufijo `EMPRESA.SUFIJO`). Los nombres de tabla se arman solo con `SaeTablas.Nombre(...)`, que valida BD y sufijo con expresión regular. Nunca se concatena SQL a mano.
- **Autenticación.** Cookie. Todo requiere sesión salvo `[AllowAnonymous]`. Las páginas de administración exigen la política `Administrador` (claim `EsAdministrador`). El rol `Aprobador` es el único que autoriza o rechaza, y el servidor lo valida en `OrdenesService.ProcesarAsync`.
- **Usuario o rol desactivados.** Se comprueban en cada petición (`OnValidatePrincipal`) y cada minuto por circuito (`RevalidacionSesionProvider`).
- **Autorización de una orden.** Transacción única: `WIS_Orders.Status` (`P` → `O`/`R`, con filtro `Status='P'` contra doble proceso), `COMPO{sufijo}.BLOQ='N'` (y `STATUS='C'` al rechazar) y entrada en `WIS_WorkLog`. El rechazo exige comentario de hasta 150 caracteres.
- **Un solo aprobador por orden.** `WIS_ORDER_LOCK` con TTL de 5 minutos y latido cada minuto desde el modal.
- **Refresco automático.** `OrdenesMonitor` (singleton `BackgroundService`) avisa cada `OrdenesRefreshSegundos` (clave en `WIS_CONFIGURATION`, 30 s por defecto, mínimo 5). Después procesa las solicitudes de aprobación pendientes.
- **Matriz de aprobación.** Reglas por empresa, moneda y rango de monto. Cada orden pendiente genera una solicitud por correo a los aprobadores que coinciden, o al correo general si ninguno coincide. Tras 3 fallos la solicitud queda con error y no se reintenta.
- **Multimoneda.** SAE guarda montos en la moneda principal de la empresa. El monto en moneda del documento es `CAN_TOT / TIPCAMB`.
- **Licencia.** Ver [Licencia](#licencia-datos-emisión-y-configuración). La app solo verifica; nunca emite licencias.
- **Marca.** Logo, favicon y nombre de empresa configurables por el administrador (`WIS_BRANDING`). Sin SVG por seguridad.

### Modelo de datos (resumen)

| Tabla | Uso |
|---|---|
| `EMPRESA`, `ROL`, `ROL_EMPRESA`, `WIS_USER` | Empresas, roles, usuarios y su acceso |
| `WIS_Orders`, `WIS_WorkLog` | Estado de autorización y bitácora |
| `WIS_CONFIGURATION` | Parámetros clave/valor (correo, refresco, etc.) |
| `WIS_APPROVAL_MATRIX`, `WIS_APPROVAL_REQUEST`, `WIS_ORDER_LOCK` | Matriz, solicitudes de correo y reservas |
| `WIS_BRANDING` | Archivos de marca |
| `WIS_LICENCIA`, `WIS_LICENCIA_INSTALACION` | Licencias cargadas e identificador de instalación |
| `WIS_USER_EMPRESA` | Empresas a las que tiene acceso cada usuario |

Las bajas son lógicas (`Estado = false`). La app no borra filas de administración.

---

## Desarrollo local

### Requisitos

- SDK de **.NET 10** (`dotnet --version` debe mostrar `10.x`)
- **SQL Server** accesible (local o en red) con un login SQL que pueda crear la BD `ORDENES_COMPRA`
- `dotnet-ef`: `dotnet tool install --global dotnet-ef`
- Git y, para flujo con issues, GitHub CLI (`gh`)
- Opcional: una BD de Aspel SAE de prueba con el sufijo `01`

### Pasos

1. Clonar:
   ```bash
   git clone git@github.com:wmedinasam/sae-order-authorizations.git
   cd sae-order-authorizations
   ```
2. Configurar la cadena de conexión con User Secrets (la contraseña **nunca** va en `appsettings.json`):
   ```bash
   dotnet user-secrets set "ConnectionStrings:Default" "Server=localhost;Database=ORDENES_COMPRA;User Id=aspel;Password=TU_CLAVE;TrustServerCertificate=True;" --project SAEOrderAuthorizations.Web
   ```
3. Compilar y probar:
   ```bash
   dotnet build SAEOrderAuthorizations.Web.slnx
   dotnet test SAEOrderAuthorizations.Web.slnx
   ```
4. Ejecutar:
   ```bash
   dotnet run --project SAEOrderAuthorizations.Web
   ```
   Al arrancar, la app crea `ORDENES_COMPRA` si no existe y aplica solo las migraciones pendientes. Nunca recrea la BD.
5. Abrir `http://localhost:5166` (o la URL que muestre la consola) e iniciar sesión.

### Datos de prueba (solo desarrollo)

| Script | Qué crea |
|---|---|
| `Scripts/dev-usuarios-prueba.sql` | Usuarios `operador` (solo consulta) y `aprobador` (autoriza). Contraseña `123` en claro, **solo dev** |
| `Scripts/dev-ordenes-prueba.sql` | Órdenes de prueba en la BD SAE de desarrollo |
| `Scripts/dev-plantilla-correo.sql` | Plantilla de correo de ejemplo |

El administrador `admin` (contraseña `123`) lo siembra una migración. Los scripts de `Scripts/` se ejecutan a mano y nunca en producción.

### Migraciones

```bash
dotnet ef migrations add NombreCambio --project SAEOrderAuthorizations.Web
dotnet ef database update --project SAEOrderAuthorizations.Web
```

Reglas obligatorias (ver también `CLAUDE.md`):

- **Aditivas y con guardas.** Cada `CREATE` lleva guarda (`OBJECT_ID`, `sys.indexes`, `COL_LENGTH`) para correr sobre BD inexistente, vacía o legacy ya poblada.
- **Semillas idempotentes.** Se buscan por clave natural (`NICK_NAME`, `Nombre`, `KEY`), nunca por Id fijo. El modelo EF no tiene `HasData`.
- **Sin DDL destructivo.** La única excepción aprobada es `QuitarSendMailUsuario`, con guardas en `Up` y `Down`.

---

## Colaboración y flujo de ramas

1. **Un issue por cambio.** Cada cambio nace de un issue de GitHub.
2. **Rama enlazada al issue** desde `main`:
   ```bash
   gh issue develop <numero> --base main
   ```
3. **Commits pequeños** con formato `tipo(ámbito): descripción`, por ejemplo `feat(licencia): ...`, `fix(ordenes): ...`, `docs(readme): ...`.
4. **Pull request a `main`.** Debe pasar el workflow `ci` (build, tests y versión nueva, ver [Releases](#releases)).
5. **Integración** por PR. Al integrar, la rama se borra en local y en GitHub.
6. **No se hace commit sin pedirlo**, y la rama principal es `main`.

### Antes de abrir el PR

- [ ] `dotnet build SAEOrderAuthorizations.Web.slnx` sin errores
- [ ] `dotnet test SAEOrderAuthorizations.Web.slnx` en verde
- [ ] `<Version>` del `.csproj` subido (SemVer)
- [ ] Sección nueva en `CHANGELOG.md` con `## [X.Y.Z]`
- [ ] Migraciones con guardas e idempotentes
- [ ] Sin SQL concatenado: EF o consultas parametrizadas
- [ ] Sin secretos en el código ni en `appsettings.json`
- [ ] Fechas en pantalla con `Services/FormatoFecha`

### Reglas de código

- No modificar `ORD_SAE/` ni `OrdenesSAE/`.
- Usar `IDbContextFactory<AppDbContext>` en servicios y abrir un contexto por operación.
- Validar permisos, longitudes y unicidad en el servidor. La UI solo ayuda.
- Colores semánticos en `app.css`; no hardcodear colores.

---

## Releases

Cada vez que un PR se integra a `main`, el repositorio produce una versión descargable:

1. **`ci.yml`** (en el PR): compila, prueba y exige que `<Version>` sea mayor que la de `main` y que `CHANGELOG.md` tenga la sección de esa versión. Si no se cumple, el PR no pasa.
2. **`release.yml`** (al integrar en `main`):
   - Lee la versión y crea el tag `vX.Y.Z` (si ya existe, falla con un mensaje claro).
   - Ejecuta las pruebas y publica la aplicación.
   - Genera `sae-order-authorizations-X.Y.Z.zip` y su `.sha256`, con `LEEME.md` (este README) dentro.
   - Crea el **Release** en GitHub con las notas de esa versión tomadas del `CHANGELOG.md`.

El paquete **no contiene secretos**. Las claves de licencia se entregan aparte (ver [Licencia](#licencia-datos-emisión-y-configuración)).

Para descargar: GitHub → **Releases** → última versión → `sae-order-authorizations-X.Y.Z.zip`. Verificar la integridad con `sha256sum -c sae-order-authorizations-X.Y.Z.zip.sha256` (Linux) o `Get-FileHash` (Windows).

> **Protección de rama (dueño del repo):** en GitHub → Settings → Branches, proteger `main` exigiendo PR y el check `ci`. Sin esto, un push directo a `main` no pasa por la validación de versión (el workflow de release sí falla si la versión no subió).

---

## Manual de instalación en producción

Este manual es para quien instala la aplicación **sin acceso al repositorio**. Solo necesita el paquete ZIP, la clave de licencia y los datos de la base de datos.

### 1. Qué recibe el instalador

| Elemento | Origen | Va en |
|---|---|---|
| `sae-order-authorizations-X.Y.Z.zip` | Release de GitHub o entrega del proveedor | Carpeta de la aplicación |
| `sae-order-authorizations-X.Y.Z.zip.sha256` | Mismo release | Verificación de integridad |
| Clave de licencia `Licencia:AppSecret` | Proveedor, canal seguro (no por correo abierto) | Variable de entorno del servicio |
| Archivo de licencia `.lic` | Proveedor, emitido para el identificador de esta instalación | Se sube en la app, página **Licencia** |
| Datos de la BD y del correo | Cliente | Ver sección 2 |

La clave pública de licencia (`Licencia:ClavePublica`) va en `appsettings.Production.json` (sección 5.4). No es secreta, pero sí debe coincidir con la del proveedor.

### 2. Requisitos mínimos del servidor

**Hardware (recomendado para hasta 5 empresas y 25 usuarios activos):**

| Recurso | Mínimo | Recomendado |
|---|---|---|
| CPU | 2 núcleos x64 | 4 núcleos |
| RAM | 4 GB | 8 GB |
| Disco libre | 5 GB (app + logs del sistema) | 20 GB (más el crecimiento de `ORDENES_COMPRA`) |

*Estas cifras son una recomendación razonable, no una medición.*

**Sistema operativo (una de las dos opciones):**

- **Windows:** Windows Server 2016 o superior (o Windows 10/11 Pro para pruebas), con **IIS** habilitado y WebSockets activos.
- **Linux:** distribución x64 con **systemd**: Ubuntu 22.04 LTS o superior, Debian 12 o superior, RHEL 9 o superior.

**Software:**

- **ASP.NET Core Runtime 10.0** (no hace falta el SDK):
  - Windows: *ASP.NET Core 10.0 Runtime Hosting Bundle* (incluye el módulo de IIS).
  - Linux: paquete `aspnetcore-runtime-10.0` del feed de Microsoft.
- **SQL Server 2016 o superior** accesible desde el servidor (en la misma máquina o en la red).
- **Certificado TLS** para el dominio o nombre que usarán los usuarios (archivo `.pfx` con clave privada en Linux; certificado instalado en IIS en Windows). Sin HTTPS, el login no funciona con cookies seguras.

**Red y puertos:**

| Dirección | Puerto | Para qué |
|---|---|---|
| Entrada | 443/TCP | Usuarios → aplicación (HTTPS) |
| Salida | 1433/TCP | Servidor → SQL Server (o el puerto que use la instancia) |
| Salida | 465/TCP o 587/TCP | Servidor → SMTP (correo de autorización) |
| Salida | 443/TCP | Opcional, para validar fecha y hora (NTP) |

**Hora del equipo:** sincronizada con NTP. La licencia detecta retrocesos de reloj de más de un día y bloquea la escritura.

### 3. Requisitos previos de la base de datos

El login SQL de la aplicación necesita:

1. **Crear la BD (solo la primera vez):** `dbcreator` a nivel servidor, o que la BD `ORDENES_COMPRA` ya exista vacía.
2. **`db_owner` sobre `ORDENES_COMPRA`**, porque la app aplica migraciones al arrancar.
3. **Sobre cada BD de Aspel SAE de las empresas:** `SELECT` en las tablas de órdenes y `UPDATE` sobre `COMPO{sufijo}` (columnas `BLOQ` y `STATUS`).

Antes de instalar o actualizar, respalda la BD:

```sql
BACKUP DATABASE ORDENES_COMPRA TO DISK = 'C:\Respaldos\ORDENES_COMPRA_AAAAMMDD.bak' WITH INIT;
```

**Nunca recrear `ORDENES_COMPRA` a mano.** La app no la borra, pero un DROP manual perdería usuarios, matriz y bitácora.

### 4. Datos que debes tener antes de empezar

| Dato | Ejemplo |
|---|---|
| Servidor y instancia SQL | `SQLSRV01\SAE` o `10.0.0.5,1433` |
| Usuario y contraseña SQL | `aspel_ordenes` / `********` |
| Nombre de cada BD SAE y sufijo | `SAE80Empre01`, sufijo `01` |
| Servidor SMTP | `smtp.empresa.com`, puerto `465` (SSL) o `587` (STARTTLS) |
| Cuenta SMTP y contraseña de aplicación | `ordenes@empresa.com` / `********` |
| Correo de destino general (`MailTo`) y copias (`MailToCC`) | `compras@empresa.com` |
| Dominio o nombre del sitio | `ordenes.empresa.com` |
| Clave de licencia `AppSecret` | Entregada por el proveedor |
| Clave pública de licencia `ClavePublica` | Entregada por el proveedor (PEM) |

### 5. Instalación en Windows (IIS)

**5.1 Instalar el runtime**

1. Descarga *ASP.NET Core 10.0 Runtime Hosting Bundle* (Windows Server Hosting) desde dotnet.microsoft.com.
2. Ejecuta el instalador y reinicia el servidor, o ejecuta `iisreset` como administrador.

**5.2 Copiar la aplicación**

1. Crea la carpeta `C:\SAEOrderAuthorizations\`.
2. Descomprime el ZIP. Trae una carpeta `sae-order-authorizations-X.Y.Z`: copia **su contenido** (no la carpeta) dentro de `C:\SAEOrderAuthorizations\`. Al terminar deben verse `SAEOrderAuthorizations.Web.dll` y `web.config` en la raíz.

**5.3 Permisos de la carpeta**

1. Clic derecho en `C:\SAEOrderAuthorizations\` → Propiedades → Seguridad → Editar.
2. Agrega la identidad `IIS AppPool\SAEOrderAuthorizations` y dale **Modificar**.
3. Haz lo mismo con `IIS_IUSRS` (solo lectura para la carpeta de la app).

**5.4 Crear `appsettings.Production.json`**

Crea el archivo en `C:\SAEOrderAuthorizations\appsettings.Production.json`. Reemplaza la clave pública con la del proveedor (en una sola línea, con `\n` entre líneas del PEM):

```json
{
  "Licencia": {
    "ClavePublica": "-----BEGIN PUBLIC KEY-----\nMFkw...\n-----END PUBLIC KEY-----"
  }
}
```

La cadena de conexión no va aquí: va en el paso 5.6.

**5.5 Crear el sitio en IIS**

1. IIS Manager → **Application Pools** → Add Application Pool:
   - Nombre: `SAEOrderAuthorizations`
   - .NET CLR version: **No Managed Code**
   - Start mode: **AlwaysRunning** (necesario para el refresco automático de órdenes)
2. IIS Manager → **Sites** → Add Website:
   - Nombre: `SAEOrderAuthorizations`
   - Physical path: `C:\SAEOrderAuthorizations`
   - Application pool: `SAEOrderAuthorizations`
   - Binding: `https`, puerto `443`, host `ordenes.empresa.com`, certificado TLS seleccionado
3. Si tu sitio es HTTP, no lo publiques: la app redirige a HTTPS y el login no funcionaría.

**5.6 Variables de entorno (secretos)**

Edita `C:\SAEOrderAuthorizations\web.config` y agrega dentro de `<aspNetCore>`:

```xml
<aspNetCore processPath="dotnet" arguments=".\SAEOrderAuthorizations.Web.dll" stdoutLogEnabled="false" hostingModel="inprocess">
  <environmentVariables>
    <environmentVariable name="ASPNETCORE_ENVIRONMENT" value="Production" />
    <environmentVariable name="ConnectionStrings__Default" value="Server=SQLSRV01\SAE;Database=ORDENES_COMPRA;User Id=aspel_ordenes;Password=TU_CLAVE;TrustServerCertificate=True;" />
    <environmentVariable name="Licencia__AppSecret" value="BASE64_DE_32_BYTES" />
  </environmentVariables>
</aspNetCore>
```

Después de editarlo, restringe el acceso al archivo: solo Administradores y la identidad del App Pool deben poder leerlo. **Al actualizar la app, conserva este `web.config`** (ver sección 8).

**5.7 Reiniciar y probar**

1. En el sitio, clic en **Restart**, o ejecuta `iisreset`.
2. Abre `https://ordenes.empresa.com`. Debe aparecer el login.
3. Si aparece error 500.30 o 500.19, revisa el visor de eventos de Windows y la sección de [Solución de problemas](#solución-de-problemas).

**5.8 Abrir el puerto**

Abre 443/TCP en el firewall de Windows (Firewall → Reglas de entrada → Nueva regla → Puerto → 443).

### 6. Instalación en Linux (systemd + Kestrel con HTTPS)

Esta opción no usa nginx: Kestrel sirve HTTPS directamente. Con nginx como proxy de TLS, la app entraría en bucle de redirección, porque no procesa las cabeceras de reenvío (ver [Limitaciones](#limitaciones-conocidas)).

**6.1 Instalar el runtime (Ubuntu/Debian)**

```bash
# Requiere el feed de paquetes de Microsoft configurado
sudo apt update
sudo apt install -y aspnetcore-runtime-10.0 unzip
dotnet --list-runtimes   # debe mostrar Microsoft.AspNetCore.App 10.x
```

**6.2 Crear el usuario de servicio**

```bash
sudo useradd --system --create-home --home-dir /var/lib/sae-order-auth --shell /usr/sbin/nologin sae
```

El directorio personal se usa para las claves de protección de datos de ASP.NET (cookies de sesión). Sin él, cada reinicio cierra las sesiones.

**6.3 Copiar la aplicación**

```bash
sudo unzip -o sae-order-authorizations-X.Y.Z.zip -d /opt
sudo mv /opt/sae-order-authorizations-X.Y.Z /opt/sae-order-auth
sudo chown -R root:root /opt/sae-order-auth
sudo chmod -R a+rX /opt/sae-order-auth
```

Reemplaza `X.Y.Z` por la versión descargada. No uses `unzip -j`: aplana las subcarpetas (`wwwroot/`, etc.) y la app no arranca.

**6.4 Certificado TLS**

Coloca el archivo `.pfx` (con clave privada) en `/etc/sae-order-auth/cert.pfx`:

```bash
sudo mkdir -p /etc/sae-order-auth
sudo cp cert.pfx /etc/sae-order-auth/cert.pfx
sudo chown root:sae /etc/sae-order-auth/cert.pfx
sudo chmod 640 /etc/sae-order-auth/cert.pfx
```

**6.5 Archivo de configuración y secretos**

Crea `/etc/sae-order-auth/sae.env`. Sin comillas y una variable por línea:

```bash
sudo tee /etc/sae-order-auth/sae.env > /dev/null <<'EOF'
ASPNETCORE_ENVIRONMENT=Production
ASPNETCORE_URLS=https://0.0.0.0:443
Kestrel__Certificates__Default__Path=/etc/sae-order-auth/cert.pfx
Kestrel__Certificates__Default__Password=CLAVE_DEL_PFX
ConnectionStrings__Default=Server=SQLSRV01\SAE;Database=ORDENES_COMPRA;User Id=aspel_ordenes;Password=TU_CLAVE;TrustServerCertificate=True;
Licencia__AppSecret=BASE64_DE_32_BYTES
EOF
sudo chown root:sae /etc/sae-order-auth/sae.env
sudo chmod 640 /etc/sae-order-auth/sae.env
```

Crea también `/opt/sae-order-auth/appsettings.Production.json` con la clave pública (sección 5.4, mismo contenido):

```bash
sudo tee /opt/sae-order-auth/appsettings.Production.json > /dev/null <<'EOF'
{
  "Licencia": {
    "ClavePublica": "-----BEGIN PUBLIC KEY-----\nMFkw...\n-----END PUBLIC KEY-----"
  }
}
EOF
```

Sustituye `MFkw...` por la clave real del proveedor.

**6.6 Servicio systemd**

Crea `/etc/systemd/system/sae-order-auth.service`:

```ini
[Unit]
Description=SAE Order Authorizations
After=network-online.target
Wants=network-online.target

[Service]
WorkingDirectory=/opt/sae-order-auth
ExecStart=/usr/bin/dotnet /opt/sae-order-auth/SAEOrderAuthorizations.Web.dll
EnvironmentFile=/etc/sae-order-auth/sae.env
User=sae
Group=sae
AmbientCapabilities=CAP_NET_BIND_SERVICE
Restart=always
RestartSec=5

[Install]
WantedBy=multi-user.target
```

Activa y arranca:

```bash
sudo systemctl daemon-reload
sudo systemctl enable --now sae-order-auth
sudo systemctl status sae-order-auth
```

Si `dotnet` está en otra ruta, cámbiala en `ExecStart` (consulta con `which dotnet`).

**6.7 Firewall**

```bash
sudo ufw allow 443/tcp        # Ubuntu/Debian con UFW
# RHEL: sudo firewall-cmd --permanent --add-service=https && sudo firewall-cmd --reload
```

**6.8 Revisar el arranque**

```bash
journalctl -u sae-order-auth -n 100 --no-pager
curl -kI https://127.0.0.1
```

Debe aparecer `Now listening on: https://0.0.0.0:443` y la respuesta `HTTP/2 302` o `200` a `/login`.

### 7. Primer arranque y verificación

1. Abre la URL y entra con el usuario `admin`. La contraseña inicial es `123`: **cámbiala de inmediato** (Usuarios → editar `admin`).
2. Configura el correo en **Configuración → Correo** (host, puerto, cuenta, contraseña de aplicación, destinatarios).
3. Crea las empresas en **Empresas** (base de datos SAE y sufijo) y asigna roles en **Roles**.
4. Crea los usuarios en **Usuarios**. Asigna a un usuario el rol **Aprobador** para que pueda autorizar.
5. Configura la **matriz de aprobación** si aplica (**Matriz de aprobación**).
6. Ve a **Licencia**: anota el *Identificador de instalación* y sigue la sección [Licencia](#licencia-datos-emisión-y-configuración).

### 8. Actualizar y revertir

**Actualizar (Windows o Linux):**

1. Respalda `ORDENES_COMPRA` (sección 3).
2. Detén la aplicación:
   - Windows: IIS → sitio → **Stop**.
   - Linux: `sudo systemctl stop sae-order-auth`.
3. Respalda la carpeta actual (copia de `C:\SAEOrderAuthorizations` o `/opt/sae-order-auth`).
4. Reemplaza los archivos del paquete nuevo, **conservando**:
   - Windows: `web.config` y `appsettings.Production.json`.
   - Linux: `/etc/sae-order-auth/sae.env` (no está en el ZIP) y `/opt/sae-order-auth/appsettings.Production.json`.
5. Inicia la aplicación:
   - Windows: IIS → **Start**.
   - Linux: `sudo systemctl start sae-order-auth`.
6. Entra con un usuario de prueba y verifica la versión en la barra lateral.

Las migraciones pendientes se aplican solas al arrancar. No hace falta ejecutar nada a mano.

**Revertir:**

1. Detén la aplicación.
2. Restaura la carpeta respaldada en el paso 3.
3. Si la versión nueva aplicó migraciones, restaura la BD desde el respaldo del paso 1 (las migraciones no se revierten solas):
   ```sql
   RESTORE DATABASE ORDENES_COMPRA FROM DISK = 'C:\Respaldos\ORDENES_COMPRA_AAAAMMDD.bak' WITH REPLACE;
   ```
   Este comando sobrescribe la BD. Confírmalo antes de ejecutarlo.
4. Inicia la versión anterior.

### 9. Licencia: datos, emisión y configuración

La app funciona con un archivo de licencia firmado (`.lic`) por el proveedor para **cada instalación**. El proveedor usa una herramienta privada (`wis-license`) que no forma parte de este repositorio.

#### 9.1 Qué enviar al proveedor

Desde **Licencia** en la app, copia el *Identificador de instalación* (un GUID, p. ej. `3f2a…`). Envía al proveedor:

| Dato | Ejemplo | Notas |
|---|---|---|
| Identificador de instalación | `3f2a9c…` | Obligatorio. Un `.lic` solo funciona en esta instalación |
| Razón social del cliente | `Industrias Ejemplo, S.A.` | Hasta 100 caracteres |
| Plan | `mensual`, `anual` o `lifetime` | |
| Edición | `basica`, `pro` o `enterprise` | Hasta 20 caracteres |
| Máximo de empresas activas | `5` | Mínimo 1 |
| Máximo de usuarios activos | `25` | Mínimo 1 |
| Fecha de inicio | `2027-01-01` | Desde cuándo es válida la licencia |
| Fecha de fin | `2027-12-31` | Obligatoria en mensual y anual. Vacía en lifetime |
| Días de gracia | `7` | Por defecto 7. En lifetime es 0 |
| Versión mayor cubierta | `1` | Obligatoria en lifetime (la app actual es la 1.x). Opcional en mensual y anual |

**Reglas que el proveedor aplica:**

- `lifetime` no tiene fecha de fin y no tiene días de gracia.
- `mensual` y `anual` necesitan fecha de fin posterior a la de inicio.
- Una renovación conserva el mismo identificador de licencia y sube el número de serie. La app no acepta una licencia con serie igual o menor a la instalada, ni una emitida antes que la instalada.

#### 9.2 Configurar la verificación (una sola vez por instalación)

La app necesita dos valores de configuración:

| Variable | Qué es | Dónde va |
|---|---|---|
| `Licencia__ClavePublica` (PEM) | Clave pública del proveedor. No es secreta | `appsettings.Production.json` (sección 5.4 / 6.5) |
| `Licencia__AppSecret` (Base64, 32 bytes) | Secreto de descifrado. **Es secreto** | Variable de entorno (`web.config` en Windows, `sae.env` en Linux) |

Pasos:

1. Verifica que `appsettings.Production.json` tenga la clave pública del proveedor.
2. Verifica que la variable `Licencia__AppSecret` esté definida en el `web.config` o en `sae.env`.
3. Reinicia la aplicación (sección 8).
4. Entra como administrador a **Licencia** y sube el archivo `.lic`:
   - Si el archivo no corresponde a esta instalación, la app muestra: *"La licencia no corresponde a esta instalación."*
   - Si el archivo es válido, la app muestra *"Licencia cargada."* y el estado en pantalla.

Si el `AppSecret` o la clave pública no coinciden con los del proveedor, cualquier licencia se rechaza.

#### 9.3 Estados y qué significan

| Estado | Significado | ¿Se puede escribir? |
|---|---|---|
| Sin licencia | No se ha cargado ningún `.lic` | No (solo lectura) |
| Inválida | El archivo está alterado, no corresponde a esta instalación o la configuración falta | No |
| Vigente | Dentro del plazo | Sí |
| En gracia | Venció, pero dentro de los días de gracia | Sí. Aviso de días restantes |
| Vencida | Pasó la gracia | No (solo lectura) |
| Versión no cubierta | La app es una versión mayor superior a la que cubre la licencia | No |
| Reloj alterado | La fecha del equipo es anterior a la última verificación | No. Corregir la hora y reiniciar |

**En modo solo lectura nunca se borran datos.** Los usuarios siguen consultando órdenes y los datos siguen en la BD. Solo se bloquean las acciones de escritura (autorizar, rechazar, crear o editar).

**Límites:** al crear o reactivar empresas o usuarios, la app valida el máximo de la licencia y muestra el mensaje correspondiente.

#### 9.4 Renovar

1. El proveedor emite un `.lic` nuevo con el mismo identificador de licencia y un número de serie mayor.
2. Sube el archivo en **Licencia**. Reemplaza al anterior.
3. No hace falta reiniciar la aplicación.

#### 9.5 Errores comunes con la licencia

| Mensaje | Causa | Acción |
|---|---|---|
| *El archivo no es una licencia válida.* | Archivo dañado o no es `.lic` | Pedir el archivo otra vez, sin abrirlo ni editarlo |
| *La firma de la licencia no es válida.* | Clave pública distinta a la del emisor, o archivo alterado | Revisar `Licencia__ClavePublica` y volver a pedir el archivo |
| *La licencia no corresponde a esta instalación.* | Se emitió para otro identificador | Enviar el identificador correcto al proveedor |
| *La verificación de licencias no está configurada en esta instalación.* | Falta `ClavePublica` o `AppSecret` | Completar la sección 9.2 y reiniciar |
| *El secreto de licencias debe tener 32 bytes.* | `AppSecret` mal copiado | Volver a copiar el valor completo, en Base64 |
| *La licencia es más antigua que la que ya está instalada.* | Se subió una licencia anterior | Pedir la más reciente al proveedor |
| *La licencia cubre hasta la versión N.x.* | La app es una versión mayor superior | Pedir al proveedor una licencia que cubra esta versión |
| *La fecha del servidor es anterior a la última verificación.* | El reloj del equipo retrocedió | Corregir la hora (NTP) y reiniciar |

### 10. Solución de problemas

| Síntoma | Causa probable | Acción |
|---|---|---|
| Error 500.30 o 500.19 en IIS | Runtime o Hosting Bundle no instalado, o `web.config` mal formado | Instalar Hosting Bundle 10.x, reiniciar IIS, revisar el XML de `web.config` |
| Error 500 en Linux al arrancar | Falta `ConnectionStrings__Default` o el PFX no se puede leer | `journalctl -u sae-order-auth -n 100`, revisar la ruta y permisos del PFX |
| Login falla con *Cannot open database* o *Login failed* | Usuario SQL sin permisos, o contraseña mal | Probar la cadena con SSMS y revisar la sección 3 |
| Login vuelve a la pantalla de inicio (bucle) | Sitio por HTTP, o cookie no aceptada | Usar HTTPS. Revisar que el dominio coincida con el certificado |
| Todos pierden la sesión tras reiniciar | El usuario de servicio no tiene directorio personal persistente | Linux: revisar `--home-dir` del usuario `sae` (sección 6.2) |
| Órdenes no se refrescan | `OrdenesMonitor` detenido o el App Pool no está en `AlwaysRunning` | Windows: poner `AlwaysRunning`. Linux: revisar el servicio |
| Correo no sale | SMTP mal configurado, puerto bloqueado o contraseña de aplicación vencida | Configuración → Correo. Revisar salida 465/587. La solicitud muestra el error |
| Aparece *Modo solo lectura* | Licencia vencida, sin cargar o inválida | Sección 9.3 y 9.5 |
| Una orden no pasa a *En revisión* | Otro aprobador la tiene reservada (TTL 5 min) | Esperar la liberación o cerrar el modal del otro usuario |

---

## Limitaciones conocidas

- **Sin nginx con TLS terminado en el proxy.** La app usa `UseHttpsRedirection` y no tiene `UseForwardedHeaders`. Detrás de un proxy que termina TLS, la app entra en bucle de redirección. Usar HTTPS en Kestrel (Linux) o en IIS (Windows). Soportar proxy requiere un cambio de código, pendiente.
- **Contraseñas en claro.** `WIS_USER.PASSWORD` se compara sin hash. Es deuda temporal conocida (ver `CLAUDE.md`).
- **Claves de protección de datos ASP.NET en disco por defecto.** No hay `AddDataProtection` configurado. Las cookies se invalidan si cambia el usuario o la carpeta de claves.
- **Sin Docker, sin `/health` y sin logs en archivo.** La app registra en la consola del proceso (journald en Linux, Visor de eventos o consola en Windows).
- **Instalación en Windows no probada en este repositorio.** El desarrollo se hace en Linux; el paquete publicado sí está pensado para IIS, pero conviene validarlo en un servidor de prueba antes de producción.
- **Versión de la licencia (`VersionMayorActual`)** sale del número mayor de la versión de la app. Una licencia lifetime debe indicar la versión mayor cubierta.

---

## Documentación relacionada

- [CLAUDE.md](CLAUDE.md): reglas del proyecto, convenciones y deuda técnica
- [CHANGELOG.md](CHANGELOG.md): historial de versiones
- [CHECKLIST-MODULOS.md](CHECKLIST-MODULOS.md), [CHECKLIST-MARCA.md](CHECKLIST-MARCA.md), [CHECKLIST-UI.md](CHECKLIST-UI.md): estado de módulos
- [PLAN-CLI-LICENCIAS.md](PLAN-CLI-LICENCIAS.md): diseño del emisor de licencias (repositorio privado)
