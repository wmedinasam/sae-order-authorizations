using System.Security.Claims;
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
    public string Destinatarios { get; set; } = string.Empty;
}

// Matriz de aprobación por empresa y moneda. Solo el administrador la administra.
// Baja lógica (Estado = false): no hay borrado físico.
public class MatrizAprobacionService(IDbContextFactory<AppDbContext> dbFactory, LicenciaService licencia)
{
    private const int MaxLongitudDestinatarios = 500;
    private static readonly ResultadoOperacion Denegado = new(false, "Solo un administrador puede modificar la matriz de aprobación.");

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

        var direcciones = ParsearDestinatarios(modelo.Destinatarios);
        if (direcciones is null)
            return new(false, "Escribe al menos un correo válido. Sepáralos con coma o punto y coma.");
        var texto = string.Join(", ", direcciones);
        if (texto.Length > MaxLongitudDestinatarios)
            return new(false, $"Los destinatarios no pueden exceder {MaxLongitudDestinatarios} caracteres.");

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

    // Direcciones normalizadas, o null si no hay ninguna o alguna no es válida.
    private static List<string>? ParsearDestinatarios(string texto)
    {
        var direcciones = Separar(texto).ToList();
        if (direcciones.Count == 0) return null;
        return direcciones.All(d => MailboxAddress.TryParse(d, out _)) ? direcciones : null;
    }

    private static async Task<List<MonedaSae>> ConsultarMonedasAsync(AppDbContext db, Empresa empresa) =>
        await db.Database.SqlQueryRaw<MonedaSae>($"""
            SELECT NUM_MONED AS NumMoneda, LTRIM(RTRIM(CVE_MONED)) AS Clave, LTRIM(RTRIM(DESCR)) AS Descripcion
            FROM {SaeTablas.Nombre(empresa, "MONED")}
            WHERE STATUS = 'A'
            ORDER BY NUM_MONED
            """).ToListAsync();
}
