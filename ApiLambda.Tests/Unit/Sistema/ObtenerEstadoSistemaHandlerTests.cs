using ApiLambda.Application.Abstracciones;
using ApiLambda.Application.Sistema.ObtenerEstado;
using ApiLambda.Contracts.Sistema;
using Microsoft.Extensions.Time.Testing;

namespace ApiLambda.Tests.Unit.Sistema;

public sealed class ObtenerEstadoSistemaHandlerTests
{
    [Fact]
    public void Handle_DevuelveInformacionDeLaAplicacionYFechaDelReloj()
    {
        var ahora = new DateTimeOffset(2026, 10, 13, 12, 0, 0, TimeSpan.Zero);
        var handler = new ObtenerEstadoSistemaHandler(
            new InformacionFija("ApiLambda", "1.1.1", "Production"),
            new FakeTimeProvider(ahora));

        var estado = handler.Handle();

        Assert.Equal("ApiLambda", estado.Nombre);
        Assert.Equal("1.1.1", estado.Version);
        Assert.Equal(EstatusSistema.Online, estado.Estatus);
        Assert.Equal("Production", estado.Entorno);
        Assert.Equal(ahora.UtcDateTime, estado.FechaUtc);
        Assert.Equal(DateTimeKind.Utc, estado.FechaUtc.Kind);
    }

    private sealed record InformacionFija(string Nombre, string Version, string Entorno) : IInformacionAplicacion;
}
