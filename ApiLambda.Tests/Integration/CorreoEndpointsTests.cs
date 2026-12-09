using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Correo;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ApiLambda.Tests.Integration;

/// <summary>
/// Se sustituye <see cref="IEnviadorCorreo"/> para no depender de un servidor SMTP real.
/// </summary>
public sealed class CorreoEndpointsTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly Uri Ruta = new("/api/correo/enviar", UriKind.Relative);

    [Fact]
    public async Task PostEnviar_ServidorAcepta_Responde200ConElContratoEsperado()
    {
        var enviador = new EnviadorFalso(motivo: null);
        using var cliente = CrearCliente(enviador);

        using var respuesta = await cliente.PostAsJsonAsync(Ruta, new
        {
            servidor = "smtp.empresa.com",
            usuario = "cuenta@empresa.com",
            contrasena = "secreto-de-prueba",
            para = new List<string> { "uno@cliente.com;dos@cliente.com" },
            asunto = "Prueba",
            cuerpo = "<p>Hola</p>",
            adjuntos = new[] { new { nombre = "nota.txt", contenido = Convert.ToBase64String("hola"u8) } },
        });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(["destinatarios", "fechaEnvioUtc"], json.RootElement.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal(2, json.RootElement.GetProperty("destinatarios").GetInt32());

        var mensaje = Assert.Single(enviador.Mensajes);
        Assert.Equal(587, mensaje.Puerto);
        Assert.Equal("hola"u8.ToArray(), Assert.Single(mensaje.Adjuntos).Contenido);
    }

    [Fact]
    public async Task PostEnviar_DatosInvalidos_Responde400ConErroresPorCampo()
    {
        var enviador = new EnviadorFalso(motivo: null);
        using var cliente = CrearCliente(enviador);

        using var respuesta = await cliente.PostAsJsonAsync(Ruta, new { servidor = "smtp.empresa.com", usuario = "cuenta@empresa.com" });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        var errores = json.RootElement.GetProperty("errors");
        Assert.True(errores.TryGetProperty("contrasena", out _));
        Assert.True(errores.TryGetProperty("para", out _));
        Assert.Empty(enviador.Mensajes);
    }

    [Fact]
    public async Task PostEnviar_ServidorRechaza_Responde502ConElMotivoEnDetail()
    {
        const string motivo = "La dirección de destino no existe. Verifique que esté bien escrita.";
        using var cliente = CrearCliente(new EnviadorFalso(motivo));

        using var respuesta = await cliente.PostAsJsonAsync(Ruta, new EnviarCorreoRequest(
            Servidor: "smtp.empresa.com",
            Usuario: "cuenta@empresa.com",
            Contrasena: "secreto-de-prueba",
            Para: ["destino@cliente.com"]));

        Assert.Equal(HttpStatusCode.BadGateway, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(motivo, json.RootElement.GetProperty("detail").GetString());
        Assert.True(json.RootElement.TryGetProperty("traceId", out _));
    }

    [Fact]
    public async Task OpenApi_DocumentaElEndpointDeCorreo()
    {
        using var cliente = factory.CreateClient();

        var documento = await cliente.GetStringAsync(new Uri("/openapi/v1.json", UriKind.Relative));

        Assert.Contains("/api/correo/enviar", documento, StringComparison.Ordinal);
        Assert.Contains("\"502\"", documento, StringComparison.Ordinal);
    }

    private HttpClient CrearCliente(IEnviadorCorreo enviador) =>
        factory.WithWebHostBuilder(host => host.ConfigureTestServices(services => services.AddSingleton(enviador)))
            .CrearClienteConCredencialesCifradas();

    private sealed class EnviadorFalso(string? motivo) : IEnviadorCorreo
    {
        public List<MensajeCorreo> Mensajes { get; } = [];

        public Task<string?> EnviarAsync(MensajeCorreo mensaje, CancellationToken cancellationToken)
        {
            Mensajes.Add(mensaje);
            return Task.FromResult(motivo);
        }
    }
}
