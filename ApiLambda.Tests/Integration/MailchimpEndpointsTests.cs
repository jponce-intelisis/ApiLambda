using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Tests.Unit.Mailchimp;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ApiLambda.Tests.Integration;

/// <summary>
/// Se sustituye <see cref="IClienteMailchimp"/> para no depender de Mailchimp.
/// </summary>
public sealed class MailchimpEndpointsTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly Uri RutaEnviar = new("/api/mailchimp/campanas/enviar", UriKind.Relative);

    // Mismos nombres y formato que los parámetros de dbo.CRMMailchimpEnviarCorreo.
    private static object Solicitud(string email = "ana@cliente.com;no-valido;luis@cliente.com") => new
    {
        subject = "Promoción",
        fromName = "Notificaciones CRM",
        replyTo = "avisos@empresa.com",
        email,
        name = "Ana López;X;Luis",
        html = "<h1>Hola</h1>",
        apiKey = "0123456789abcdef0123456789abcdef-us21",
    };

    [Fact]
    public async Task PostEnviar_MailchimpAcepta_Responde200ConLosIdYLosOmitidos()
    {
        var cliente = new ClienteMailchimpFalso();
        using var http = CrearCliente(cliente);

        using var respuesta = await http.PostAsJsonAsync(RutaEnviar, Solicitud());

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(
            """{"estatus":"sent","audienciaId":"aud1","segmentoId":"5001","campanaId":"camp9","contactos":2,"omitidos":[{"email":"no-valido","motivo":"La dirección no es válida."}]}""",
            json.RootElement.GetRawText());
        Assert.Equal(["audiencia", "segmento", "campana", "contenido", "envio"], cliente.Operaciones);
    }

    [Fact]
    public async Task PostEnviar_DatosInvalidos_Responde400ConErroresPorCampo()
    {
        var cliente = new ClienteMailchimpFalso();
        using var http = CrearCliente(cliente);

        using var respuesta = await http.PostAsJsonAsync(RutaEnviar, new { subject = "A", fromName = "B", replyTo = "c@d.com", email = "x", html = "<p/>" });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(["apiKey", "email"], json.RootElement.GetProperty("errors").EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Empty(cliente.Operaciones);
    }

    [Fact]
    public async Task PostEnviar_FallaElEnvio_Responde502ConLaCampanaCreada()
    {
        using var http = CrearCliente(new ClienteMailchimpFalso { Rechazar = "envio", MotivoRechazo = "Your Campaign is not ready to send." });

        using var respuesta = await http.PostAsJsonAsync(RutaEnviar, Solicitud());

        Assert.Equal(HttpStatusCode.BadGateway, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal("Mailchimp no envió la campaña; quedó como borrador: Your Campaign is not ready to send.", json.RootElement.GetProperty("detail").GetString());
        Assert.Equal("""{"segmento":"5001","campana":"camp9"}""", json.RootElement.GetProperty("creados").GetRawText());
    }

    [Fact]
    public async Task PostEnviar_FallaLaAudiencia_Responde502SinCreados()
    {
        using var http = CrearCliente(new ClienteMailchimpFalso { Rechazar = "audiencia", MotivoRechazo = "API key inválida." });

        using var respuesta = await http.PostAsJsonAsync(RutaEnviar, Solicitud());

        Assert.Equal(HttpStatusCode.BadGateway, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal("No se obtuvo la audiencia de Mailchimp: API key inválida.", json.RootElement.GetProperty("detail").GetString());
        Assert.False(json.RootElement.TryGetProperty("creados", out _));
    }

    private HttpClient CrearCliente(IClienteMailchimp cliente) =>
        factory.WithWebHostBuilder(host => host.ConfigureTestServices(services => services.AddSingleton(cliente)))
            .CrearClienteConCredencialesCifradas();
}
