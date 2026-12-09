using System.Net;
using System.Text.Json;

namespace ApiLambda.Infrastructure.Mailchimp;

/// <summary>
/// Traduce las respuestas de error de la Marketing API de Mailchimp a mensajes para el usuario final.
/// </summary>
/// <remarks>
/// Mailchimp responde con un documento de problema (<c>type</c>, <c>title</c>, <c>status</c>,
/// <c>detail</c> y, en errores de validación, <c>errors[].field</c>/<c>message</c>):
/// https://mailchimp.com/developer/marketing/docs/errors/. El CLR lanzaba el cuerpo completo como
/// excepción; aquí se conserva el <c>detail</c> cuando el error no tiene un mensaje propio.
/// </remarks>
public static class ClasificadorErroresMailchimp
{
    public static string Clasificar(HttpStatusCode estado, string? cuerpo)
    {
        var error = LeerError(cuerpo);
        var detalle = error.Detalle;
        var referencia = error.Titulo is null ? string.Empty : $" ({error.Titulo})";

        return ((int)estado, error.Titulo) switch
        {
            (401, _) => "La API key de Mailchimp no es válida, fue revocada o no corresponde a su centro de datos. Genere una nueva en Mailchimp (Profile → Extras → API keys).",
            (403, "User Disabled") => "La cuenta de Mailchimp está deshabilitada.",
            (403, _) => $"La API key de Mailchimp no tiene permiso para esta operación{referencia}.{ConDetalle(detalle)}",
            (404, _) => $"El recurso no existe en la cuenta de Mailchimp{referencia}.{ConDetalle(detalle)}",
            (429, _) => "Mailchimp limitó temporalmente las llamadas de esta cuenta. Intente de nuevo en unos minutos.",
            ( >= 500, _) => "Mailchimp no está disponible temporalmente. Intente de nuevo en unos minutos.",
            (_, "Member In Compliance State") => "El contacto se dio de baja, rebotó o marcó un correo como spam; Mailchimp no permite volver a suscribirlo por API.",
            (_, "Forgotten Email Not Subscribed") => "El contacto pidió que se borraran sus datos de la audiencia; solo él puede volver a suscribirse.",
            _ when detalle is not null => $"{detalle}{referencia}",
            _ => $"Mailchimp rechazó la solicitud (HTTP {(int)estado}){referencia}.",
        };
    }

    /// <summary>Fallos sin respuesta HTTP: conexión, timeout o Circuit Breaker abierto.</summary>
    public static string ClasificarExcepcion(Exception excepcion) => excepcion switch
    {
        Polly.Timeout.TimeoutRejectedException => "Mailchimp no respondió a tiempo. Revise la campaña en Mailchimp antes de reintentar: la operación pudo haberse completado.",
        Polly.CircuitBreaker.BrokenCircuitException => "Mailchimp falla repetidamente. Intente de nuevo en unos minutos.",
        HttpRequestException => "No se pudo conectar con Mailchimp. Verifique la conexión a internet del servidor y que el centro de datos de la API key (el sufijo tras el guion, p. ej. us21) sea correcto.",
        _ => "Ocurrió un error inesperado al comunicarse con Mailchimp.",
    };

    private static string ConDetalle(string? detalle) => detalle is null ? string.Empty : $" {detalle}";

    private sealed record ErrorMailchimp(string? Titulo, string? Detalle);

    private static ErrorMailchimp LeerError(string? cuerpo)
    {
        if (string.IsNullOrWhiteSpace(cuerpo))
        {
            return new ErrorMailchimp(null, null);
        }

        try
        {
            using var documento = JsonDocument.Parse(cuerpo);
            var raiz = documento.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object)
            {
                return new ErrorMailchimp(null, null);
            }

            // Los errores de validación traen el campo afectado en "errors"; "detail" solo dice que hay errores.
            var campos = raiz.TryGetProperty("errors", out var lista) && lista.ValueKind == JsonValueKind.Array
                ? string.Join(" ", lista.EnumerateArray()
                    .Select(e => (Campo: Texto(e, "field"), Mensaje: Texto(e, "message")))
                    .Where(e => e.Mensaje is not null)
                    .Select(e => e.Campo is null ? e.Mensaje : $"{e.Campo}: {e.Mensaje}"))
                : string.Empty;

            var detalle = string.Join(" ", new[] { Texto(raiz, "detail"), campos }.Where(t => !string.IsNullOrWhiteSpace(t)));
            return new ErrorMailchimp(Texto(raiz, "title"), detalle.Length == 0 ? null : detalle);
        }
        catch (JsonException)
        {
            return new ErrorMailchimp(null, null);
        }
    }

    private static string? Texto(JsonElement elemento, string propiedad) =>
        elemento.ValueKind == JsonValueKind.Object
        && elemento.TryGetProperty(propiedad, out var valor)
        && valor.ValueKind == JsonValueKind.String
        && !string.IsNullOrWhiteSpace(valor.GetString())
            ? valor.GetString()
            : null;
}
