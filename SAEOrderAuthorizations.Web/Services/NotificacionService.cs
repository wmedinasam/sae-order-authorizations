namespace SAEOrderAuthorizations.Web.Services;

// Avisos de éxito de un circuito (se registra scoped). Los muestra Components/Shared/Toaster.razor.
// Los errores no pasan por aquí: se quedan en línea, junto a lo que falló.
public sealed class NotificacionService
{
    private const int MaximoVisibles = 4;

    private readonly List<Notificacion> items = new();
    private int siguiente;

    public event Action? Cambio;

    public IReadOnlyList<Notificacion> Items => items;

    public void Exito(string mensaje)
    {
        if (string.IsNullOrWhiteSpace(mensaje)) return;
        items.Add(new Notificacion(++siguiente, mensaje));
        // Si hay demasiados, se descarta el más antiguo sin esperar su animación.
        while (items.Count > MaximoVisibles) items.RemoveAt(0);
        Cambio?.Invoke();
    }

    public void Quitar(int id)
    {
        if (items.RemoveAll(n => n.Id == id) > 0) Cambio?.Invoke();
    }

    public sealed record Notificacion(int Id, string Mensaje);
}
