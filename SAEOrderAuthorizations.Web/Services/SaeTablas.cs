using System.Text.RegularExpressions;
using SAEOrderAuthorizations.Web.Data.Entities;

namespace SAEOrderAuthorizations.Web.Services;

// Tablas de Aspel SAE por empresa: [BD].dbo.[TABLA{sufijo}]. La BD y el sufijo se validan antes de armar el nombre.
public static class SaeTablas
{
    private static readonly Regex Identificador = new(@"^[A-Za-z0-9_]+$", RegexOptions.Compiled);

    public static string Nombre(Empresa empresa, string tabla)
    {
        if (!Identificador.IsMatch(empresa.DbSae ?? string.Empty) || !Identificador.IsMatch(empresa.Sufijo ?? string.Empty))
            throw new InvalidOperationException($"La empresa {empresa.Id} tiene una base o sufijo inválido.");

        return $"[{empresa.DbSae}].dbo.[{tabla}{empresa.Sufijo}]";
    }
}
