using System.Net;
using System.Security.Cryptography;
using ApiLambda.Infrastructure.Correo;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace ApiLambda.Tests.Unit.Correo;

public sealed class ClasificadorErroresGmailTests
{
    private const string Usuario = "avisos@empresa.com";

    [Theory]
    [InlineData("unauthorized_client", "Client is unauthorized to retrieve access tokens using this method, or client not authorized for any of the scopes requested.", "delegación de todo el dominio")]
    [InlineData("invalid_grant", "Invalid email or User ID", "no reconoce al usuario 'avisos@empresa.com'")]
    [InlineData("invalid_grant", "Not a valid email or user ID.", "no reconoce al usuario 'avisos@empresa.com'")]
    [InlineData("invalid_grant", "Invalid JWT Signature.", "se eliminó o se desactivó")]
    [InlineData("invalid_grant", "Invalid grant: account not found", "La cuenta de servicio no existe")]
    [InlineData("invalid_grant", "Invalid JWT: Token must be a short-lived token (60 minutes) and in a reasonable timeframe. Check your iat and exp values in the JWT claim.", "reloj del servidor")]
    [InlineData("invalid_client", "The OAuth client was not found.", "no reconoce la cuenta de servicio")]
    public void ClasificarToken_ErrorConocido_DevuelveMensajeEspecifico(string error, string descripcion, string esperado)
    {
        var cuerpo = $$"""{"error":"{{error}}","error_description":"{{descripcion}}"}""";

        var motivo = ClasificadorErroresGmail.ClasificarToken(HttpStatusCode.BadRequest, cuerpo, Usuario);

        Assert.Contains(esperado, motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void ClasificarToken_ErrorDesconocido_IncluyeEstadoErrorYDescripcion()
    {
        var motivo = ClasificadorErroresGmail.ClasificarToken(HttpStatusCode.BadRequest, """{"error":"invalid_request","error_description":"Bad Request"}""", Usuario);

        Assert.Equal("No se pudo obtener acceso a Google Workspace (HTTP 400, invalid_request): Bad Request", motivo);
    }

    [Fact]
    public void ClasificarToken_RespuestaNoJson_DevuelveMensajeGenericoConEstado()
    {
        Assert.Equal("No se pudo obtener acceso a Google Workspace (HTTP 400).", ClasificadorErroresGmail.ClasificarToken(HttpStatusCode.BadRequest, "<html>proxy</html>", Usuario));
        Assert.Contains("no está disponible", ClasificadorErroresGmail.ClasificarToken(HttpStatusCode.BadGateway, null, Usuario), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "invalidArgument", "Invalid To header", "dirección de destino")]
    [InlineData(HttpStatusCode.Forbidden, "accessNotConfigured", "Gmail API has not been used in project 123 before or it is disabled.", "API de Gmail no está habilitada")]
    [InlineData(HttpStatusCode.BadRequest, "failedPrecondition", "Mail service not enabled", "no tiene Gmail habilitado")]
    [InlineData(HttpStatusCode.Forbidden, "insufficientPermissions", "Request had insufficient authentication scopes.", "alcance gmail.send")]
    [InlineData(HttpStatusCode.TooManyRequests, "userRateLimitExceeded", "User-rate limit exceeded", "límite de envíos")]
    [InlineData(HttpStatusCode.Forbidden, "dailyLimitExceeded", "Daily Limit Exceeded", "límite de envíos")]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, "uploadTooLarge", "Media is too large", "Reduzca los adjuntos")]
    [InlineData(HttpStatusCode.Unauthorized, "authError", "Invalid Credentials", "no aceptó el token")]
    [InlineData(HttpStatusCode.Forbidden, "forbidden", "Delegation denied for avisos@empresa.com", "Google no permite enviar como 'avisos@empresa.com': Delegation denied")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "backendError", "Backend Error", "pudo no haberse enviado")]
    public void ClasificarEnvio_ErrorConocido_DevuelveMensajeEspecifico(HttpStatusCode estado, string razon, string mensaje, string esperado)
    {
        var cuerpo = $$$"""{"error":{"code":{{{(int)estado}}},"message":"{{{mensaje}}}","errors":[{"message":"{{{mensaje}}}","domain":"global","reason":"{{{razon}}}"}]}}""";

        var motivo = ClasificadorErroresGmail.ClasificarEnvio(estado, cuerpo, Usuario);

        Assert.Contains(esperado, motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void ClasificarEnvio_ServicioDeshabilitadoEnDetails_LoDetecta()
    {
        const string Cuerpo = """{"error":{"code":403,"message":"Access denied.","status":"PERMISSION_DENIED","details":[{"@type":"type.googleapis.com/google.rpc.ErrorInfo","reason":"SERVICE_DISABLED"}]}}""";

        Assert.Contains("API de Gmail no está habilitada", ClasificadorErroresGmail.ClasificarEnvio(HttpStatusCode.Forbidden, Cuerpo, Usuario), StringComparison.Ordinal);
    }

    [Fact]
    public void ClasificarEnvio_ErrorDesconocido_IncluyeEstadoRazonYMensaje()
    {
        var motivo = ClasificadorErroresGmail.ClasificarEnvio(HttpStatusCode.BadRequest, """{"error":{"code":400,"message":"Algo raro","errors":[{"reason":"rareza"}]}}""", Usuario);

        Assert.Equal("Gmail rechazó el correo (HTTP 400, rareza): Algo raro", motivo);
    }

    [Fact]
    public void ClasificarExcepcion_TiposConocidos_DevuelveMensajesDistintos()
    {
        Exception[] excepciones = [new TimeoutRejectedException(), new BrokenCircuitException(), new HttpRequestException(), new CryptographicException(), new InvalidOperationException()];

        var motivos = excepciones.Select(ClasificadorErroresGmail.ClasificarExcepcion).ToArray();

        Assert.Equal(motivos.Length, motivos.Distinct().Count());
        Assert.Contains("pudo haberse enviado", motivos[0], StringComparison.Ordinal);
    }
}
