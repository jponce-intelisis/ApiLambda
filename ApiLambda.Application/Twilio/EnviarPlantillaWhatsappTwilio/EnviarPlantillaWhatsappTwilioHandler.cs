using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Twilio;

namespace ApiLambda.Application.Twilio.EnviarPlantillaWhatsappTwilio;

/// <summary>
/// Caso de uso: envía una plantilla aprobada de WhatsApp (Twilio Content) a un celular de México.
/// </summary>
/// <remarks>
/// Sustituye a <c>Auth.SendCampaingTwilioWhatsappTemplate</c> +
/// <c>TwilioWhatsappService.SendWhatsappTemplateMessage</c>: destino con <c>FormatearNumeroMexico</c>
/// (<c>+521</c> + 10 dígitos), <c>ContentSid</c> y <c>ContentVariables</c>. Diferencias con el CLR:
/// valida el formato del <c>ContentSid</c> y del número de origen antes de contactar a Twilio y envía
/// las variables siempre como texto.
/// </remarks>
public sealed class EnviarPlantillaWhatsappTwilioHandler(IClienteTwilio cliente)
{
    public async Task<ResultadoTwilio<MensajeTwilioResponse>> HandleAsync(EnviarPlantillaWhatsappTwilioRequest solicitud, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var validacion = new ValidacionTwilio();
        var credenciales = validacion.Credenciales(solicitud.AccountSid, solicitud.AuthToken);
        var de = validacion.NumeroWhatsapp("fromNumber", solicitud.FromNumber, "número de origen");
        var para = validacion.NumeroWhatsappMexico("to", solicitud.To);
        var plantilla = validacion.PlantillaSid("contentSid", solicitud.ContentSid);
        var variables = validacion.Variables("variablesJson", solicitud.VariablesJson);

        if (validacion.HayErrores)
        {
            return validacion.ComoResultado();
        }

        var mensaje = new MensajeTwilio(de, para, Texto: null, Archivos: [], PlantillaSid: plantilla, VariablesPlantilla: variables);
        var respuesta = await cliente.EnviarMensajeAsync(credenciales, mensaje, cancellationToken).ConfigureAwait(false);
        return respuesta.Mensaje is { } aceptado
            ? new OperacionTwilioCorrecta<MensajeTwilioResponse>(aceptado)
            : new OperacionTwilioRechazada<MensajeTwilioResponse>(respuesta.Motivo ?? "Twilio no aceptó la plantilla de WhatsApp.");
    }
}
