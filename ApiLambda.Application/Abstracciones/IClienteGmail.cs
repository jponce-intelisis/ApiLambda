using ApiLambda.Contracts.Correo;

namespace ApiLambda.Application.Abstracciones;

/// <summary>
/// Acceso a la API de Gmail con una cuenta de servicio de Google Cloud que suplanta a un usuario de
/// Google Workspace. La implementación vive en Infrastructure para que Application no dependa de
/// HTTP ni de OAuth.
/// </summary>
public interface IClienteGmail
{
    /// <summary>
    /// Obtiene un access token para enviar como <paramref name="usuario"/> con el flujo JWT bearer
    /// (delegación de todo el dominio).
    /// </summary>
    Task<AccesoGmail> ObtenerAccesoAsync(CuentaServicioGmail cuenta, string usuario, CancellationToken cancellationToken);

    /// <summary>
    /// Envía <paramref name="mensaje"/> desde el buzón <see cref="MensajeGmail.Usuario"/>.
    /// </summary>
    /// <returns>
    /// <see langword="null"/> si Gmail aceptó el mensaje; en caso contrario, el motivo del rechazo
    /// redactado para el usuario final.
    /// </returns>
    Task<string?> EnviarAsync(string tokenAcceso, MensajeGmail mensaje, CancellationToken cancellationToken);
}

/// <summary>
/// Datos de la clave de la cuenta de servicio que se usan para firmar la aserción JWT.
/// </summary>
/// <param name="ClientEmail">Dirección de la cuenta de servicio (<c>client_email</c>).</param>
/// <param name="ClavePrivada">Clave privada RSA en PEM (<c>private_key</c>).</param>
public sealed record CuentaServicioGmail(string ClientEmail, string ClavePrivada)
{
    // El ToString generado por el record incluiría la clave privada en cualquier log.
    public override string ToString() => $"{nameof(CuentaServicioGmail)} {{ ClientEmail = {ClientEmail} }}";
}

/// <summary>
/// Resultado de <see cref="IClienteGmail.ObtenerAccesoAsync"/>: el token o el motivo por el que no se obtuvo.
/// </summary>
public sealed record AccesoGmail(string? TokenAcceso, string? Motivo)
{
    // El ToString generado por el record incluiría el token en cualquier log.
    public override string ToString() => $"{nameof(AccesoGmail)} {{ Obtenido = {TokenAcceso is not null}, Motivo = {Motivo} }}";
}

/// <summary>
/// Mensaje ya validado y normalizado que se entrega a <see cref="IClienteGmail.EnviarAsync"/>.
/// </summary>
/// <param name="Usuario">Buzón suplantado desde el que se envía.</param>
/// <param name="Remitente">Cabecera From: <c>correo</c> o <c>"Nombre" &lt;correo&gt;</c>.</param>
/// <param name="Para">Destinatarios sin duplicados, una dirección (con nombre opcional) por elemento.</param>
/// <param name="Adjuntos">Adjuntos con nombre ya asignado.</param>
public sealed record MensajeGmail(
    string Usuario,
    string Remitente,
    IReadOnlyList<string> Para,
    string Asunto,
    string Cuerpo,
    IReadOnlyList<AdjuntoCorreo> Adjuntos);
