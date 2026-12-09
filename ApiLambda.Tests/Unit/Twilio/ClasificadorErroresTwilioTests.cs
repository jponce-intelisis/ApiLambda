using System.Net;
using ApiLambda.Infrastructure.Twilio;

namespace ApiLambda.Tests.Unit.Twilio;

public sealed class ClasificadorErroresTwilioTests
{
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, """{"code":20003,"message":"Authenticate","status":401}""", "Las credenciales de Twilio no son válidas")]
    [InlineData(HttpStatusCode.NotFound, """{"code":20404,"message":"The requested resource was not found","status":404}""", "La cuenta o el recurso de Twilio no existe (código 20404).")]
    [InlineData(HttpStatusCode.BadRequest, """{"code":21211,"message":"The 'To' number 123 is not a valid phone number.","status":400}""", "El número de destino no es válido (código 21211).")]
    [InlineData(HttpStatusCode.BadRequest, """{"code":21608,"message":"Unverified","status":400}""", "La cuenta de Twilio es de prueba")]
    [InlineData(HttpStatusCode.BadRequest, """{"code":21610,"message":"Attempt to send to unsubscribed recipient","status":400}""", "El destinatario se dio de baja")]
    [InlineData(HttpStatusCode.BadRequest, """{"code":63007,"message":"Twilio could not find a Channel with the specified From address","status":400}""", "El número de origen no está habilitado como remitente de WhatsApp")]
    [InlineData(HttpStatusCode.BadRequest, """{"code":63016,"message":"Failed to send freeform message because you are outside the allowed window.","status":400}""", "Pasaron más de 24 horas")]
    [InlineData(HttpStatusCode.BadRequest, """{"code":21656,"message":"The ContentVariables Parameter is invalid.","status":400}""", "Las variables de la plantilla no son válidas")]
    [InlineData(HttpStatusCode.BadRequest, """{"code":21999,"message":"Something else.","status":400}""", "Something else. (código 21999)")]
    [InlineData(HttpStatusCode.TooManyRequests, "", "Twilio limitó temporalmente")]
    [InlineData(HttpStatusCode.BadGateway, "<html/>", "Twilio no está disponible temporalmente.")]
    [InlineData(HttpStatusCode.BadRequest, "", "Twilio rechazó el mensaje (HTTP 400).")]
    public void Clasificar_SegunElCodigo_DevuelveMensajeParaElUsuario(HttpStatusCode estado, string cuerpo, string esperado)
    {
        Assert.StartsWith(esperado, ClasificadorErroresTwilio.Clasificar(estado, cuerpo), StringComparison.Ordinal);
    }

    [Fact]
    public void ClasificarExcepcion_Timeout_AdvierteQueElMensajePudoEnviarse()
    {
        Assert.Contains("pudo haberse enviado", ClasificadorErroresTwilio.ClasificarExcepcion(new Polly.Timeout.TimeoutRejectedException()), StringComparison.Ordinal);
    }
}
