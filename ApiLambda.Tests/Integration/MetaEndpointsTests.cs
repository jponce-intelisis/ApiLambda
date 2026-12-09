using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Tests.Unit.Meta;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ApiLambda.Tests.Integration;

/// <summary>
/// Se sustituye <see cref="IClienteMeta"/> para no depender de Meta.
/// </summary>
public sealed class MetaEndpointsTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly Uri RutaCrear = new("/api/meta/anuncios/crear", UriKind.Relative);
    private static readonly Uri RutaConsultarEstatus = new("/api/meta/anuncios/estatus/consultar", UriKind.Relative);
    private static readonly Uri RutaActualizarEstatus = new("/api/meta/anuncios/estatus/actualizar", UriKind.Relative);
    private static readonly Uri RutaProspectos = new("/api/meta/anuncios/prospectos/consultar", UriKind.Relative);

    [Fact]
    public async Task PostCrear_MetaAcepta_Responde200ConLosIdCreados()
    {
        var cliente = new ClienteMetaFalso();
        using var http = CrearCliente(cliente);

        using var respuesta = await http.PostAsJsonAsync(RutaCrear, SolicitudCrear());

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(
            """{"anuncioId":"500","campanaId":"200","conjuntoId":"300","formularioId":"100","creativoId":"400","imagenHash":"hash-imagen"}""",
            json.RootElement.GetRawText());
        Assert.Equal(6, cliente.Operaciones.Count);
    }

    [Fact]
    public async Task PostCrear_DatosInvalidos_Responde400ConErroresPorCampo()
    {
        var cliente = new ClienteMetaFalso();
        using var http = CrearCliente(cliente);

        using var respuesta = await http.PostAsJsonAsync(RutaCrear, SolicitudCrear() with { PresupuestoDiario = "cien", Imagen = [] });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(["presupuestoDiario", "imagen"], json.RootElement.GetProperty("errors").EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Empty(cliente.Operaciones);
    }

    [Fact]
    public async Task PostCrear_FallaUnPasoIntermedio_Responde502ConLosObjetosCreados()
    {
        using var http = CrearCliente(new ClienteMetaFalso { Rechazar = "creativo", MotivoRechazo = "Imagen rechazada." });

        using var respuesta = await http.PostAsJsonAsync(RutaCrear, SolicitudCrear());

        Assert.Equal(HttpStatusCode.BadGateway, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.StartsWith("No se creó el creativo del anuncio: Imagen rechazada.", json.RootElement.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Equal("""{"formulario":"100","campana":"200","conjunto":"300"}""", json.RootElement.GetProperty("creados").GetRawText());
    }

    [Fact]
    public async Task PostConsultarEstatus_MetaResponde_Responde200ConLaDescripcion()
    {
        using var http = CrearCliente(new ClienteMetaFalso { EstatusEfectivo = "ACTIVE" });

        using var respuesta = await http.PostAsJsonAsync(RutaConsultarEstatus, new { accessToken = "token-meta", anuncioId = "120236", pageId = "721", adAccountId = "131" });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal("""{"anuncioId":"120236","estatus":"ACTIVE","descripcion":"Activa"}""", json.RootElement.GetRawText());
    }

    [Fact]
    public async Task PostActualizarEstatus_MetaRechaza_Responde502SinCreados()
    {
        using var http = CrearCliente(new ClienteMetaFalso { Rechazar = "actualizar", MotivoRechazo = "Sin permiso." });

        using var respuesta = await http.PostAsJsonAsync(RutaActualizarEstatus, new { accessToken = "token-meta", anuncioId = "120236", estatus = "PAUSED" });

        Assert.Equal(HttpStatusCode.BadGateway, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal("Sin permiso.", json.RootElement.GetProperty("detail").GetString());
        Assert.False(json.RootElement.TryGetProperty("creados", out _));
    }

    [Fact]
    public async Task PostConsultarProspectos_ConProspectos_Responde200ConUnElementoPorCampo()
    {
        var cliente = new ClienteMetaFalso
        {
            Prospectos = new ProspectosLeidosMeta("900", [new LeadMeta("L1", "120236", "2025-12-23T10:15:00+0000", "fb", [new("email", ["ana@correo.com"])])], null),
        };
        using var http = CrearCliente(cliente);

        using var respuesta = await http.PostAsJsonAsync(RutaProspectos, new { accessToken = "token-meta", anuncioId = "120236" });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(
            """{"formularioId":"900","totalProspectos":1,"campos":[{"campId":"120236","prospectoId":"L1","fechaCreacion":"2025-12-23T10:15:00+0000","campo":"email","valor":"ana@correo.com","plataforma":"Facebook"}]}""",
            json.RootElement.GetRawText());
    }

    private static Contracts.Meta.CrearAnuncioMetaRequest SolicitudCrear() => CrearAnuncioMetaHandlerTests.SolicitudValida();

    private HttpClient CrearCliente(IClienteMeta cliente) =>
        factory.WithWebHostBuilder(host => host.ConfigureTestServices(services => services.AddSingleton(cliente)))
            .CrearClienteConCredencialesCifradas();
}
