namespace ApiLambda.Contracts.Correo;

/// <summary>
/// Respuesta de <c>POST /api/correo/enviar</c> cuando el servidor SMTP aceptó el mensaje.
/// </summary>
/// <param name="Destinatarios">Total de direcciones distintas en Para y Copia.</param>
/// <param name="FechaEnvioUtc">Fecha y hora UTC en que el servidor SMTP aceptó el mensaje.</param>
public sealed record EnviarCorreoResponse(int Destinatarios, DateTime FechaEnvioUtc);
