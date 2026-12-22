using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Ganss.Xss;
using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.EntityFrameworkCore;
using MimeKit;
using SAEOrderAuthorizations.Web.Data;
using SAEOrderAuthorizations.Web.Data.Entities;

namespace SAEOrderAuthorizations.Web.Services;

public record MarcadorCorreo(string Etiqueta, string Descripcion);

// Datos de la orden que llegan a la plantilla. Cada uno corresponde a una etiqueta visible.
// Estado: "Aprobada", "Rechazada" o "Pendiente" (solicitud de aprobación).
public record DatosCorreo(string NumeroOrden, string Empresa, string Estado, string Usuario, string? Comentario,
    string? Proveedor, double Total, string? Moneda, DateTime FechaOrden, DateTime FechaResolucion);

// Avisa por correo el resultado de autorizar o rechazar una orden, y pide aprobación de las pendientes.
// Nunca lanza: un fallo de correo no revierte la orden; el motivo se devuelve y se registra en el log.
public class CorreoOrdenService(IDbContextFactory<AppDbContext> dbFactory, ILogger<CorreoOrdenService> logger)
{
    private const string ClaveCuerpo = "MailBody";
    private const string ClaveCuerpoSolicitud = "MailBodySolicitud";
    // Remitente visible de las solicitudes: no hay un usuario que las procese.
    private const string RemitenteSistema = "Sistema de órdenes";

    private const string EtNumero = "{Número de Orden de Compra}"; // OrdenCompra.IdOrder
    private const string EtEmpresa = "{Empresa}";                   // Empresa.Nombre de la empresa dueña de la orden
    private const string EtEstado = "{Estado de la Orden}";         // Aprobada, Rechazada o Pendiente
    private const string EtUsuario = "{Usuario que Procesó}";       // Usuario que autorizó o rechazó
    private const string EtObservacion = "{Observación}";           // Comentario de la autorización o rechazo
    private const string EtProveedor = "{Proveedor}";               // Nombre en SAE; si SAE no responde, IdSupplier
    private const string EtMoneda = "{Moneda}";                     // Clave de la moneda del documento (p. ej. USD)
    private const string EtTotal = "{Total de la Orden}";           // Total en la moneda del documento
    private const string EtFechaOrden = "{Fecha de la Orden}";      // OrdenCompra.OrdDate
    private const string EtFechaResolucion = "{Fecha de Resolución}"; // Momento del envío

    public static readonly MarcadorCorreo[] Marcadores =
    [
        new(EtNumero, "Número de la orden de compra"),
        new(EtEmpresa, "Empresa dueña de la orden"),
        new(EtEstado, "Aprobada, Rechazada o Pendiente"),
        new(EtUsuario, "Usuario que autorizó o rechazó"),
        new(EtObservacion, "Comentario de la autorización o rechazo"),
        new(EtProveedor, "Nombre del proveedor"),
        new(EtMoneda, "Moneda de la orden (p. ej. USD)"),
        new(EtTotal, "Total de la orden en su moneda"),
        new(EtFechaOrden, "Fecha en que se generó la orden"),
        new(EtFechaResolucion, "Fecha y hora de la autorización o rechazo"),
    ];

    // Plantilla de ejemplo para el botón "Cargar plantilla base". No se guarda hasta pulsar Guardar.
    public const string PlantillaBase = """
        <div style="font-family: Arial, sans-serif; color: #222222;">
          <h2 style="color: #1F3A5F;">Orden de compra {Estado de la Orden}</h2>
          <p>La Orden de compra con número <b>{Número de Orden de Compra}</b> de la empresa <b>{Empresa}</b> ha sido <b>{Estado de la Orden}</b> por {Usuario que Procesó}.</p>
          <table cellpadding="6" cellspacing="0" border="1" style="border-collapse: collapse; border-color: #cccccc;">
            <tr><td><b>Proveedor</b></td><td>{Proveedor}</td></tr>
            <tr><td><b>Total</b></td><td>{Moneda} {Total de la Orden}</td></tr>
            <tr><td><b>Fecha de la orden</b></td><td>{Fecha de la Orden}</td></tr>
            <tr><td><b>Fecha de resolución</b></td><td>{Fecha de Resolución}</td></tr>
            <tr><td><b>Observación</b></td><td>{Observación}</td></tr>
          </table>
        </div>
        """;

    // Plantilla de la solicitud de aprobación. Si la clave MailBodySolicitud no existe, se usa esta.
    public const string PlantillaSolicitud = """
        <div style="font-family: Arial, sans-serif; color: #222222;">
          <h2 style="color: #1F3A5F;">Orden de compra pendiente de aprobación</h2>
          <p>La orden de compra con número <b>{Número de Orden de Compra}</b> de la empresa <b>{Empresa}</b> requiere su aprobación.</p>
          <table cellpadding="6" cellspacing="0" border="1" style="border-collapse: collapse; border-color: #cccccc;">
            <tr><td><b>Proveedor</b></td><td>{Proveedor}</td></tr>
            <tr><td><b>Total</b></td><td>{Moneda} {Total de la Orden}</td></tr>
            <tr><td><b>Fecha de la orden</b></td><td>{Fecha de la Orden}</td></tr>
          </table>
        </div>
        """;

    private static readonly HtmlSanitizer Sanitizador = CrearSanitizador();

    public static IReadOnlyDictionary<string, string> Valores(DatosCorreo d) => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [EtNumero] = d.NumeroOrden,
        [EtEmpresa] = d.Empresa,
        [EtEstado] = d.Estado,
        [EtUsuario] = d.Usuario,
        [EtObservacion] = string.IsNullOrWhiteSpace(d.Comentario) ? "Sin observaciones" : d.Comentario.Trim(),
        [EtProveedor] = d.Proveedor?.Trim() ?? string.Empty,
        [EtMoneda] = d.Moneda?.Trim() ?? string.Empty,
        [EtTotal] = d.Total.ToString("N2", CultureInfo.InvariantCulture),
        [EtFechaOrden] = d.FechaOrden.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture),
        [EtFechaResolucion] = d.FechaResolucion.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture),
    };

    // Solo para la vista previa de la plantilla en Configuración.
    public static IReadOnlyDictionary<string, string> ValoresEjemplo() => Valores(new DatosCorreo(
        "OC-0001", "Empresa de ejemplo", "Aprobada", "Usuario de ejemplo", "Autorizada para compra urgente.",
        "Proveedor de ejemplo", 12500.5, "USD", new DateTime(2026, 11, 17), DateTime.Now));

    // Una sola pasada: un valor insertado nunca se vuelve a examinar como etiqueta.
    public static string Reemplazar(string plantilla, IReadOnlyDictionary<string, string> valores) =>
        Regex.Replace(plantilla, @"\{[^{}]+\}", m => valores.TryGetValue(m.Value, out var valor) ? valor : m.Value);

    // HTML del correo y de la vista previa. Los valores van codificados: un comentario no puede inyectar HTML.
    // Una plantilla sin etiquetas HTML (texto plano heredado) se codifica completa, como antes.
    public static string ArmarHtml(string plantilla, IReadOnlyDictionary<string, string> valores)
    {
        if (!Regex.IsMatch(plantilla, "<[A-Za-z!/]"))
            return WebUtility.HtmlEncode(Reemplazar(plantilla, valores)).Replace("\n", "<br>");

        var codificados = valores.ToDictionary(
            v => v.Key,
            v => WebUtility.HtmlEncode(v.Value).Replace("\n", "<br>"),
            StringComparer.OrdinalIgnoreCase);
        return Sanitizador.Sanitize(Reemplazar(plantilla, codificados));
    }

    // Versión de texto del correo, derivada del HTML ya saneado.
    public static string ArmarTexto(string html)
    {
        var conSaltos = Regex.Replace(html, @"<br\s*/?>|</(p|div|tr|li|h[1-6])>", "\n", RegexOptions.IgnoreCase);
        return WebUtility.HtmlDecode(Regex.Replace(conSaltos, "<[^>]+>", string.Empty)).Trim();
    }

    // Null si la configuración SMTP está completa; si no, el motivo. Lo usa el monitor antes de reclamar solicitudes.
    public async Task<string?> ValidarConfiguracionAsync() => (await LeerSmtpAsync()).Error;

    // Destinatario general (MailTo): respaldo de la matriz cuando ninguna regla coincide.
    public async Task<string?> DestinatarioGeneralAsync() => (await LeerSmtpAsync()).Config?.Destino.Address;

    // Devuelve null si se envió; si no, el motivo (se registra en el log).
    // El correo sale como "usuario <cuenta SMTP>": Gmail/Outlook reescriben el De a la cuenta que autentica.
    // Las respuestas van al emailUsuario (Reply-To). Con cabecera de SAE, proveedor, total y moneda salen del documento.
    public async Task<string?> EnviarResultadoAsync(OrdenCompra orden, string nombreUsuario, string? emailUsuario, bool aprobada, string? comentario, OrdenCabeceraSae? cabecera)
    {
        var empresa = await NombreEmpresaAsync(orden.EmpresaId, orden.IdOrder);
        var estado = aprobada ? "Aprobada" : "Rechazada";
        var datos = new DatosCorreo(orden.IdOrder, empresa, estado, nombreUsuario, comentario,
            cabecera?.Supplier ?? orden.IdSupplier, cabecera?.Total ?? orden.Total, cabecera?.Moneda, orden.OrdDate, DateTime.Now);

        var error = await EnviarAsync($"Orden {orden.IdOrder} {estado} · {empresa}", datos, emailUsuario, solicitud: false, []);
        if (error is not null)
            logger.LogWarning("No se envió el correo de la orden {IdOrder}: {Motivo}", orden.IdOrder, error);
        return error;
    }

    // Pide aprobación de una orden pendiente a los destinatarios que indicó la matriz. Sin Reply-To: no hay un usuario que responda.
    public async Task<string?> EnviarSolicitudAsync(OrdenSae orden, string nombreEmpresa, IReadOnlyCollection<string> destinatarios, IReadOnlyCollection<string> copias)
    {
        var numero = orden.IdOrder.Trim();
        var datos = new DatosCorreo(numero, nombreEmpresa, "Pendiente", RemitenteSistema, null,
            orden.Vendor?.Trim() ?? orden.IdSupplier.Trim(), orden.Total, orden.Moneda, orden.OrdDate, DateTime.Now);

        var error = await EnviarAsync($"Orden {numero} pendiente de aprobación · {nombreEmpresa}", datos, null, solicitud: true, destinatarios, copias);
        if (error is not null)
            logger.LogWarning("No se envió la solicitud de la orden {IdOrder}: {Motivo}", numero, error);
        return error;
    }

    // La empresa sale de la orden, no de la sesión: en un entorno multiempresa cada orden tiene la suya.
    private async Task<string> NombreEmpresaAsync(int? empresaId, string idOrden)
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var nombre = await db.Empresas.Where(e => e.Id == empresaId).Select(e => e.Nombre).FirstOrDefaultAsync();
        if (nombre is null) logger.LogWarning("La orden {IdOrder} no tiene una empresa válida.", idOrden);
        return nombre ?? string.Empty;
    }

    private sealed record ConfigSmtp(string Host, int Puerto, MailboxAddress Cuenta, string Password,
        MailboxAddress Destino, IReadOnlyList<MailboxAddress> Copias, string Plantilla, string PlantillaSolicitud);

    // Lee y valida la configuración de correo en una sola pasada. Error = motivo si falta algo.
    private async Task<(ConfigSmtp? Config, string? Error)> LeerSmtpAsync()
    {
        await using var db = await dbFactory.CreateDbContextAsync();
        var cfg = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var fila in await db.Configuraciones.Where(c => c.Estado).ToListAsync())
            if (fila.Key is not null) cfg[fila.Key] = fila.Value ?? string.Empty;

        var host = cfg.GetValueOrDefault("MailHost", string.Empty).Trim();
        var cuentaSmtp = cfg.GetValueOrDefault("MailUser", string.Empty).Trim();
        var password = cfg.GetValueOrDefault("MailPassword", string.Empty);
        var destino = cfg.GetValueOrDefault("MailTo", string.Empty).Trim();
        var copias = cfg.GetValueOrDefault("MailToCC", string.Empty);

        if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(cuentaSmtp) || string.IsNullOrEmpty(password) || string.IsNullOrEmpty(destino))
            return (null, "Falta configuración de correo (servidor, remitente, contraseña o destinatario).");

        if (!int.TryParse(cfg.GetValueOrDefault("MailPort"), out var puerto) || puerto is < 1 or > 65535)
            return (null, "MailPort inválido.");

        if (!MailboxAddress.TryParse(cuentaSmtp, out var cuenta) || !MailboxAddress.TryParse(destino, out var para))
            return (null, "MailUser o MailTo no es una dirección válida.");

        var direcciones = copias.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (!direcciones.All(d => MailboxAddress.TryParse(d, out _)))
            return (null, "MailToCC contiene una dirección no válida.");

        var plantillaSolicitud = cfg.GetValueOrDefault(ClaveCuerpoSolicitud, string.Empty);
        if (string.IsNullOrWhiteSpace(plantillaSolicitud)) plantillaSolicitud = PlantillaSolicitud;

        var config = new ConfigSmtp(host, puerto, cuenta, password, para,
            direcciones.Select(MailboxAddress.Parse).ToList(),
            cfg.GetValueOrDefault(ClaveCuerpo, string.Empty), plantillaSolicitud);
        return (config, null);
    }

    private async Task<string?> EnviarAsync(string asunto, DatosCorreo datos, string? emailUsuario, bool solicitud, IReadOnlyCollection<string> destinatarios,
        IReadOnlyCollection<string>? copias = null)
    {
        var (config, error) = await LeerSmtpAsync();
        if (config is null) return error;

        var plantilla = solicitud ? config.PlantillaSolicitud : config.Plantilla;
        if (string.IsNullOrWhiteSpace(plantilla)) return "Falta la plantilla del correo.";

        var html = ArmarHtml(plantilla, Valores(datos));

        var mensaje = new MimeMessage { Subject = asunto };
        mensaje.From.Add(new MailboxAddress(datos.Usuario, config.Cuenta.Address));
        if (solicitud)
        {
            foreach (var direccion in destinatarios)
                if (MailboxAddress.TryParse(direccion, out var para)) mensaje.To.Add(para);
            if (mensaje.To.Count == 0) return "No hay destinatarios válidos para la solicitud.";
            // Copias de la matriz (CC): opcionales; una dirección mal escrita no impide la solicitud.
            foreach (var cc in copias ?? [])
                if (MatrizAprobacionService.EsCorreoValido(cc) && MailboxAddress.TryParse(cc, out var copia)) mensaje.Cc.Add(copia);
        }
        else
        {
            // Sin Reply-To si el usuario no tiene correo válido: no debe impedir el envío.
            if (!string.IsNullOrWhiteSpace(emailUsuario) && MailboxAddress.TryParse(emailUsuario.Trim(), out var respuesta))
                mensaje.ReplyTo.Add(respuesta);
            mensaje.To.Add(config.Destino);
            foreach (var cc in config.Copias) mensaje.Cc.Add(cc);
        }
        mensaje.Body = new BodyBuilder { TextBody = ArmarTexto(html), HtmlBody = html }.ToMessageBody();

        try
        {
            using var cliente = new SmtpClient { Timeout = 15_000 };
            // Puerto 465: SSL implícito. Cualquier otro (587 en Gmail y Outlook): STARTTLS.
            var seguridad = config.Puerto == 465 ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls;
            await cliente.ConnectAsync(config.Host, config.Puerto, seguridad);
            await cliente.AuthenticateAsync(config.Cuenta.Address, config.Password);
            await cliente.SendAsync(mensaje);
            await cliente.DisconnectAsync(true);
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error SMTP al enviar correo.");
            return ex.Message;
        }
    }

    // Lista blanca: solo etiquetas y atributos de maquetado, y enlaces o imágenes http(s)/mailto.
    private static HtmlSanitizer CrearSanitizador()
    {
        var s = new HtmlSanitizer();
        s.AllowedTags.Clear();
        foreach (var t in new[] { "p", "div", "span", "br", "hr", "b", "strong", "i", "em", "u", "small",
            "h1", "h2", "h3", "h4", "h5", "h6", "ul", "ol", "li", "table", "thead", "tbody", "tr", "td", "th",
            "a", "img", "font", "center", "blockquote" })
            s.AllowedTags.Add(t);
        s.AllowedAttributes.Clear();
        foreach (var a in new[] { "style", "class", "href", "src", "alt", "title", "width", "height", "align", "valign",
            "colspan", "rowspan", "bgcolor", "border", "cellpadding", "cellspacing", "color", "target" })
            s.AllowedAttributes.Add(a);
        s.AllowedSchemes.Clear();
        foreach (var e in new[] { "http", "https", "mailto" }) s.AllowedSchemes.Add(e);
        return s;
    }
}
