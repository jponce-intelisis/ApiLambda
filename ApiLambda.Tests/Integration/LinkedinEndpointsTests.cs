using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Tests.Unit.Linkedin;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ApiLambda.Tests.Integration;

/// <summary>
/// Se sustituye <see cref="IClienteLinkedin"/> para no depender de LinkedIn.
/// </summary>
public sealed class LinkedinEndpointsTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly Uri RutaCrear = new("/api/linkedin/campanas/crear", UriKind.Relative);
    private static readonly Uri RutaCambiar = new("/api/linkedin/campanas/estado/cambiar", UriKind.Relative);
    private static readonly Uri RutaConsultar = new("/api/linkedin/campanas/estado/consultar", UriKind.Relative);

    [Fact]
    public async Task PostCrear_LinkedinAcepta_Responde200ConLoCreado()
    {
        var cliente = new ClienteLinkedinFalso();
        using var http = CrearCliente(cliente);

        // Las imágenes viajan en Base64, como un byte[] de System.Text.Json; la fecha de fin debe ser futura.
        using var respuesta = await http.PostAsJsonAsync(RutaCrear, SolicitudCrear());

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        var raiz = json.RootElement;
        Assert.Equal("929623786", raiz.GetProperty("idCampania").GetString());
        Assert.Equal("urn:li:sponsoredCreative:888", raiz.GetProperty("creativeUrn").GetString());
        Assert.Equal("ACTIVE", raiz.GetProperty("estado").GetString());
        Assert.Equal(["urn:li:image:I1"], raiz.GetProperty("imagenes").EnumerateArray().Select(i => i.GetString()));
        Assert.Equal(9, cliente.Operaciones.Count);
    }

    [Fact]
    public async Task PostCrear_DatosInvalidos_Responde400ConErroresPorCampo()
    {
        var cliente = new ClienteLinkedinFalso();
        using var http = CrearCliente(cliente);

        using var respuesta = await http.PostAsJsonAsync(RutaCrear, SolicitudCrear() with { Imagen1 = null, UrlDestino = "no-es-url" });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(["imagen1", "urlDestino"], json.RootElement.GetProperty("errors").EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Empty(cliente.Operaciones);
    }

    [Fact]
    public async Task PostCrear_FallaElPost_Responde502ConLosObjetosCreados()
    {
        using var http = CrearCliente(new ClienteLinkedinFalso { Rechazar = "post", MotivoRechazo = "La página no admite anuncios." });

        using var respuesta = await http.PostAsJsonAsync(RutaCrear, SolicitudCrear());

        Assert.Equal(HttpStatusCode.BadGateway, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal("LinkedIn no completó la operación.", json.RootElement.GetProperty("title").GetString());
        Assert.StartsWith("No se creó el post patrocinado: La página no admite anuncios.", json.RootElement.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal(
            """{"formulario":"urn:li:adForm:100","grupoCampanas":"urn:li:sponsoredCampaignGroup:700","campana":"urn:li:sponsoredCampaign:929623786"}""",
            json.RootElement.GetProperty("creados").GetRawText());
    }

    [Fact]
    public async Task PostCambiarEstado_Pausar_Responde200ConLaBitacora()
    {
        var cliente = new ClienteLinkedinFalso
        {
            Campana = ClienteLinkedinFalso.CampanaDePrueba("ACTIVE"),
            CampanaReleida = ClienteLinkedinFalso.CampanaDePrueba("PAUSED"),
        };
        using var http = CrearCliente(cliente);

        using var respuesta = await http.PostAsJsonAsync(RutaCambiar, EstadoPublicidadLinkedinHandlersTests.Solicitud(activar: false));

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal("ACTIVE", json.RootElement.GetProperty("estadoAnterior").GetString());
        Assert.Equal("PAUSED", json.RootElement.GetProperty("estadoNuevo").GetString());
        Assert.False(json.RootElement.GetProperty("sinCambios").GetBoolean());
        Assert.NotEmpty(json.RootElement.GetProperty("bitacora").EnumerateArray());
    }

    [Fact]
    public async Task PostCambiarEstado_CampanaFinalizada_Responde502SinCreados()
    {
        using var http = CrearCliente(new ClienteLinkedinFalso { Campana = ClienteLinkedinFalso.CampanaDePrueba("COMPLETED") });

        using var respuesta = await http.PostAsJsonAsync(RutaCambiar, EstadoPublicidadLinkedinHandlersTests.Solicitud(activar: true));

        Assert.Equal(HttpStatusCode.BadGateway, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal("La campaña está en estado COMPLETED y ya no puede activarse.", json.RootElement.GetProperty("detail").GetString());
        Assert.False(json.RootElement.TryGetProperty("creados", out _));
    }

    [Fact]
    public async Task PostConsultarEstado_LinkedinResponde_Responde200EnEspanol()
    {
        using var http = CrearCliente(new ClienteLinkedinFalso { Campana = ClienteLinkedinFalso.CampanaDePrueba("PAUSED") });

        using var respuesta = await http.PostAsJsonAsync(RutaConsultar, EstadoPublicidadLinkedinHandlersTests.SolicitudConsulta());

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal("Pausada", json.RootElement.GetProperty("estado").GetString());
        Assert.Equal("No se publica (Pausada)", json.RootElement.GetProperty("entrega").GetString());
        Assert.Equal("PAUSED", json.RootElement.GetProperty("codigoEstado").GetString());
        Assert.Equal("2026-12-31T00:00:00Z", json.RootElement.GetProperty("fechaFin").GetString());
    }

    [Fact]
    public async Task PostConsultarEstado_SinCredenciales_Responde400()
    {
        using var http = CrearCliente(new ClienteLinkedinFalso());

        using var respuesta = await http.PostAsJsonAsync(RutaConsultar, new { accountId = "1", campaignUrn = "2" });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    /// <summary>La fecha de fin se calcula desde hoy porque la API usa el reloj real.</summary>
    private static Contracts.Linkedin.CrearPublicidadLinkedinRequest SolicitudCrear()
    {
        var hoy = DateTime.UtcNow.Date;
        return CrearPublicidadLinkedinHandlerTests.SolicitudValida() with { FechaInicio = hoy.AddDays(1), FechaFin = hoy.AddDays(31) };
    }

    private HttpClient CrearCliente(IClienteLinkedin cliente) =>
        factory.WithWebHostBuilder(host => host.ConfigureTestServices(services => services.AddSingleton(cliente)))
            .CrearClienteConCredencialesCifradas();
}
