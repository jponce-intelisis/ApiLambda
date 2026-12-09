using ApiLambda.Contracts.Correo;

namespace ApiLambda.Application.Abstracciones;

/// <summary>
/// Acceso a Microsoft Graph con las credenciales de una aplicación de Microsoft Entra ID. La
/// implementación vive en Infrastructure para que Application no dependa de HTTP ni de OAuth.
/// </summary>
public interface IClienteOutlook
{
    /// <summary>
    /// Obtiene un access token de Microsoft Graph con el flujo client credentials.
    /// </summary>
    Task<AccesoOutlook> ObtenerAccesoAsync(CredencialesOutlook credenciales, CancellationToken cancellationToken);

    /// <summary>
    /// Envía <paramref name="mensaje"/> desde el buzón <see cref="MensajeOutlook.Remitente"/>.
    /// </summary>
    /// <returns>
    /// <see langword="null"/> si Microsoft aceptó el mensaje; en caso contrario, el motivo del
    /// rechazo redactado para el usuario final.
    /// </returns>
    Task<string?> EnviarAsync(string tokenAcceso, MensajeOutlook mensaje, CancellationToken cancellationToken);
}

/// <summary>
/// Credenciales de la aplicación registrada en el tenant.
/// </summary>
public sealed record CredencialesOutlook(string TenantId, string ClientId, string ClientSecret)
{
    // El ToString generado por el record incluiría el secreto en cualquier log.
    public override string ToString() => $"{nameof(CredencialesOutlook)} {{ TenantId = {TenantId}, ClientId = {ClientId} }}";
}

/// <summary>
/// Resultado de <see cref="IClienteOutlook.ObtenerAccesoAsync"/>: el token o el motivo por el que no se obtuvo.
/// </summary>
public sealed record AccesoOutlook(string? TokenAcceso, string? Motivo)
{
    // El ToString generado por el record incluiría el token en cualquier log.
    public override string ToString() => $"{nameof(AccesoOutlook)} {{ Obtenido = {TokenAcceso is not null}, Motivo = {Motivo} }}";
}

/// <summary>
/// Mensaje ya validado y normalizado que se entrega a <see cref="IClienteOutlook.EnviarAsync"/>.
/// </summary>
/// <param name="Remitente">Buzón desde el que se envía (UPN o Id. de objeto).</param>
/// <param name="Para">Destinatarios sin duplicados, una dirección por elemento.</param>
public sealed record MensajeOutlook(
    string Remitente,
    IReadOnlyList<string> Para,
    string Asunto,
    string Cuerpo,
    IReadOnlyList<AdjuntoCorreo> Adjuntos);
