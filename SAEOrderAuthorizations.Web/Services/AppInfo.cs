using System.Reflection;

namespace SAEOrderAuthorizations.Web.Services;

/// <summary>Versión de la app, tomada de <Version> del .csproj (sin el sufijo +metadata).</summary>
public static class AppInfo
{
    public static string Version { get; } =
        Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0]
        ?? "";
}
