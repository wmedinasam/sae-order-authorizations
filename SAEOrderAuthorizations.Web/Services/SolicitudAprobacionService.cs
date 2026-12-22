using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SAEOrderAuthorizations.Web.Data;
using SAEOrderAuthorizations.Web.Data.Entities;

namespace SAEOrderAuthorizations.Web.Services;

// Envía la solicitud de aprobación de cada orden pendiente una sola vez, a los destinatarios de la matriz.
// Lo llama OrdenesMonitor en cada ciclo. Nunca lanza: un fallo se registra y se reintenta en el siguiente ciclo.
public class SolicitudAprobacionService(IDbContextFactory<AppDbContext> dbFactory, OrdenesService ordenes,
    CorreoOrdenService correo, LicenciaService licencia, ILogger<SolicitudAprobacionService> logger)
{
    // Con tres fallos la orden queda registrada con su error y ya no se reintenta.
    public const int MaxIntentos = 3;

    public async Task ProcesarPendientesAsync(CancellationToken ct)
    {
        // Licencia vencida: las órdenes se marcan como notificadas sin enviar, para no mandar una ráfaga al renovar.
        var omitir = (await licencia.ObtenerEstadoAsync()).Estado == EstadoLicencia.Vencida;
        // Solo lectura: no se reclama ni se envía nada.
        if (!omitir && await licencia.MotivoBloqueoEscrituraAsync() is not null) return;
        // Sin SMTP no se reclama ninguna orden: los intentos se agotarían sin motivo.
        if (!omitir && await correo.ValidarConfiguracionAsync() is not null) return;

        List<Empresa> empresas;
        await using (var db = await dbFactory.CreateDbContextAsync(ct))
            empresas = await db.Empresas.Where(e => e.Estado == true).ToListAsync(ct);

        foreach (var empresa in empresas)
        {
            try
            {
                List<ReglaAprobacion> reglas;
                await using (var db = await dbFactory.CreateDbContextAsync(ct))
                    reglas = await db.ReglasAprobacion.Where(r => r.EmpresaId == empresa.Id && r.Estado).ToListAsync(ct);

                foreach (var orden in await ordenes.ListarAsync(empresa, "P"))
                {
                    ct.ThrowIfCancellationRequested();
                    await ProcesarOrdenAsync(empresa, orden, reglas, omitir);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "No se pudieron procesar las solicitudes de la empresa {EmpresaId}.", empresa.Id);
            }
        }
    }

    private async Task ProcesarOrdenAsync(Empresa empresa, OrdenSae orden, List<ReglaAprobacion> reglas, bool omitir)
    {
        var idOrden = orden.IdOrder.Trim();
        if (!await ReclamarAsync(empresa.Id, idOrden)) return;
        if (omitir)
        {
            await RegistrarOmitidaAsync(empresa.Id, idOrden);
            return;
        }

        // La matriz compara con el total en la moneda del documento, redondeado a centavos.
        var total = Math.Round((decimal)orden.Total, 2, MidpointRounding.AwayFromZero);
        var destinatarios = MatrizAprobacionService.DestinatariosPara(reglas, orden.NumMoneda, total, await correo.DestinatarioGeneralAsync());
        var copias = MatrizAprobacionService.CopiasPara(reglas, orden.NumMoneda, total);

        var error = await correo.EnviarSolicitudAsync(orden, empresa.Nombre?.Trim() ?? string.Empty, destinatarios, copias);
        await RegistrarResultadoAsync(empresa.Id, idOrden, error);
    }

    // Devuelve true si toca enviar. La fila se crea antes de enviar: si dos ciclos llegan a la vez, solo uno la inserta.
    private async Task<bool> ReclamarAsync(int empresaId, string idOrden)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var existente = await db.SolicitudesAprobacion
            .FirstOrDefaultAsync(s => s.EmpresaId == empresaId && s.IdOrder == idOrden);
        if (existente is not null)
            return existente.Enviada is null && existente.Intentos < MaxIntentos;

        db.SolicitudesAprobacion.Add(new SolicitudAprobacion { EmpresaId = empresaId, IdOrder = idOrden, Intentos = 0 });
        try
        {
            await db.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqlException { Number: 2601 or 2627 })
        {
            return false;
        }
    }

    // Con licencia vencida la orden queda notificada sin correo; así no sale una ráfaga al renovar.
    private async Task RegistrarOmitidaAsync(int empresaId, string idOrden)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var fila = await db.SolicitudesAprobacion
            .FirstOrDefaultAsync(s => s.EmpresaId == empresaId && s.IdOrder == idOrden);
        if (fila is null) return;

        fila.Enviada = DateTime.Now;
        fila.Error = "Omitida: licencia vencida";
        await db.SaveChangesAsync();
    }

    private async Task RegistrarResultadoAsync(int empresaId, string idOrden, string? error)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var fila = await db.SolicitudesAprobacion
            .FirstOrDefaultAsync(s => s.EmpresaId == empresaId && s.IdOrder == idOrden);
        if (fila is null) return;

        fila.Intentos++;
        if (error is null)
        {
            fila.Enviada = DateTime.Now;
            fila.Error = null;
        }
        else
        {
            fila.Error = error.Length > 500 ? error[..500] : error;
        }
        await db.SaveChangesAsync();
    }
}
