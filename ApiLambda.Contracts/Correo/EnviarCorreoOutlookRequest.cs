namespace ApiLambda.Contracts.Correo;

/// <summary>
/// Solicitud de <c>POST /api/correo/outlook/enviar</c>. Sustituye a la función CLR
/// <c>CLR_Outlook.Outlook360Service.SendMail</c>: envía con Microsoft Graph desde el buzón
/// <paramref name="Remitente"/> usando las credenciales de una aplicación de Microsoft Entra ID
/// (client credentials, permiso de aplicación <c>Mail.Send</c>).
/// </summary>
/// <param name="TenantId">Id. o dominio del tenant de Microsoft 365, p. ej. <c>contoso.onmicrosoft.com</c>.</param>
/// <param name="ClientId">Id. de aplicación (cliente) registrada en el tenant.</param>
/// <param name="ClientSecret">Valor del secreto de cliente de la aplicación.</param>
/// <param name="Remitente">Buzón desde el que se envía: dirección (UPN) o Id. de objeto del usuario.</param>
/// <param name="Para">Destinatarios de un único mensaje. Cada elemento admite varias direcciones separadas por <c>;</c>.</param>
/// <param name="Asunto">Asunto del mensaje.</param>
/// <param name="Cuerpo">Cuerpo del mensaje en HTML.</param>
/// <param name="Adjuntos">Archivos adjuntos; en total no deben superar 3 MB.</param>
public sealed record EnviarCorreoOutlookRequest(
    string TenantId,
    string ClientId,
    string ClientSecret,
    string Remitente,
    IReadOnlyList<string> Para,
    string? Asunto = null,
    string? Cuerpo = null,
    IReadOnlyList<AdjuntoCorreo>? Adjuntos = null)
{
    // El ToString generado por el record incluiría el secreto en cualquier log.
    public override string ToString() =>
        $"{nameof(EnviarCorreoOutlookRequest)} {{ TenantId = {TenantId}, ClientId = {ClientId}, Remitente = {Remitente} }}";
}
