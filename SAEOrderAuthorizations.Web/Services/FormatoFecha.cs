namespace SAEOrderAuthorizations.Web.Services;

// Formato único de fechas en pantalla: día, mes abreviado en español y año (31/Oct/2026).
// Tabla fija de meses: no depende de la cultura ni de ICU del servidor.
public static class FormatoFecha
{
    private static readonly string[] Meses = ["Ene", "Feb", "Mar", "Abr", "May", "Jun", "Jul", "Ago", "Sep", "Oct", "Nov", "Dic"];

    public static string Fecha(DateTime fecha) => $"{fecha.Day:00}/{Meses[fecha.Month - 1]}/{fecha.Year}";

    public static string Fecha(DateTimeOffset fecha) => Fecha(fecha.ToLocalTime().DateTime);

    public static string FechaHora(DateTime fecha) => $"{Fecha(fecha)} {fecha:HH:mm}";
}
