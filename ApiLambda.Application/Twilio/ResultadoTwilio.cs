namespace ApiLambda.Application.Twilio;

/// <summary>
/// Resultado de los handlers del módulo Twilio; el Endpoint lo traduce a la respuesta HTTP.
/// </summary>
public abstract record ResultadoTwilio<T>;

/// <summary>Twilio aceptó el mensaje.</summary>
public sealed record OperacionTwilioCorrecta<T>(T Respuesta) : ResultadoTwilio<T>;

/// <summary>La solicitud tiene datos inválidos; no se contactó a Twilio.</summary>
/// <param name="Errores">Mensajes por campo, con el nombre de la propiedad JSON como clave.</param>
public sealed record SolicitudTwilioInvalida<T>(IReadOnlyDictionary<string, string[]> Errores) : ResultadoTwilio<T>;

/// <summary>Twilio rechazó el mensaje o no respondió.</summary>
/// <param name="Motivo">Explicación para el usuario final.</param>
public sealed record OperacionTwilioRechazada<T>(string Motivo) : ResultadoTwilio<T>;
