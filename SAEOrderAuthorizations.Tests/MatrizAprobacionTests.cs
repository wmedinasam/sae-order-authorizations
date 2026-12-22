using SAEOrderAuthorizations.Web.Data.Entities;
using SAEOrderAuthorizations.Web.Services;
using Xunit;

namespace SAEOrderAuthorizations.Tests;

public class MatrizAprobacionTests
{
    private const int Gtq = 1;
    private const int Usd = 2;
    private const string Respaldo = "general@empresa.com";

    private static ReglaAprobacion Regla(int moneda, decimal desde, decimal? hasta, string correos, bool activa = true) => new()
    {
        NumMoneda = moneda, MontoDesde = desde, MontoHasta = hasta, Destinatarios = correos, Estado = activa
    };

    [Fact]
    public void SinReglaUsaElCorreoGeneral()
    {
        var destinos = MatrizAprobacionService.DestinatariosPara([], Gtq, 500m, Respaldo);
        Assert.Equal([Respaldo], destinos);
    }

    [Fact]
    public void LosExtremosDelRangoSonInclusivos()
    {
        var reglas = new[] { Regla(Gtq, 1000m, 5000m, "a@x.com") };

        Assert.Equal(["a@x.com"], MatrizAprobacionService.DestinatariosPara(reglas, Gtq, 1000m, Respaldo));
        Assert.Equal(["a@x.com"], MatrizAprobacionService.DestinatariosPara(reglas, Gtq, 5000m, Respaldo));
        Assert.Equal([Respaldo], MatrizAprobacionService.DestinatariosPara(reglas, Gtq, 999.99m, Respaldo));
        Assert.Equal([Respaldo], MatrizAprobacionService.DestinatariosPara(reglas, Gtq, 5000.01m, Respaldo));
    }

    [Fact]
    public void SinTopeCubreMontosAltos()
    {
        var reglas = new[] { Regla(Gtq, 2000m, null, "grande@x.com") };

        Assert.Equal(["grande@x.com"], MatrizAprobacionService.DestinatariosPara(reglas, Gtq, 9_999_999m, Respaldo));
    }

    [Fact]
    public void UnaReglaDeOtraMonedaNoCoincide()
    {
        // Una orden en USD no se compara con un rango en GTQ, aunque el número caiga en el rango.
        var reglas = new[] { Regla(Gtq, 0m, null, "gtq@x.com") };

        Assert.Equal([Respaldo], MatrizAprobacionService.DestinatariosPara(reglas, Usd, 100m, Respaldo));
    }

    [Fact]
    public void ReglasInactivasSeIgnoran()
    {
        var reglas = new[] { Regla(Gtq, 0m, null, "inactiva@x.com", activa: false) };

        Assert.Equal([Respaldo], MatrizAprobacionService.DestinatariosPara(reglas, Gtq, 100m, Respaldo));
    }

    [Fact]
    public void VariasReglasCoincidentesDanLaUnionSinDuplicados()
    {
        var reglas = new[]
        {
            Regla(Gtq, 0m, 5000m, "jefe@x.com; compras@x.com"),
            Regla(Gtq, 2000m, null, "Compras@x.com, director@x.com"),
        };

        var destinos = MatrizAprobacionService.DestinatariosPara(reglas, Gtq, 3000m, Respaldo);

        Assert.Equal(["jefe@x.com", "compras@x.com", "director@x.com"], destinos);
    }

    [Fact]
    public void ElRespaldoNoSeMezclaConUnaRegla()
    {
        var reglas = new[] { Regla(Gtq, 0m, 100m, "chico@x.com") };

        // Una regla que coincide reemplaza al correo general: no se envía a los dos.
        Assert.Equal(["chico@x.com"], MatrizAprobacionService.DestinatariosPara(reglas, Gtq, 50m, Respaldo));
    }

    private static ReglaAprobacion ReglaConCopias(int moneda, decimal desde, decimal? hasta, string? copias) => new()
    {
        NumMoneda = moneda, MontoDesde = desde, MontoHasta = hasta, Destinatarios = "aprobador@x.com", Estado = true, Copias = copias
    };

    [Fact]
    public void LasCopiasSalenSoloDeLasReglasQueCoinciden()
    {
        var reglas = new[]
        {
            ReglaConCopias(Gtq, 0m, 5000m, "auditoria@x.com; cfo@x.com"),
            ReglaConCopias(Gtq, 6000m, null, "otra@x.com"),
        };

        Assert.Equal(["auditoria@x.com", "cfo@x.com"], MatrizAprobacionService.CopiasPara(reglas, Gtq, 1000m));
    }

    [Fact]
    public void SinReglaQueCoincidaNoHayCopias()
    {
        var reglas = new[] { ReglaConCopias(Gtq, 0m, 100m, "auditoria@x.com") };

        // El correo general (MailTo) no lleva copias de la matriz.
        Assert.Empty(MatrizAprobacionService.CopiasPara(reglas, Gtq, 500m));
    }

    [Theory]
    [InlineData("auditoria@empresa.com", true)]
    [InlineData("a.b+c@sub.dominio.gt", true)]
    [InlineData("esto-no-es-correo", false)]
    [InlineData("sin-dominio@", false)]
    [InlineData("dos@@empresa.com", false)]
    public void EsCorreoValidoExigeDominio(string correo, bool esperado)
    {
        Assert.Equal(esperado, MatrizAprobacionService.EsCorreoValido(correo));
    }

    [Fact]
    public void LasCopiasOpcionalesPuedenSerNulas()
    {
        var reglas = new[] { ReglaConCopias(Gtq, 0m, null, null) };

        Assert.Empty(MatrizAprobacionService.CopiasPara(reglas, Gtq, 10m));
    }
}
