using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Twilio;

namespace ApiLambda.Application.Twilio.EnviarSmsTwilio;

/// <summary>
/// Caso de uso: envía un SMS con Twilio.
/// </summary>
/// <remarks>
/// Sustituye a <c>TwilioWhatsappService.SendSmsMessage</c>. Diferencias con el CLR: valida los datos
/// antes de contactar a Twilio y, en error, devuelve el motivo real en lugar de «Ocurrió un error al
/// enviar el mensaje».
/// </remarks>
public sealed class EnviarSmsTwilioHandler(IClienteTwilio cliente)
{
    public async Task<ResultadoTwilio<MensajeTwilioResponse>> HandleAsync(EnviarSmsTwilioRequest solicitud, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var validacion = new ValidacionTwilio();
        var credenciales = validacion.Credenciales(solicitud.AccountSid, solicitud.AuthToken);
        var de = validacion.NumeroOrigenSms("fromNumber", solicitud.FromNumber);
        var para = validacion.NumeroDestinoSms("to", solicitud.To);
        var texto = validacion.Texto("message", solicitud.Message);
        if (texto is null)
        {
            validacion.Agregar("message", "No se indicó el texto del SMS.");
        }

        if (validacion.HayErrores)
        {
            return validacion.ComoResultado();
        }

        var respuesta = await cliente.EnviarMensajeAsync(credenciales, new MensajeTwilio(de, para, texto, []), cancellationToken).ConfigureAwait(false);
        return respuesta.Mensaje is { } mensaje
            ? new OperacionTwilioCorrecta<MensajeTwilioResponse>(mensaje)
            : new OperacionTwilioRechazada<MensajeTwilioResponse>(respuesta.Motivo ?? "Twilio no aceptó el SMS.");
    }
}
