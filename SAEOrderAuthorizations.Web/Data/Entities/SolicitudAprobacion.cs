namespace SAEOrderAuthorizations.Web.Data.Entities;

// Control de solicitudes de aprobación. Una fila por orden: el índice único evita enviar dos veces la misma.
public class SolicitudAprobacion
{
    public int Id { get; set; }
    public int EmpresaId { get; set; }
    public string IdOrder { get; set; } = string.Empty;
    // Null mientras no se envió. Con valor, la orden ya quedó notificada.
    public DateTime? Enviada { get; set; }
    public int Intentos { get; set; }
    public string? Error { get; set; }
}
