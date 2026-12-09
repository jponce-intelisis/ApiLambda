using ApiLambda.Contracts.Twilio;

namespace ApiLambda.Application.Abstracciones;

/// <summary>
/// Acceso a la API REST de mensajes de Twilio (SMS y WhatsApp). La implementación vive en
/// Infrastructure para que Application no dependa de HTTP.
/// </summary>
public interface IClienteTwilio
{
    /// <summary><c>POST /2010-04-01/Accounts/{AccountSid}/Messages.json</c>.</summary>
    Task<RespuestaTwilio> EnviarMensajeAsync(CredencialesTwilio credenciales, MensajeTwilio mensaje, CancellationToken cancellationToken);
}

/// <summary>Account SID y Auth Token de la cuenta de Twilio.</summary>
public sealed record CredencialesTwilio(string AccountSid, string AuthToken)
{
    // El ToString generado por el record incluiría el Auth Token en cualquier log.
    public override string ToString() => $"{nameof(CredencialesTwilio)} {{ AccountSid = {AccountSid} }}";
}

/// <summary>
/// Mensaje ya validado; <see cref="De"/> y <see cref="Para"/> llevan el prefijo <c>whatsapp:</c> si es WhatsApp.
/// </summary>
/// <param name="Texto">Parámetro <c>Body</c>; nulo para no enviarlo.</param>
/// <param name="Archivos">Parámetros <c>MediaUrl</c>.</param>
/// <param name="PlantillaSid">Parámetro <c>ContentSid</c>; nulo si no es plantilla.</param>
/// <param name="VariablesPlantilla">Parámetro <c>ContentVariables</c> (objeto JSON con valores de texto); nulo para no enviarlo.</param>
public sealed record MensajeTwilio(
    string De,
    string Para,
    string? Texto,
    IReadOnlyList<Uri> Archivos,
    string? PlantillaSid = null,
    string? VariablesPlantilla = null);

/// <summary>Mensaje aceptado por Twilio o motivo del rechazo; exactamente uno de los dos no es nulo.</summary>
public sealed record RespuestaTwilio(MensajeTwilioResponse? Mensaje, string? Motivo)
{
    public static RespuestaTwilio Aceptado(MensajeTwilioResponse mensaje) => new(mensaje, null);

    public static RespuestaTwilio Rechazado(string motivo) => new(null, motivo);
}
