namespace SAEOrderAuthorizations.Web.Data.Entities;

// Matriz de aprobación: a estos correos llega la solicitud de aprobación de una orden cuyo total,
// en la moneda de la regla, cae entre MontoDesde y MontoHasta (sin tope si MontoHasta es null).
public class ReglaAprobacion
{
    public int Id { get; set; }
    public int EmpresaId { get; set; }
    // NUM_MONED de SAE (MONED): la regla solo aplica a órdenes de esa moneda.
    public int NumMoneda { get; set; }
    public decimal MontoDesde { get; set; }
    public decimal? MontoHasta { get; set; }
    // Aprobadores que reciben la solicitud (correos de usuarios con rol Aprobador), separados por coma.
    public string Destinatarios { get; set; } = string.Empty;
    // Copias opcionales (CC): correos libres, separados por coma o punto y coma. Pueden ser null.
    public string? Copias { get; set; }
    public bool Estado { get; set; } = true;
    public DateTime Actualizado { get; set; }
}
