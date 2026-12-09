using System.Net;
using System.Security.Cryptography;
using System.Text.Json;

namespace ApiLambda.Infrastructure.Correo;

/// <summary>
/// Traduce las respuestas de error del endpoint de token de Google (JWT bearer) y de la API de Gmail
/// (envío) a mensajes para el usuario final. El CLR devolvía el cuerpo de la respuesta tal cual.
/// </summary>
/// <remarks>
/// Token: https://developers.google.com/identity/protocols/oauth2/service-account#error-codes.
/// Gmail: https://developers.google.com/gmail/api/guides/handle-errors.
/// </remarks>
public static class ClasificadorErroresGmail
{
    /// <param name="cuerpo">Cuerpo JSON de la respuesta del endpoint de token (<c>error</c>, <c>error_description</c>).</param>
    /// <param name="usuario">Buzón que se intentó suplantar.</param>
    public static string ClasificarToken(HttpStatusCode estado, string? cuerpo, string usuario)
    {
        var (error, descripcion) = LeerErrorToken(cuerpo);
        bool Dice(string texto) => descripcion?.Contains(texto, StringComparison.OrdinalIgnoreCase) == true;

        return error switch
        {
            "unauthorized_client" => "La cuenta de servicio no tiene autorizada la delegación de todo el dominio con el alcance https://www.googleapis.com/auth/gmail.send. Autorice su ID de cliente en la consola de administración de Google Workspace (Seguridad > Acceso y control de datos > Controles de API > Delegación de todo el dominio).",
            // Google responde igual si no existe el usuario o la cuenta de servicio (comprobado contra el servicio real).
            "invalid_grant" when Dice("Invalid email or User ID") || Dice("Not a valid email") => $"Google no reconoce al usuario '{usuario}' o a la cuenta de servicio. Verifique que el usuario exista en Google Workspace y que el client_email sea de una cuenta de servicio vigente.",
            "invalid_grant" when Dice("Invalid JWT Signature") => "Google no reconoce la clave de la cuenta de servicio: se eliminó o se desactivó. Cree una clave nueva en Google Cloud.",
            "invalid_grant" when Dice("account not found") => "La cuenta de servicio no existe o se eliminó en Google Cloud.",
            "invalid_grant" when Dice("short-lived token") => "Google rechazó la fecha del token. Verifique que el reloj del servidor esté sincronizado.",
            "invalid_client" or "disabled_client" => "Google no reconoce la cuenta de servicio o está deshabilitada. Verifique el client_email en Google Cloud.",
            "temporarily_unavailable" => "El servicio de inicio de sesión de Google no está disponible. Intente de nuevo en unos minutos.",
            _ when (int)estado >= 500 => "El servicio de inicio de sesión de Google no está disponible. Intente de nuevo en unos minutos.",
            _ => $"No se pudo obtener acceso a Google Workspace (HTTP {(int)estado}{(error is null ? string.Empty : $", {error}")}){(descripcion is null ? "." : $": {descripcion}")}",
        };
    }

    /// <param name="cuerpo">Cuerpo JSON de la respuesta de Gmail (<c>error.message</c>, <c>error.errors[].reason</c>).</param>
    /// <param name="usuario">Buzón desde el que se intentó enviar.</param>
    public static string ClasificarEnvio(HttpStatusCode estado, string? cuerpo, string usuario)
    {
        var (razon, mensaje) = LeerErrorGmail(cuerpo);
        bool Dice(string texto) => mensaje?.Contains(texto, StringComparison.OrdinalIgnoreCase) == true;

        return (estado, razon) switch
        {
            _ when Dice("Invalid To header") || Dice("Recipient address required") || Dice("Invalid recipient") => "Gmail rechazó una dirección de destino. Verifique que estén bien escritas.",
            (_, "accessNotConfigured") or (_, "SERVICE_DISABLED") => "La API de Gmail no está habilitada en el proyecto de Google Cloud de la cuenta de servicio. Habilítela en APIs y servicios > Biblioteca.",
            _ when Dice("has not been used in project") => "La API de Gmail no está habilitada en el proyecto de Google Cloud de la cuenta de servicio. Habilítela en APIs y servicios > Biblioteca.",
            _ when Dice("Mail service not enabled") || razon == "failedPrecondition" => $"El usuario '{usuario}' no tiene Gmail habilitado en Google Workspace.",
            (_, "insufficientPermissions") or (_, "ACCESS_TOKEN_SCOPE_INSUFFICIENT") => "El token no incluye el alcance gmail.send. Revise la delegación de todo el dominio de la cuenta de servicio.",
            (_, "rateLimitExceeded" or "userRateLimitExceeded" or "dailyLimitExceeded" or "quotaExceeded") or (HttpStatusCode.TooManyRequests, _) => $"El buzón '{usuario}' alcanzó su límite de envíos de Gmail. Intente de nuevo más tarde.",
            (HttpStatusCode.RequestEntityTooLarge, _) or (_, "uploadTooLarge") => "El mensaje supera el tamaño que admite Gmail. Reduzca los adjuntos.",
            (_, "domainPolicy") => "Una directiva del dominio de Google Workspace impide que la cuenta de servicio envíe correo.",
            (HttpStatusCode.Unauthorized, _) => "Gmail no aceptó el token de la cuenta de servicio. Revise la delegación de todo el dominio.",
            (HttpStatusCode.Forbidden, _) => $"Google no permite enviar como '{usuario}'{(mensaje is null ? "." : $": {mensaje}")}",
            (HttpStatusCode.NotFound, _) => $"No existe el buzón '{usuario}' en Google Workspace.",
            _ when (int)estado >= 500 => "El servicio de Gmail no está disponible. Intente de nuevo en unos minutos; el correo pudo no haberse enviado.",
            _ => $"Gmail rechazó el correo (HTTP {(int)estado}{(razon is null ? string.Empty : $", {razon}")}){(mensaje is null ? "." : $": {mensaje}")}",
        };
    }

    /// <summary>Fallos sin respuesta HTTP: conexión, timeout, Circuit Breaker abierto o firma del JWT.</summary>
    public static string ClasificarExcepcion(Exception excepcion) => excepcion switch
    {
        Polly.Timeout.TimeoutRejectedException => "Google no respondió a tiempo. Verifique con el destinatario antes de reintentar: el correo pudo haberse enviado.",
        Polly.CircuitBreaker.BrokenCircuitException => "El servicio de Gmail falla repetidamente. Intente de nuevo en unos minutos.",
        HttpRequestException => "No se pudo conectar con Google. Verifique la conexión a internet del servidor.",
        CryptographicException or ArgumentException => "No se pudo firmar la solicitud con la clave privada de la cuenta de servicio.",
        _ => "Ocurrió un error inesperado al enviar el correo por Gmail.",
    };

    private static (string? Error, string? Descripcion) LeerErrorToken(string? cuerpo)
    {
        var raiz = Leer(cuerpo);
        return raiz is { ValueKind: JsonValueKind.Object } r
            ? (Texto(r, "error"), Texto(r, "error_description"))
            : (null, null);
    }

    // {"error":{"code":400,"message":"...","status":"INVALID_ARGUMENT","errors":[{"reason":"invalidArgument"}],"details":[{"reason":"SERVICE_DISABLED"}]}}
    private static (string? Razon, string? Mensaje) LeerErrorGmail(string? cuerpo)
    {
        var raiz = Leer(cuerpo);
        if (raiz is not { ValueKind: JsonValueKind.Object } r || !r.TryGetProperty("error", out var error) || error.ValueKind != JsonValueKind.Object)
        {
            return (null, null);
        }

        return (PrimeraRazon(error, "errors") ?? PrimeraRazon(error, "details"), Texto(error, "message"));
    }

    private static string? PrimeraRazon(JsonElement error, string propiedad) =>
        error.TryGetProperty(propiedad, out var lista) && lista.ValueKind == JsonValueKind.Array
            ? lista.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Object).Select(e => Texto(e, "reason")).FirstOrDefault(r => r is not null)
            : null;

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
