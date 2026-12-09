using System.Net;
using System.Text.Json;

namespace ApiLambda.Infrastructure.Correo;

/// <summary>
/// Traduce las respuestas de error de Microsoft Entra ID (token client credentials) y de Microsoft
/// Graph (envío) a mensajes para el usuario final. El CLR devolvía el cuerpo de la respuesta tal cual.
/// </summary>
/// <remarks>
/// Códigos AADSTS: https://learn.microsoft.com/entra/identity-platform/reference-error-codes.
/// Códigos de Graph: https://learn.microsoft.com/graph/errors.
/// </remarks>
public static class ClasificadorErroresOutlook
{
    /// <param name="cuerpo">Cuerpo JSON de la respuesta del endpoint de token (<c>error</c>, <c>error_description</c>).</param>
    public static string ClasificarToken(HttpStatusCode estado, string? cuerpo)
    {
        var (error, descripcion) = LeerErrorToken(cuerpo);
        var codigo = CodigoAadsts(descripcion);
        var referencia = codigo is null ? string.Empty : $" ({codigo})";

        return (error, codigo) switch
        {
            (_, "AADSTS7000215") => $"El client secret no es válido. Verifique que copió el Valor del secreto y no su Id.{referencia}",
            (_, "AADSTS7000222") => $"El client secret caducó. Genere uno nuevo en Microsoft Entra ID (Certificados y secretos){referencia}.",
            (_, "AADSTS700016") => $"El client id no corresponde a ninguna aplicación registrada en el tenant indicado{referencia}.",
            (_, "AADSTS90002" or "AADSTS900023" or "AADSTS90013") => $"El tenant no existe o no es válido. Verifique el Id. de directorio (inquilino) o el dominio{referencia}.",
            (_, "AADSTS7000112" or "AADSTS700024") => $"La aplicación está deshabilitada en el tenant{referencia}.",
            ("invalid_client" or "unauthorized_client", _) => $"Las credenciales de la aplicación (client id o client secret) no son válidas{referencia}.",
            ("invalid_scope", _) => $"La aplicación no tiene configurado el acceso a Microsoft Graph{referencia}.",
            ("temporarily_unavailable", _) => "El servicio de inicio de sesión de Microsoft no está disponible. Intente de nuevo en unos minutos.",
            _ => $"No se pudo obtener acceso a Microsoft 365 (HTTP {(int)estado}{(error is null ? string.Empty : $", {error}")}{(codigo is null ? string.Empty : $", {codigo}")}).",
        };
    }

    /// <param name="cuerpo">Cuerpo JSON de la respuesta de Graph (<c>error.code</c>, <c>error.message</c>).</param>
    /// <param name="remitente">Buzón desde el que se intentó enviar.</param>
    public static string ClasificarEnvio(HttpStatusCode estado, string? cuerpo, string remitente)
    {
        var (codigo, mensaje) = LeerErrorGraph(cuerpo);

        return (estado, codigo) switch
        {
            (_, "ErrorInvalidRecipients" or "ErrorInvalidRecipientsAddress") => "Microsoft rechazó una dirección de destino. Verifique que estén bien escritas.",
            (_, "MailboxNotEnabledForRESTAPI" or "MailboxNotSupportedForRESTAPI") => $"El buzón '{remitente}' no tiene Exchange Online habilitado para enviar correo.",
            (_, "ErrorInvalidUser" or "ResourceNotFound" or "Request_ResourceNotFound") or (HttpStatusCode.NotFound, _) => $"No existe un buzón '{remitente}' en el tenant. Verifique la dirección del remitente.",
            (_, "ErrorMessageSizeExceeded" or "RequestEntityTooLarge" or "ErrorRequestBodyTooLarge") or (HttpStatusCode.RequestEntityTooLarge, _) => "El mensaje supera el tamaño que admite Outlook. Reduzca los adjuntos.",
            (_, "ErrorSubmissionQuotaExceeded" or "ErrorQuotaExceeded" or "ErrorExceededMessageLimit") => $"El buzón '{remitente}' alcanzó su límite de envíos. Intente de nuevo más tarde.",
            (_, "ErrorAccessDenied" or "ErrorSendAsDenied" or "Authorization_RequestDenied") or (HttpStatusCode.Forbidden, _) => $"La aplicación no puede enviar desde '{remitente}'. Verifique que tenga el permiso de aplicación Mail.Send con consentimiento del administrador y que ninguna directiva de acceso de Exchange se lo impida.",
            (HttpStatusCode.Unauthorized, _) => "Microsoft Graph no aceptó el token de la aplicación. Verifique que el permiso Mail.Send sea de tipo aplicación y tenga consentimiento del administrador.",
            (HttpStatusCode.TooManyRequests, _) => "Microsoft limitó temporalmente los envíos de esta aplicación. Intente de nuevo en unos minutos.",
            (HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout or HttpStatusCode.InternalServerError, _) => "El servicio de correo de Microsoft no está disponible. Intente de nuevo en unos minutos; el correo pudo no haberse enviado.",
            _ => $"Microsoft rechazó el correo (HTTP {(int)estado}{(codigo is null ? string.Empty : $", {codigo}")}){(mensaje is null ? "." : $": {mensaje}")}",
        };
    }

    /// <summary>Fallos sin respuesta HTTP: conexión, timeout o Circuit Breaker abierto.</summary>
    public static string ClasificarExcepcion(Exception excepcion) => excepcion switch
    {
        Polly.Timeout.TimeoutRejectedException => "Microsoft no respondió a tiempo. Verifique con el destinatario antes de reintentar: el correo pudo haberse enviado.",
        Polly.CircuitBreaker.BrokenCircuitException => "El servicio de correo de Microsoft falla repetidamente. Intente de nuevo en unos minutos.",
        HttpRequestException => "No se pudo conectar con Microsoft. Verifique la conexión a internet del servidor.",
        _ => "Ocurrió un error inesperado al enviar el correo por Outlook.",
    };

    private static (string? Error, string? Descripcion) LeerErrorToken(string? cuerpo)
    {
        var raiz = Leer(cuerpo);
        return raiz is { ValueKind: JsonValueKind.Object } r
            ? (Texto(r, "error"), Texto(r, "error_description"))
            : (null, null);
    }

    private static (string? Codigo, string? Mensaje) LeerErrorGraph(string? cuerpo)
    {
        var raiz = Leer(cuerpo);
        return raiz is { ValueKind: JsonValueKind.Object } r && r.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object
            ? (Texto(error, "code"), Texto(error, "message"))
            : (null, null);
    }

    // error_description empieza por el código, p. ej. "AADSTS7000215: Invalid client secret provided..."
    private static string? CodigoAadsts(string? descripcion)
    {
        if (descripcion is null || !descripcion.StartsWith("AADSTS", StringComparison.Ordinal))
        {
            return null;
        }

        var fin = descripcion.IndexOf(':', StringComparison.Ordinal);
        return fin > 0 ? descripcion[..fin] : null;
    }

    private static JsonElement? Leer(string? cuerpo)
    {
        if (string.IsNullOrWhiteSpace(cuerpo))
        {
            return null;
        }

        try
        {
            using var documento = JsonDocument.Parse(cuerpo);
            return documento.RootElement.Clone();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Texto(JsonElement elemento, string propiedad) =>
        elemento.TryGetProperty(propiedad, out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;
}
