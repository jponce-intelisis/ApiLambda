using System.Net;
using ApiLambda.Infrastructure.Mailchimp;

namespace ApiLambda.Tests.Unit.Mailchimp;

public sealed class ClasificadorErroresMailchimpTests
{
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, """{"title":"API Key Invalid","status":401,"detail":"Your API key may be invalid."}""", "La API key de Mailchimp no es válida")]
    [InlineData(HttpStatusCode.Forbidden, """{"title":"User Disabled","status":403,"detail":"This account has been disabled."}""", "La cuenta de Mailchimp está deshabilitada.")]
    [InlineData(HttpStatusCode.Forbidden, """{"title":"Forbidden","status":403,"detail":"You don't have permission."}""", "La API key de Mailchimp no tiene permiso para esta operación (Forbidden). You don't have permission.")]
    [InlineData(HttpStatusCode.NotFound, """{"title":"Resource Not Found","status":404,"detail":"The requested resource could not be found."}""", "El recurso no existe en la cuenta de Mailchimp (Resource Not Found). The requested resource could not be found.")]
    [InlineData(HttpStatusCode.TooManyRequests, """{"title":"Too Many Requests","status":429}""", "Mailchimp limitó temporalmente")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "<html>down</html>", "Mailchimp no está disponible temporalmente.")]
    [InlineData(HttpStatusCode.BadRequest, """{"title":"Member In Compliance State","status":400,"detail":"ana@cliente.com is already a list member in compliance state."}""", "El contacto se dio de baja, rebotó o marcó un correo como spam")]
    [InlineData(HttpStatusCode.BadRequest, """{"title":"Forgotten Email Not Subscribed","status":400,"detail":"x"}""", "El contacto pidió que se borraran sus datos")]
    [InlineData(HttpStatusCode.BadRequest, """{"title":"Invalid Resource","status":400,"detail":"ana@test.com looks fake or invalid, please enter a real email address."}""", "ana@test.com looks fake or invalid, please enter a real email address. (Invalid Resource)")]
    [InlineData(HttpStatusCode.BadRequest, """{"title":"Invalid Resource","status":400,"detail":"Your merge fields were invalid.","errors":[{"field":"FNAME","message":"Please enter a value"}]}""", "Your merge fields were invalid. FNAME: Please enter a value (Invalid Resource)")]
    [InlineData(HttpStatusCode.BadRequest, "", "Mailchimp rechazó la solicitud (HTTP 400).")]
    public void Clasificar_SegunEstadoYTitulo_DevuelveMensajeParaElUsuario(HttpStatusCode estado, string cuerpo, string esperado)
    {
        Assert.StartsWith(esperado, ClasificadorErroresMailchimp.Clasificar(estado, cuerpo), StringComparison.Ordinal);
    }

    [Fact]
    public void ClasificarExcepcion_Timeout_AdvierteQueLaOperacionPudoCompletarse()
    {
        var mensaje = ClasificadorErroresMailchimp.ClasificarExcepcion(new Polly.Timeout.TimeoutRejectedException());

        Assert.Contains("pudo haberse completado", mensaje, StringComparison.Ordinal);
    }

    [Fact]
    public void ClasificarExcepcion_SinConexion_MencionaElCentroDeDatos()
    {
        var mensaje = ClasificadorErroresMailchimp.ClasificarExcepcion(new HttpRequestException("No such host is known."));

        Assert.Contains("centro de datos", mensaje, StringComparison.Ordinal);
    }
}
