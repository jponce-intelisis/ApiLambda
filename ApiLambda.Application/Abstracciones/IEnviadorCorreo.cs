namespace ApiLambda.Application.Abstracciones;

/// <summary>
/// Entrega de mensajes a un servidor SMTP. La implementación vive en Infrastructure
/// para que Application no dependa del transporte.
/// </summary>
public interface IEnviadorCorreo
{
    /// <summary>
    /// Envía <paramref name="mensaje"/>.
    /// </summary>
    /// <returns>
    /// <see langword="null"/> si el servidor aceptó el mensaje; en caso contrario, el motivo
    /// del rechazo redactado para el usuario final, sin detalle técnico.
    /// </returns>
    Task<string?> EnviarAsync(MensajeCorreo mensaje, CancellationToken cancellationToken);
}
