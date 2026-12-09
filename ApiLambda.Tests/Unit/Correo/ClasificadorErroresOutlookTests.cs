using System.Net;
using ApiLambda.Infrastructure.Correo;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace ApiLambda.Tests.Unit.Correo;

public sealed class ClasificadorErroresOutlookTests
{
    private const string Remitente = "avisos@empresa.com";

    [Theory]
    [InlineData("invalid_client", "AADSTS7000215: Invalid client secret provided.", "client secret no es válido")]
    [InlineData("invalid_client", "AADSTS7000222: The provided client secret keys for app are expired.", "caducó")]
    [InlineData("unauthorized_client", "AADSTS700016: Application with identifier 'x' was not found in the directory.", "no corresponde a ninguna aplicación")]
    [InlineData("invalid_request", "AADSTS90002: Tenant 'x' not found.", "El tenant no existe")]
    [InlineData("invalid_request", "AADSTS900023: Specified tenant identifier 'x' is neither a valid DNS name, nor a valid external domain.", "El tenant no existe")]
    [InlineData("invalid_scope", "AADSTS1002012: The provided value for scope is not valid.", "acceso a Microsoft Graph")]
    public void ClasificarToken_ErrorConocido_DevuelveMensajeEspecificoConElCodigo(string error, string descripcion, string esperado)
    {
        var cuerpo = $$"""{"error":"{{error}}","error_description":"{{descripcion}}"}""";

        var motivo = ClasificadorErroresOutlook.ClasificarToken(HttpStatusCode.BadRequest, cuerpo);

        Assert.Contains(esperado, motivo, StringComparison.Ordinal);
        Assert.Contains(descripcion[..descripcion.IndexOf(':', StringComparison.Ordinal)], motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void ClasificarToken_RespuestaNoJson_DevuelveMensajeGenericoConEstado()
    {
        var motivo = ClasificadorErroresOutlook.ClasificarToken(HttpStatusCode.BadGateway, "<html>proxy</html>");

        Assert.Equal("No se pudo obtener acceso a Microsoft 365 (HTTP 502).", motivo);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, "ErrorInvalidRecipients", "dirección de destino")]
    [InlineData(HttpStatusCode.NotFound, "ErrorInvalidUser", "No existe un buzón 'avisos@empresa.com'")]
    [InlineData(HttpStatusCode.NotFound, "MailboxNotEnabledForRESTAPI", "Exchange Online")]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, null, "tamaño")]
    [InlineData(HttpStatusCode.Forbidden, "ErrorAccessDenied", "permiso de aplicación Mail.Send")]
    [InlineData(HttpStatusCode.Unauthorized, "InvalidAuthenticationToken", "no aceptó el token")]
    [InlineData(HttpStatusCode.TooManyRequests, "ApplicationThrottled", "limitó temporalmente")]
    [InlineData(HttpStatusCode.ServiceUnavailable, null, "no está disponible")]
    public void ClasificarEnvio_ErrorConocido_DevuelveMensajeEspecifico(HttpStatusCode estado, string? codigo, string esperado)
    {
        var cuerpo = codigo is null ? null : $$$"""{"error":{"code":"{{{codigo}}}","message":"detalle"}}""";

        Assert.Contains(esperado, ClasificadorErroresOutlook.ClasificarEnvio(estado, cuerpo, Remitente), StringComparison.Ordinal);
    }

    [Fact]
    public void ClasificarEnvio_ErrorDesconocido_IncluyeCodigoYMensajeDeGraph()
    {
        var motivo = ClasificadorErroresOutlook.ClasificarEnvio(HttpStatusCode.BadRequest, """{"error":{"code":"ErrorInvalidParameter","message":"Parameter is invalid."}}""", Remitente);

        Assert.Equal("Microsoft rechazó el correo (HTTP 400, ErrorInvalidParameter): Parameter is invalid.", motivo);
    }

    [Fact]
    public void ClasificarExcepcion_DistingueTimeoutCircuitoYConexion()
    {
        Assert.Contains("pudo haberse enviado", ClasificadorErroresOutlook.ClasificarExcepcion(new TimeoutRejectedException()), StringComparison.Ordinal);
        Assert.Contains("falla repetidamente", ClasificadorErroresOutlook.ClasificarExcepcion(new BrokenCircuitException()), StringComparison.Ordinal);
        Assert.Contains("No se pudo conectar", ClasificadorErroresOutlook.ClasificarExcepcion(new HttpRequestException()), StringComparison.Ordinal);
    }
}
