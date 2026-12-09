namespace ApiLambda.Contracts.Mailchimp;

/// <summary>
/// Solicitud de <c>POST /api/mailchimp/campanas/enviar</c>. Sustituye a la función CLR
/// <c>dbo.CRMMailchimpEnviarCorreo</c> (<c>Auth.SendCampaingMailChimp</c> →
/// <c>MailchimpCampaignService.SendCampaignAsync</c>): registra los contactos en la primera audiencia
/// de la cuenta, crea con ellos un segmento estático, crea la campaña, le asigna el HTML y la envía.
/// </summary>
/// <remarks>
/// Los campos y su formato son los mismos siete parámetros de la función de SQL Server, en el mismo
/// orden, para que la función PostgreSQL <c>crmmailchimpenviarcorreo</c> los pase sin transformarlos.
/// </remarks>
/// <param name="Subject">Asunto de la campaña.</param>
/// <param name="FromName">Nombre del remitente que ven los destinatarios.</param>
/// <param name="ReplyTo">Dirección de respuesta; Mailchimp exige que sea de un dominio verificado.</param>
/// <param name="Email">Direcciones de los destinatarios separadas por <c>;</c>.</param>
/// <param name="Name">Nombres de los destinatarios separados por <c>;</c>, en el mismo orden que <paramref name="Email"/>. La primera palabra es el nombre (<c>FNAME</c>) y el resto el apellido (<c>LNAME</c>).</param>
/// <param name="Html">Contenido HTML de la campaña.</param>
/// <param name="ApiKey">API key de Mailchimp con su centro de datos, p. ej. <c>0123456789abcdef0123456789abcdef-us21</c>.</param>
public sealed record EnviarCampanaMailchimpRequest(
    string? Subject,
    string? FromName,
    string? ReplyTo,
    string? Email,
    string? Name,
    string? Html,
    string? ApiKey)
{
    // El ToString generado por el record incluiría la API key en cualquier log.
    public override string ToString() =>
        $"{nameof(EnviarCampanaMailchimpRequest)} {{ Subject = {Subject}, FromName = {FromName}, ReplyTo = {ReplyTo} }}";
}

/// <summary>
/// Respuesta de <c>POST /api/mailchimp/campanas/enviar</c> cuando Mailchimp aceptó el envío.
/// </summary>
/// <param name="Estatus"><c>sent</c>, como el <c>Status</c> del CLR.</param>
/// <param name="AudienciaId">Audiencia (lista) usada: la primera de la cuenta.</param>
/// <param name="SegmentoId">Segmento estático creado con los destinatarios.</param>
/// <param name="CampanaId">Campaña creada y enviada.</param>
/// <param name="Contactos">Destinatarios incluidos en el segmento.</param>
/// <param name="Omitidos">Destinatarios que no se incluyeron (dirección inválida o rechazada por Mailchimp) y el motivo.</param>
public sealed record EnviarCampanaMailchimpResponse(
    string Estatus,
    string AudienciaId,
    string SegmentoId,
    string CampanaId,
    int Contactos,
    IReadOnlyList<ContactoOmitidoMailchimp> Omitidos);

/// <summary>Destinatario que no se incluyó en la campaña.</summary>
public sealed record ContactoOmitidoMailchimp(string Email, string Motivo);
