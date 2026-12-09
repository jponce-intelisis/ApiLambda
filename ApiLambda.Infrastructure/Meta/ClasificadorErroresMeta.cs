using System.Net;
using System.Text.Json;

namespace ApiLambda.Infrastructure.Meta;

/// <summary>
/// Traduce las respuestas de error de la Graph API de Meta a mensajes para el usuario final.
/// </summary>
/// <remarks>
/// El CLR (<c>ExtractFacebookError</c>) devolvía <c>error_user_msg</c> o <c>message</c>; se conservan
/// como detalle cuando el código no tiene un mensaje propio. Códigos:
/// https://developers.facebook.com/docs/graph-api/guides/error-handling y
/// https://developers.facebook.com/docs/marketing-api/error-reference.
/// </remarks>
public static class ClasificadorErroresMeta
{
    /// <param name="cuerpo">Cuerpo JSON de la respuesta (<c>error.code</c>, <c>error.error_subcode</c>, <c>error.error_user_msg</c>, <c>error.message</c>).</param>
    public static string Clasificar(HttpStatusCode estado, string? cuerpo)
    {
        var error = LeerError(cuerpo);
        var detalle = error.MensajeUsuario ?? error.Mensaje;
        var referencia = error.Codigo is null ? string.Empty : $" (código {error.Codigo}{(error.Subcodigo is null ? string.Empty : $"/{error.Subcodigo}")})";

        return error.Codigo switch
        {
            190 when error.Subcodigo == 463 => "El access token de Meta caducó. Genere uno nuevo.",
            190 when error.Subcodigo == 460 => "El access token de Meta dejó de ser válido porque cambió la contraseña de la cuenta. Genere uno nuevo.",
            190 => $"El access token de Meta no es válido o caducó. Genere uno nuevo{referencia}.",
            10 or (>= 200 and <= 299) => $"El access token no tiene permiso para esta operación. Verifique los permisos ads_management, pages_manage_ads, leads_retrieval y pages_read_engagement, y su acceso a la página y a la cuenta publicitaria{referencia}.{ConDetalle(detalle)}",
            4 or 17 or 32 or 613 or (>= 80000 and <= 80014) => "Meta limitó temporalmente las llamadas de esta cuenta. Intente de nuevo en unos minutos.",
            1 or 2 => "Meta no está disponible temporalmente. Intente de nuevo en unos minutos.",
            368 => $"Meta bloqueó la acción por sus políticas de uso{referencia}.{ConDetalle(detalle)}",
            100 when error.Subcodigo == 33 => $"El objeto no existe o el token no tiene acceso a él{referencia}.",
            803 => $"Alguno de los Id. indicados no existe{referencia}.{ConDetalle(detalle)}",
            not null when detalle is not null => $"{detalle}{referencia}",
            _ when (int)estado >= 500 => "Meta no está disponible temporalmente. Intente de nuevo en unos minutos.",
            _ => $"Meta rechazó la solicitud (HTTP {(int)estado}){referencia}.{ConDetalle(detalle)}",
        };
    }

    /// <summary>Fallos sin respuesta HTTP: conexión, timeout o Circuit Breaker abierto.</summary>
    public static string ClasificarExcepcion(Exception excepcion) => excepcion switch
    {
        Polly.Timeout.TimeoutRejectedException => "Meta no respondió a tiempo. Revise en el Administrador de anuncios antes de reintentar: la operación pudo haberse completado.",
        Polly.CircuitBreaker.BrokenCircuitException => "Meta falla repetidamente. Intente de nuevo en unos minutos.",
        HttpRequestException => "No se pudo conectar con Meta. Verifique la conexión a internet del servidor.",
        _ => "Ocurrió un error inesperado al comunicarse con Meta.",
    };

    private static string ConDetalle(string? detalle) => detalle is null ? string.Empty : $" {detalle}";

    private sealed record ErrorMeta(int? Codigo, int? Subcodigo, string? Mensaje, string? MensajeUsuario);

    private static ErrorMeta LeerError(string? cuerpo)
    {
        if (string.IsNullOrWhiteSpace(cuerpo))
        {
            return new ErrorMeta(null, null, null, null);
        }

        try
        {
            using var documento = JsonDocument.Parse(cuerpo);
            if (documento.RootElement.ValueKind != JsonValueKind.Object
                || !documento.RootElement.TryGetProperty("error", out var error)
                || error.ValueKind != JsonValueKind.Object)
            {
                return new ErrorMeta(null, null, null, null);
            }

            return new ErrorMeta(Entero(error, "code"), Entero(error, "error_subcode"), Texto(error, "message"), Texto(error, "error_user_msg"));
        }
        catch (JsonException)
        {
            return new ErrorMeta(null, null, null, null);
        }
    }

    private static int? Entero(JsonElement elemento, string propiedad) =>
        elemento.TryGetProperty(propiedad, out var valor) && valor.ValueKind == JsonValueKind.Number && valor.TryGetInt32(out var numero) ? numero : null;

    private static string? Texto(JsonElement elemento, string propiedad) =>
        elemento.TryGetProperty(propiedad, out var valor) && valor.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(valor.GetString())
            ? valor.GetString()
            : null;
}
