using System.Net;
using System.Text.Json;

namespace ApiLambda.Infrastructure.Twilio;

/// <summary>
/// Traduce las respuestas de error de la API de mensajes de Twilio a mensajes para el usuario final.
/// </summary>
/// <remarks>
/// Twilio responde <c>{"code":21211,"message":"…","more_info":"…","status":400}</c>. El CLR tomaba
/// <c>message</c> en las plantillas y un texto genérico en SMS y WhatsApp; aquí se traducen los códigos
/// frecuentes (https://www.twilio.com/docs/api/errors) y se conserva <c>message</c> para el resto.
/// </remarks>
public static class ClasificadorErroresTwilio
{
    public static string Clasificar(HttpStatusCode estado, string? cuerpo)
    {
        var (codigo, mensaje) = LeerError(cuerpo);
        var referencia = codigo is null ? string.Empty : $" (código {codigo})";

        return codigo switch
        {
            20003 => "Las credenciales de Twilio no son válidas: revise el Account SID y el Auth Token.",
            20404 => $"La cuenta o el recurso de Twilio no existe{referencia}.",
            20429 => "Twilio limitó temporalmente los envíos de esta cuenta. Intente de nuevo en unos minutos.",
            21211 => $"El número de destino no es válido{referencia}.",
            21212 => $"El número de origen no es válido{referencia}.",
            21408 => $"La cuenta de Twilio no tiene habilitado el envío al país del destino (Messaging → Settings → Geo permissions){referencia}.",
            21606 or 21659 => $"El número de origen no pertenece a la cuenta de Twilio o no puede enviar este tipo de mensaje{referencia}.",
            21608 => $"La cuenta de Twilio es de prueba: solo puede enviar a números verificados{referencia}.",
            21610 => $"El destinatario se dio de baja (respondió STOP) y Twilio no le enviará mensajes{referencia}.",
            21614 => $"El número de destino no es un celular{referencia}.",
            21617 => $"El mensaje supera los 1600 caracteres{referencia}.",
            21620 or 21623 => $"Una de las URL de archivos no es válida o no es pública{referencia}.",
            21656 => $"Las variables de la plantilla no son válidas para esa plantilla{referencia}.",
            63007 => $"El número de origen no está habilitado como remitente de WhatsApp en Twilio{referencia}.",
            63016 => $"Pasaron más de 24 horas desde el último mensaje del cliente: WhatsApp solo permite enviarle una plantilla aprobada{referencia}.",
            not null when mensaje is not null => $"{mensaje}{referencia}",
            _ when estado == HttpStatusCode.Unauthorized => "Las credenciales de Twilio no son válidas: revise el Account SID y el Auth Token.",
            _ when estado == HttpStatusCode.TooManyRequests => "Twilio limitó temporalmente los envíos de esta cuenta. Intente de nuevo en unos minutos.",
            _ when (int)estado >= 500 => "Twilio no está disponible temporalmente. Intente de nuevo en unos minutos.",
            _ => $"Twilio rechazó el mensaje (HTTP {(int)estado}).{(mensaje is null ? string.Empty : $" {mensaje}")}",
        };
    }

    /// <summary>Fallos sin respuesta HTTP: conexión, timeout o Circuit Breaker abierto.</summary>
    public static string ClasificarExcepcion(Exception excepcion) => excepcion switch
    {
        Polly.Timeout.TimeoutRejectedException => "Twilio no respondió a tiempo. Revise el registro de mensajes de Twilio antes de reintentar: el mensaje pudo haberse enviado.",
        Polly.CircuitBreaker.BrokenCircuitException => "Twilio falla repetidamente. Intente de nuevo en unos minutos.",
        HttpRequestException => "No se pudo conectar con Twilio. Verifique la conexión a internet del servidor.",
        _ => "Ocurrió un error inesperado al comunicarse con Twilio.",
    };

    private static (int? Codigo, string? Mensaje) LeerError(string? cuerpo)
    {
        if (string.IsNullOrWhiteSpace(cuerpo))
        {
            return (null, null);
        }

        try
        {
            using var documento = JsonDocument.Parse(cuerpo);
            var raiz = documento.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object)
            {
                return (null, null);
            }

            int? codigo = raiz.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.Number && c.TryGetInt32(out var n) ? n : null;
            string? mensaje = raiz.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(m.GetString())
                ? m.GetString()
                : null;
            return (codigo, mensaje);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }
}
