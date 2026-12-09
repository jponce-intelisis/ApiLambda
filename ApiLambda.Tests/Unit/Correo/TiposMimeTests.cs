using ApiLambda.Infrastructure.Correo;

namespace ApiLambda.Tests.Unit.Correo;

public sealed class TiposMimeTests
{
    [Theory]
    [InlineData("reporte.pdf", "application/pdf")]
    [InlineData("REPORTE.PDF", "application/pdf")]
    [InlineData("datos.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet")]
    [InlineData("audio.aac", "audio/aac")]
    [InlineData("sin-extension", TiposMime.PorDefecto)]
    [InlineData("archivo.desconocida", TiposMime.PorDefecto)]
    public void Obtener_SegunLaExtension_DevuelveElTipoMime(string nombre, string esperado)
    {
        Assert.Equal(esperado, TiposMime.Obtener(nombre));
    }
}
