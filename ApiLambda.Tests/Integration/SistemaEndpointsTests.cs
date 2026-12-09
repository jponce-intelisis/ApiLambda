using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ApiLambda.Contracts.Sistema;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ApiLambda.Tests.Integration;

public sealed class SistemaEndpointsTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    [Fact]
    public async Task GetEstado_Responde200ConElContratoEsperado()
    {
        using var cliente = factory.CreateClient();
        var antes = DateTime.UtcNow;

        using var respuesta = await cliente.GetAsync(new Uri("/api/sistema/estado", UriKind.Relative));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("application/json", respuesta.Content.Headers.ContentType?.MediaType);

        // Se valida el JSON crudo para fijar los nombres de propiedad del contrato público.
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        var raiz = json.RootElement;
        Assert.Equal(
            ["nombre", "version", "estatus", "entorno", "fechaUtc"],
            raiz.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal("ApiLambda", raiz.GetProperty("nombre").GetString());
        Assert.Equal("1.1.1", raiz.GetProperty("version").GetString());
        Assert.Equal(EstatusSistema.Online, raiz.GetProperty("estatus").GetString());
        Assert.Equal("Development", raiz.GetProperty("entorno").GetString());
        Assert.EndsWith("Z", raiz.GetProperty("fechaUtc").GetString(), StringComparison.Ordinal);

        var fecha = raiz.GetProperty("fechaUtc").GetDateTime();
        Assert.InRange(fecha, antes.AddSeconds(-1), DateTime.UtcNow.AddSeconds(1));
    }

    [Fact]
    public async Task GetEstado_SeDeserializaEnElContratoCompartido()
    {
        using var cliente = factory.CreateClient();

        var estado = await cliente.GetFromJsonAsync<EstadoSistemaResponse>(new Uri("/api/sistema/estado", UriKind.Relative));

        Assert.NotNull(estado);
        Assert.Equal("1.1.1", estado.Version);
    }
}
