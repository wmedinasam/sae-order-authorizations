using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using MimeKit;
using SAEOrderAuthorizations.Web.Data;
using SAEOrderAuthorizations.Web.Data.Entities;

namespace SAEOrderAuthorizations.Web.Services;

// Moneda de SAE (MONED). NumMoneda es la clave que usan las órdenes.
public class MonedaSae
{
    public int NumMoneda { get; set; }
    public string? Clave { get; set; }
    public string? Descripcion { get; set; }

    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public string Etiqueta => string.IsNullOrWhiteSpace(Clave) ? (Descripcion?.Trim() ?? NumMoneda.ToString()) : Clave.Trim();
}

// Formulario de una regla. Empresa, moneda y montos se validan en el servidor.
public class ReglaEdicion
{
    public int Id { get; set; }
    public int EmpresaId { get; set; }
    public int? NumMoneda { get; set; }
    public decimal? MontoDesde { get; set; }
    // Null = sin tope.
    public decimal? MontoHasta { get; set; }
    // Correos de los aprobadores elegidos (se validan contra los usuarios con rol Aprobador).
    public string Destinatarios { get; set; } = string.Empty;
    // Copias libres (CC), opcionales.
    public string? Copias { get; set; }
}

// Usuario con rol Aprobador y correo válido: la única fuente de destinatarios de la matriz.
public record AprobadorOpcion(int Id, string Nombre, string Email);

// Matriz de aprobación por empresa y moneda. Solo el administrador la administra.
// Baja lógica (Estado = false): no hay borrado físico.
public class MatrizAprobacionService(IDbContextFactory<AppDbContext> dbFactory, LicenciaService licencia)
{
    private const int MaxLongitudDestinatarios = 500;
    private const int MaxLongitudCopias = 500;
    private static readonly ResultadoOperacion Denegado = new(false, "Solo un administrador puede modificar la matriz de aprobación.");

    // Aprobadores activos (usuario y rol) con correo válido. Solo el administrador los ve.
    public async Task<List<AprobadorOpcion>> AprobadoresAsync(ClaimsPrincipal usuario)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!usuario.EsAdministrador()) return new();
        return await ConsultarAprobadoresAsync(db);
    }

    public async Task<List<ReglaAprobacion>> ListarAsync(ClaimsPrincipal usuario, int empresaId, bool incluirInactivas)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!usuario.EsAdministrador()) return new();

        return await db.ReglasAprobacion
            .Where(r => r.EmpresaId == empresaId && (incluirInactivas || r.Estado))
            .OrderBy(r => r.NumMoneda)
            .ThenBy(r => r.MontoDesde)
            .ToListAsync();
    }

    public async Task<List<MonedaSae>> MonedasAsync(ClaimsPrincipal usuario, int empresaId)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!usuario.EsAdministrador()) return new();

        var empresa = await db.Empresas.FirstOrDefaultAsync(e => e.Id == empresaId && e.Estado == true);
        return empresa is null ? new() : await ConsultarMonedasAsync(db, empresa);
    }

    public async Task<ResultadoOperacion> GuardarAsync(ClaimsPrincipal usuario, ReglaEdicion modelo)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!usuario.EsAdministrador()) return Denegado;
        if (await licencia.MotivoBloqueoEscrituraAsync() is { } bloqueo) return new(false, bloqueo);

        var empresa = await db.Empresas.FirstOrDefaultAsync(e => e.Id == modelo.EmpresaId && e.Estado == true);
        if (empresa is null) return new(false, "La empresa no existe o está inactiva.");

        if (modelo.NumMoneda is not { } numMoneda)
            return new(false, "Elige la moneda de la regla.");
        if (!(await ConsultarMonedasAsync(db, empresa)).Any(m => m.NumMoneda == numMoneda))
            return new(false, "La moneda no existe en la empresa.");

        if (modelo.MontoDesde is not { } desde || desde < 0)
            return new(false, "El monto desde es obligatorio y no puede ser negativo.");
        if (modelo.MontoHasta is { } hasta && hasta < desde)
            return new(false, "El monto hasta no puede ser menor que el monto desde.");

        // Destinatarios: solo aprobadores activos con correo (la UI los ofrece; el servidor lo vuelve a comprobar).
        var permitidos = (await ConsultarAprobadoresAsync(db)).ToDictionary(a => a.Email, StringComparer.OrdinalIgnoreCase);
        var elegidos = Separar(modelo.Destinatarios).ToList();
        if (elegidos.Count == 0)
            return new(false, "Elige al menos un aprobador.");
        if (elegidos.Any(e => !permitidos.ContainsKey(e)))
            return new(false, "Solo puedes elegir usuarios con rol Aprobador, activos y con correo.");
        var texto = string.Join(", ", elegidos.Select(e => permitidos[e].Email).Distinct(StringComparer.OrdinalIgnoreCase));
        if (texto.Length > MaxLongitudDestinatarios)
            return new(false, $"Los aprobadores no pueden exceder {MaxLongitudDestinatarios} caracteres.");

        // Copias (CC): correos libres y opcionales.
        var copias = Separar(modelo.Copias ?? string.Empty).ToList();
        if (copias.Any(c => !EsCorreoValido(c)))
            return new(false, "Revisa las copias: hay un correo no válido. Sepáralos con coma o punto y coma.");
        var textoCopias = copias.Count == 0 ? null : string.Join(", ", copias);
        if (textoCopias is not null && textoCopias.Length > MaxLongitudCopias)
            return new(false, $"Las copias no pueden exceder {MaxLongitudCopias} caracteres.");

        var ahora = DateTime.Now;
        if (modelo.Id == 0)
        {
            db.ReglasAprobacion.Add(new ReglaAprobacion
            {
                EmpresaId = empresa.Id,
                NumMoneda = numMoneda,
                MontoDesde = desde,
                MontoHasta = modelo.MontoHasta,
                Destinatarios = texto,
                Copias = textoCopias,
                Estado = true,
                Actualizado = ahora
            });
            await db.SaveChangesAsync();
            return new(true, "Regla creada.");
        }

        var regla = await db.ReglasAprobacion.FirstOrDefaultAsync(r => r.Id == modelo.Id && r.EmpresaId == empresa.Id);
        if (regla is null) return new(false, "La regla no existe.");

        regla.NumMoneda = numMoneda;
        regla.MontoDesde = desde;
        regla.MontoHasta = modelo.MontoHasta;
        regla.Destinatarios = texto;
        regla.Copias = textoCopias;
        regla.Actualizado = ahora;
        await db.SaveChangesAsync();
        return new(true, "Regla actualizada.");
    }

    public async Task<ResultadoOperacion> CambiarEstadoAsync(ClaimsPrincipal usuario, int id, bool activa)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        if (!usuario.EsAdministrador()) return Denegado;
        if (await licencia.MotivoBloqueoEscrituraAsync() is { } bloqueo) return new(false, bloqueo);

        var regla = await db.ReglasAprobacion.FirstOrDefaultAsync(r => r.Id == id);
        if (regla is null) return new(false, "La regla no existe.");

        regla.Estado = activa;
        regla.Actualizado = DateTime.Now;
        await db.SaveChangesAsync();
        return new(true, activa ? "Regla reactivada." : "Regla desactivada.");
    }

    // Destinatarios de una orden. Una regla coincide si es de la misma moneda y el total cae en su rango (extremos incluidos).
    // Se envía a la unión de las reglas que coinciden. Si ninguna coincide, al destinatario general (MailTo).
    public static IReadOnlyList<string> DestinatariosPara(IEnumerable<ReglaAprobacion> reglas, int numMoneda, decimal total, string? respaldo)
    {
        var coincidentes = reglas.Where(r => r.Estado && r.NumMoneda == numMoneda
            && r.MontoDesde <= total && (r.MontoHasta is null || total <= r.MontoHasta)).ToList();

        IEnumerable<string> fuente = coincidentes.Count > 0
            ? coincidentes.Select(r => r.Destinatarios)
            : new[] { respaldo ?? string.Empty };

        return fuente.SelectMany(Separar).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static IEnumerable<string> Separar(string texto) =>
        texto.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    // MimeKit acepta direcciones sin dominio ("prueba"); aquí se exige usuario@dominio.tld.
    private static readonly Regex PatronCorreo = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

    public static bool EsCorreoValido(string correo) =>
        PatronCorreo.IsMatch(correo) && MailboxAddress.TryParse(correo, out _);

    // Copias (CC) de las reglas que coinciden. Sin regla que coincida no hay copias: el respaldo (MailTo) no las tiene.
    public static IReadOnlyList<string> CopiasPara(IEnumerable<ReglaAprobacion> reglas, int numMoneda, decimal total) =>
        reglas.Where(r => r.Estado && r.NumMoneda == numMoneda
                && r.MontoDesde <= total && (r.MontoHasta is null || total <= r.MontoHasta))
            .SelectMany(r => Separar(r.Copias ?? string.Empty))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    // Usuarios activos con rol Aprobador y correo válido. Son la única fuente de destinatarios de la matriz.
    private static async Task<List<AprobadorOpcion>> ConsultarAprobadoresAsync(AppDbContext db)
    {
        var filas = await (from u in db.Usuarios
                           join r in db.Roles on u.RolId equals r.Id
                           where u.Estado && r.Estado == true && r.Nombre == "Aprobador"
                                 && u.Email != null && u.Email != ""
                           orderby u.FullName, u.NickName
                           select new { u.Id, u.FullName, u.NickName, u.Email }).ToListAsync();

        return filas
            .Where(f => EsCorreoValido(f.Email!.Trim()))
            .Select(f => new AprobadorOpcion(f.Id, (f.FullName ?? f.NickName ?? string.Empty).Trim(), f.Email!.Trim()))
            .ToList();
    }

    private static async Task<List<MonedaSae>> ConsultarMonedasAsync(AppDbContext db, Empresa empresa) =>
        await db.Database.SqlQueryRaw<MonedaSae>($"""
            SELECT NUM_MONED AS NumMoneda, LTRIM(RTRIM(CVE_MONED)) AS Clave, LTRIM(RTRIM(DESCR)) AS Descripcion
            FROM {SaeTablas.Nombre(empresa, "MONED")}
            WHERE STATUS = 'A'
            ORDER BY NUM_MONED
            """).ToListAsync();
}
