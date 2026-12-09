namespace ApiLambda.Contracts.Twilio;

/// <summary>
/// Solicitud de <c>POST /api/twilio/sms/enviar</c>. Sustituye a <c>dbo.CRMTwilioEnviarSms</c>
/// (<c>Auth.SendCampaingTwilioSms</c> → <c>TwilioWhatsappService.SendSmsMessage</c>).
/// </summary>
/// <remarks>Mismos parámetros y formato que la función de SQL Server.</remarks>
/// <param name="AccountSid">Account SID de Twilio (<c>AC</c> + 32 caracteres hexadecimales).</param>
/// <param name="AuthToken">Auth Token de la cuenta.</param>
/// <param name="FromNumber">Número de Twilio que envía, en formato E.164 (<c>+14155238886</c>), o un remitente alfanumérico.</param>
/// <param name="To">Número de destino, de preferencia en formato E.164.</param>
/// <param name="Message">Texto del SMS (hasta 1600 caracteres).</param>
public sealed record EnviarSmsTwilioRequest(
    string? AccountSid,
    string? AuthToken,
    string? FromNumber,
    string? To,
    string? Message)
{
    // El ToString generado por el record incluiría el Auth Token en cualquier log.
    public override string ToString() => $"{nameof(EnviarSmsTwilioRequest)} {{ AccountSid = {AccountSid}, FromNumber = {FromNumber}, To = {To} }}";
}

/// <summary>
/// Solicitud de <c>POST /api/twilio/whatsapp/enviar</c>. Sustituye a <c>dbo.CRMTwilioEnviarWhatsapp</c>
/// (<c>Auth.SendCampaingTwilio</c> → <c>TwilioWhatsappService.SendWhatsappMessage</c>).
/// </summary>
/// <remarks>Mismos parámetros y formato que la función de SQL Server.</remarks>
/// <param name="AccountSid">Account SID de Twilio (<c>AC</c> + 32 caracteres hexadecimales).</param>
/// <param name="AuthToken">Auth Token de la cuenta.</param>
/// <param name="FromNumber">Número de WhatsApp de Twilio en formato E.164, con o sin el prefijo <c>whatsapp:</c>.</param>
/// <param name="To">Número de WhatsApp de destino en formato E.164, con o sin el prefijo <c>whatsapp:</c>.</param>
/// <param name="Message">Texto del mensaje; opcional si hay archivos.</param>
/// <param name="MediaUrls">Hasta 10 URL públicas de archivos separadas por <c>;</c> (imagen, video, audio, PDF, Office, vCard…).</param>
public sealed record EnviarWhatsappTwilioRequest(
    string? AccountSid,
    string? AuthToken,
    string? FromNumber,
    string? To,
    string? Message,
    string? MediaUrls)
{
    // El ToString generado por el record incluiría el Auth Token en cualquier log.
    public override string ToString() => $"{nameof(EnviarWhatsappTwilioRequest)} {{ AccountSid = {AccountSid}, FromNumber = {FromNumber}, To = {To} }}";
}

/// <summary>
/// Solicitud de <c>POST /api/twilio/whatsapp/plantilla/enviar</c>. Sustituye a
/// <c>dbo.CRMTwilioEnviarWhatsappTemplate</c> (<c>Auth.SendCampaingTwilioWhatsappTemplate</c> →
/// <c>TwilioWhatsappService.SendWhatsappTemplateMessage</c>).
/// </summary>
/// <remarks>Mismos parámetros y formato que la función de SQL Server.</remarks>
/// <param name="AccountSid">Account SID de Twilio (<c>AC</c> + 32 caracteres hexadecimales).</param>
/// <param name="AuthToken">Auth Token de la cuenta.</param>
/// <param name="FromNumber">Número de WhatsApp de Twilio en formato E.164, con o sin el prefijo <c>whatsapp:</c>.</param>
/// <param name="To">Celular de México: 10 dígitos, con o sin <c>52</c>/<c>521</c>/<c>+52</c> y separadores; se envía como <c>+521</c> + 10 dígitos, como el CLR.</param>
/// <param name="ContentSid">Plantilla aprobada de Twilio Content (<c>HX</c> + 32 caracteres hexadecimales).</param>
/// <param name="VariablesJson">Variables de la plantilla como objeto JSON, p. ej. <c>{"1":"Alfredo","2":"FOLIO-123"}</c>; opcional.</param>
public sealed record EnviarPlantillaWhatsappTwilioRequest(
    string? AccountSid,
    string? AuthToken,
    string? FromNumber,
    string? To,
    string? ContentSid,
    string? VariablesJson)
{
    // El ToString generado por el record incluiría el Auth Token en cualquier log.
    public override string ToString() => $"{nameof(EnviarPlantillaWhatsappTwilioRequest)} {{ AccountSid = {AccountSid}, FromNumber = {FromNumber}, To = {To}, ContentSid = {ContentSid} }}";
}

/// <summary>
/// Mensaje que Twilio aceptó (los mismos datos que devolvía el CLR en su JSON de éxito). Que Twilio lo
/// acepte no garantiza la entrega: el estatus inicial suele ser <c>queued</c> o <c>accepted</c>.
/// </summary>
/// <param name="Sid">Id. del mensaje en Twilio (<c>SM…</c> o <c>MM…</c>).</param>
/// <param name="Estatus">Estatus inicial que informó Twilio.</param>
/// <param name="Para">Destino tal como lo registró Twilio.</param>
/// <param name="De">Origen tal como lo registró Twilio.</param>
/// <param name="FechaCreacion">Fecha de creación en el formato de Twilio (RFC 2822).</param>
public sealed record MensajeTwilioResponse(string Sid, string? Estatus, string? Para, string? De, string? FechaCreacion);
