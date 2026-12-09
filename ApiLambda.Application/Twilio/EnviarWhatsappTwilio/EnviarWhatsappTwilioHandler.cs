using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Twilio;

namespace ApiLambda.Application.Twilio.EnviarWhatsappTwilio;

/// <summary>
/// Caso de uso: envía un mensaje de WhatsApp de texto libre, con o sin archivos, con Twilio.
/// </summary>
/// <remarks>
/// Sustituye a <c>Auth.SendCampaingTwilio</c> + <c>TwilioWhatsappService.SendWhatsappMessage</c>.
/// WhatsApp solo admite texto libre dentro de las 24 horas siguientes al último mensaje del cliente;
/// fuera de esa ventana hay que usar una plantilla. Diferencias con el CLR: valida los números (E.164)
/// y las URL antes de contactar a Twilio, no duplica el prefijo <c>whatsapp:</c>, reconoce la extensión
/// de URL con parámetros, rechaza más de 10 archivos en lugar de ignorar el resto y devuelve el motivo
/// real del error.
/// </remarks>
public sealed class EnviarWhatsappTwilioHandler(IClienteTwilio cliente)
{
    public async Task<ResultadoTwilio<MensajeTwilioResponse>> HandleAsync(EnviarWhatsappTwilioRequest solicitud, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var validacion = new ValidacionTwilio();
        var credenciales = validacion.Credenciales(solicitud.AccountSid, solicitud.AuthToken);
        var de = validacion.NumeroWhatsapp("fromNumber", solicitud.FromNumber, "número de origen");
        var para = validacion.NumeroWhatsapp("to", solicitud.To, "número de destino");
        var texto = validacion.Texto("message", solicitud.Message);
        var archivos = validacion.Archivos("mediaUrls", solicitud.MediaUrls);

        // Twilio rechaza un mensaje sin Body ni MediaUrl; se informa solo si no hay otro error en los archivos.
        if (texto is null && string.IsNullOrWhiteSpace(solicitud.MediaUrls))
        {
            validacion.Agregar("message", "No se indicó el texto del mensaje ni archivos.");
        }

        if (validacion.HayErrores)
        {
            return validacion.ComoResultado();
        }

        var respuesta = await cliente.EnviarMensajeAsync(credenciales, new MensajeTwilio(de, para, texto, archivos), cancellationToken).ConfigureAwait(false);
        return respuesta.Mensaje is { } mensaje
            ? new OperacionTwilioCorrecta<MensajeTwilioResponse>(mensaje)
            : new OperacionTwilioRechazada<MensajeTwilioResponse>(respuesta.Motivo ?? "Twilio no aceptó el mensaje de WhatsApp.");
    }
}
