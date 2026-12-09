using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Tests.Unit.Twilio;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ApiLambda.Tests.Integration;

/// <summary>
/// Se sustituye <see cref="IClienteTwilio"/> para no depender de Twilio.
/// </summary>
public sealed class TwilioEndpointsTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly Uri RutaSms = new("/api/twilio/sms/enviar", UriKind.Relative);
    private static readonly Uri RutaWhatsapp = new("/api/twilio/whatsapp/enviar", UriKind.Relative);
    private static readonly Uri RutaPlantilla = new("/api/twilio/whatsapp/plantilla/enviar", UriKind.Relative);

    [Fact]
    public async Task PostSms_TwilioAcepta_Responde200ConElMensaje()
    {
        using var http = CrearCliente(new ClienteTwilioFalso());

        // Mismos nombres que los parámetros de dbo.CRMTwilioEnviarSms.
        using var respuesta = await http.PostAsJsonAsync(RutaSms, new
        {
            accountSid = TwilioHandlersTests.AccountSid,
            authToken = TwilioHandlersTests.AuthToken,
            fromNumber = "+14155238886",
            to = "+5215512345678",
            message = "Hola",
        });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(
            """{"sid":"SM123","estatus":"queued","para":"+5215512345678","de":"+14155238886","fechaCreacion":"Tue, 10 Nov 2026 18:00:00 +0000"}""",
            json.RootElement.GetRawText());
    }

    [Fact]
    public async Task PostWhatsapp_DatosInvalidos_Responde400ConErroresPorCampo()
    {
        var cliente = new ClienteTwilioFalso();
        using var http = CrearCliente(cliente);

        using var respuesta = await http.PostAsJsonAsync(RutaWhatsapp, new
        {
            accountSid = TwilioHandlersTests.AccountSid,
            authToken = TwilioHandlersTests.AuthToken,
            fromNumber = "+14155238886",
            to = "5512345678",
            mediaUrls = "https://x.mx/a.exe",
        });

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal(["to", "mediaUrls"], json.RootElement.GetProperty("errors").EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Empty(cliente.Enviados);
    }

    [Fact]
    public async Task PostPlantilla_TwilioRechaza_Responde502ConElMotivo()
    {
        using var http = CrearCliente(new ClienteTwilioFalso { MotivoRechazo = "Las variables de la plantilla no son válidas." });

        using var respuesta = await http.PostAsJsonAsync(RutaPlantilla, new
        {
            accountSid = TwilioHandlersTests.AccountSid,
            authToken = TwilioHandlersTests.AuthToken,
            fromNumber = "+14155238886",
            to = "5512345678",
            contentSid = TwilioHandlersTests.ContentSid,
            variablesJson = """{"1":"Alfredo"}""",
        });

        Assert.Equal(HttpStatusCode.BadGateway, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal("Las variables de la plantilla no son válidas.", json.RootElement.GetProperty("detail").GetString());
    }

    private HttpClient CrearCliente(IClienteTwilio cliente) =>
        factory.WithWebHostBuilder(host => host.ConfigureTestServices(services => services.AddSingleton(cliente)))
            .CrearClienteConCredencialesCifradas();
}
