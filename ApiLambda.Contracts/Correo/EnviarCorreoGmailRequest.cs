namespace ApiLambda.Contracts.Correo;

/// <summary>
/// Solicitud de <c>POST /api/correo/gmail/enviar</c>. Sustituye a la función CLR
/// <c>CLR_GMAIL.GmailWorkspace.CorreoEnvia</c>: envía con la API de Gmail desde el buzón
/// <paramref name="Usuario"/> de Google Workspace, suplantándolo con una cuenta de servicio con
/// delegación de todo el dominio (alcance <c>https://www.googleapis.com/auth/gmail.send</c>).
/// </summary>
/// <param name="CuentaServicio">Contenido del archivo JSON de la clave de la cuenta de servicio (<c>client_email</c>, <c>private_key</c>).</param>
/// <param name="Usuario">Buzón de Google Workspace que envía el correo (usuario suplantado).</param>
/// <param name="Para">Destinatarios de un único mensaje. Cada elemento admite varias direcciones separadas por <c>;</c> o <c>,</c> y la forma <c>Nombre &lt;correo&gt;</c>.</param>
/// <param name="Remitente">Cabecera From: <c>correo</c> o <c>Nombre &lt;correo&gt;</c>. Si se omite, se usa <paramref name="Usuario"/>. Gmail sustituye una dirección que no sea del usuario ni un alias suyo.</param>
/// <param name="Asunto">Asunto del mensaje.</param>
/// <param name="Cuerpo">Cuerpo del mensaje en HTML.</param>
/// <param name="Adjuntos">Archivos adjuntos; en total no deben superar 18 MB. Un adjunto sin nombre se llama <c>Adjunto_&lt;n&gt;</c> con la extensión que indique su contenido.</param>
public sealed record EnviarCorreoGmailRequest(
    string CuentaServicio,
    string Usuario,
    IReadOnlyList<string> Para,
    string? Remitente = null,
    string? Asunto = null,
    string? Cuerpo = null,
    IReadOnlyList<AdjuntoCorreo>? Adjuntos = null)
{
    // El ToString generado por el record incluiría la clave privada en cualquier log.
    public override string ToString() =>
        $"{nameof(EnviarCorreoGmailRequest)} {{ Usuario = {Usuario}, Remitente = {Remitente} }}";
}
