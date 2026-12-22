using SAEOrderAuthorizations.Web.Services;
using Xunit;

namespace SAEOrderAuthorizations.Tests;

// Montos de SAE: se guardan en la moneda principal; el documento trae su TIPCAMB.
public class MonedaDocumentoTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(0.0)]
    [InlineData(-1.0)]
    public void SinTipoDeCambioValidoNoConvierte(double? tipoCambio)
    {
        Assert.Equal(800, Monto.EnMonedaDocumento(800, tipoCambio));
    }

    [Fact]
    public void DividePorElTipoDeCambioDelDocumento()
    {
        // Caso real de SAE 01: IMP0000000795 guarda 2332.08 en GTQ con TIPCAMB 8.0.
        Assert.Equal(291.51, Monto.EnMonedaDocumento(2332.08, 8.0), 2);
    }

    [Fact]
    public void MonedaPrincipalConTipoUnoNoCambia()
    {
        Assert.Equal(2250, Monto.EnMonedaDocumento(2250, 1.0));
    }

    [Fact]
    public void FormatoIncluyeLaClaveDeMoneda()
    {
        Assert.Equal($"USD {291.5:N2}", Monto.Formato(291.5, "USD"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void FormatoSinMonedaSoloMuestraElMonto(string? moneda)
    {
        Assert.Equal(291.5.ToString("N2"), Monto.Formato(291.5, moneda));
    }
}
