using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Tests.Unit.Correo;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ApiLambda.Tests.Integration;

/// <summary>
/// Se sustituye <see cref="IClienteGmail"/> para no depender de Google.
/// </summary>
public sealed class CorreoGmailEndpointsTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly Uri Ruta = new("/api/correo/gmail/enviar", UriKind.Relative);

    [Fact]
    public async Task PostEnviarGmail_GoogleAcepta_Responde200ConElContratoEsperado()
    {
        var cliente = new ClienteFalso(motivo: null);
        using var http = CrearCliente(cliente);

        using var respuesta = await http.PostAsJsonAsync(Ruta, new
        {
            cuentaServicio = CuentaServicioDePrueba.Json(),
            usuario = "avisos@empresa.com",
            para = new List<string> { "uno@cliente.com;dos@cliente.com" },
            asunto = "Prueba",
            cuerpo = "<p>Hola</p>",
            adjuntos = new[] { new { nombre = (string?)null, contenido = Convert.ToBase64String("%PDF-1.7"u8) } },
        });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(["destinatarios", "fechaEnvioUtc"], json.RootElement.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal(2, json.RootElement.GetProperty("destinatarios").GetInt32());

        var mensaje = Assert.Single(cliente.Mensajes);
        Assert.Equal("avisos@empresa.com", mensaje.Remitente);
        Assert.Equal("Adjunto_1.pdf", Assert.Single(mensaje.Adjuntos).Nombre);
    }

    [Fact]
    public async Task PostEnviarGmail_DatosInvalidos_Responde400ConErroresPorCampo()
    {
        var cliente = new ClienteFalso(motivo: null);
        using var http = CrearCliente(cliente);

        using var respuesta = await http.PostAsJsonAsync(Ruta, new { cuentaServicio = "", usuario = "", para = Array.Empty<string>() });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        var errores = json.RootElement.GetProperty("errors");
        Assert.Equal(["cuentaServicio", "usuario", "para"], errores.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Empty(cliente.Mensajes);
    }

    [Fact]
    public async Task PostEnviarGmail_GoogleRechaza_Responde502ConElMotivoEnDetail()
    {
        const string motivo = "El usuario 'avisos@empresa.com' no tiene Gmail habilitado en Google Workspace.";
        using var http = CrearCliente(new ClienteFalso(motivo));

        using var respuesta = await http.PostAsJsonAsync(Ruta, new
        {
            cuentaServicio = CuentaServicioDePrueba.Json(),
            usuario = "avisos@empresa.com",
            para = new List<string> { "destino@cliente.com" },
        });

        Assert.Equal(HttpStatusCode.BadGateway, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(motivo, json.RootElement.GetProperty("detail").GetString());
    }

    private HttpClient CrearCliente(IClienteGmail cliente) =>
        factory.WithWebHostBuilder(host => host.ConfigureTestServices(services => services.AddSingleton(cliente)))
            .CrearClienteConCredencialesCifradas();

    private sealed class ClienteFalso(string? motivo) : IClienteGmail
    {
        public List<MensajeGmail> Mensajes { get; } = [];

        public Task<AccesoGmail> ObtenerAccesoAsync(CuentaServicioGmail cuenta, string usuario, CancellationToken cancellationToken) =>
            Task.FromResult(new AccesoGmail("token-de-prueba", null));

        public Task<string?> EnviarAsync(string tokenAcceso, MensajeGmail mensaje, CancellationToken cancellationToken)
        {
            Mensajes.Add(mensaje);
            return Task.FromResult(motivo);
        }
    }
}
