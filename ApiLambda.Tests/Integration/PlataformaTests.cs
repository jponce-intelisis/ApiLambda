using System.Net;
using ApiLambda.Application.Abstracciones;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ApiLambda.Tests.Integration;

/// <summary>
/// Comportamiento transversal del host: Health Checks, errores y OpenAPI.
/// </summary>
public sealed class PlataformaTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task HealthChecks_RespondenHealthy(string ruta)
    {
        using var cliente = factory.CreateClient();

        using var respuesta = await cliente.GetAsync(new Uri(ruta, UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("Healthy", await respuesta.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task RutaInexistente_Responde404ComoProblemDetails()
    {
        using var cliente = factory.CreateClient();

        using var respuesta = await cliente.GetAsync(new Uri("/api/no-existe", UriKind.Relative));

        Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task ExcepcionNoControladaEnProduction_Responde500SinExponerDetalles()
    {
        const string mensajeInterno = "detalle-interno-que-no-debe-salir";
        using var factoryConFallo = factory.WithWebHostBuilder(host =>
        {
            host.UseEnvironment("Production");
            host.ConfigureTestServices(services =>
                services.AddSingleton<IInformacionAplicacion>(new InformacionQueFalla(mensajeInterno)));
        });
        using var cliente = factoryConFallo.CreateClient();

        using var respuesta = await cliente.GetAsync(new Uri("/api/sistema/estado", UriKind.Relative));
        var cuerpo = await respuesta.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(mensajeInterno, cuerpo, StringComparison.Ordinal);
        Assert.Contains("traceId", cuerpo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task OpenApi_PublicaElDocumentoEnDevelopment()
    {
        using var cliente = factory.CreateClient();

        var documento = await cliente.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative));

        Assert.Contains("/api/sistema/estado", documento, StringComparison.Ordinal);
        Assert.Contains("\"version\": \"1.1.1\"", documento, StringComparison.Ordinal);
    }

    private sealed class InformacionQueFalla(string mensaje) : IInformacionAplicacion
    {
        public string Nombre => throw new InvalidOperationException(mensaje);

        public string Version => throw new InvalidOperationException(mensaje);

        public string Entorno => throw new InvalidOperationException(mensaje);
    }
}
