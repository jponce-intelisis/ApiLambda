using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ApiLambda.Application.Abstracciones;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ApiLambda.Tests.Integration;

/// <summary>
/// Se sustituye <see cref="IClienteOutlook"/> para no depender de Microsoft Entra ID ni de Graph.
/// </summary>
public sealed class CorreoOutlookEndpointsTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly Uri Ruta = new("/api/correo/outlook/enviar", UriKind.Relative);

    [Fact]
    public async Task PostEnviarOutlook_MicrosoftAcepta_Responde200ConElContratoEsperado()
    {
        var cliente = new ClienteFalso(motivo: null);
        using var http = CrearCliente(cliente);

        using var respuesta = await http.PostAsJsonAsync(Ruta, new
        {
            tenantId = "contoso.onmicrosoft.com",
            clientId = "00000000-0000-0000-0000-000000000001",
            clientSecret = "secreto-de-prueba",
            remitente = "avisos@empresa.com",
            para = new List<string> { "uno@cliente.com;dos@cliente.com" },
            asunto = "Prueba",
            cuerpo = "<p>Hola</p>",
            adjuntos = new[] { new { nombre = "nota.txt", contenido = Convert.ToBase64String("hola"u8) } },
        });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(["destinatarios", "fechaEnvioUtc"], json.RootElement.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal(2, json.RootElement.GetProperty("destinatarios").GetInt32());

        var mensaje = Assert.Single(cliente.Mensajes);
        Assert.Equal("avisos@empresa.com", mensaje.Remitente);
        Assert.Equal("hola"u8.ToArray(), Assert.Single(mensaje.Adjuntos).Contenido);
    }

    [Fact]
    public async Task PostEnviarOutlook_DatosInvalidos_Responde400ConErroresPorCampo()
    {
        var cliente = new ClienteFalso(motivo: null);
        using var http = CrearCliente(cliente);

        using var respuesta = await http.PostAsJsonAsync(Ruta, new { tenantId = "", clientId = "x", clientSecret = "", remitente = "", para = Array.Empty<string>() });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        var errores = json.RootElement.GetProperty("errors");
        Assert.Equal(["tenantId", "clientId", "clientSecret", "remitente", "para"], errores.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Empty(cliente.Mensajes);
    }

    [Fact]
    public async Task PostEnviarOutlook_MicrosoftRechaza_Responde502ConElMotivoEnDetail()
    {
        const string motivo = "No existe un buzón 'avisos@empresa.com' en el tenant. Verifique la dirección del remitente.";
        using var http = CrearCliente(new ClienteFalso(motivo));

        using var respuesta = await http.PostAsJsonAsync(Ruta, new
        {
            tenantId = "contoso.onmicrosoft.com",
            clientId = "00000000-0000-0000-0000-000000000001",
            clientSecret = "secreto-de-prueba",
            remitente = "avisos@empresa.com",
            para = new List<string> { "destino@cliente.com" },
        });

        Assert.Equal(HttpStatusCode.BadGateway, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(motivo, json.RootElement.GetProperty("detail").GetString());
    }

    private HttpClient CrearCliente(IClienteOutlook cliente) =>
        factory.WithWebHostBuilder(host => host.ConfigureTestServices(services => services.AddSingleton(cliente)))
            .CrearClienteConCredencialesCifradas();

    private sealed class ClienteFalso(string? motivo) : IClienteOutlook
    {
        public List<MensajeOutlook> Mensajes { get; } = [];

        public Task<AccesoOutlook> ObtenerAccesoAsync(CredencialesOutlook credenciales, CancellationToken cancellationToken) =>
            Task.FromResult(new AccesoOutlook("token-de-prueba", null));

        public Task<string?> EnviarAsync(string tokenAcceso, MensajeOutlook mensaje, CancellationToken cancellationToken)
        {
            Mensajes.Add(mensaje);
            return Task.FromResult(motivo);
        }
    }
}
