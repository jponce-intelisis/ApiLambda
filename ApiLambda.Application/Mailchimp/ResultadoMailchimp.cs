namespace ApiLambda.Application.Mailchimp;

/// <summary>
/// Resultado de los handlers del módulo Mailchimp; el Endpoint lo traduce a la respuesta HTTP.
/// </summary>
public abstract record ResultadoMailchimp<T>;

/// <summary>Mailchimp completó la operación.</summary>
public sealed record OperacionMailchimpCorrecta<T>(T Respuesta) : ResultadoMailchimp<T>;

/// <summary>La solicitud tiene datos inválidos; no se contactó a Mailchimp.</summary>
/// <param name="Errores">Mensajes por campo, con el nombre de la propiedad JSON como clave.</param>
public sealed record SolicitudMailchimpInvalida<T>(IReadOnlyDictionary<string, string[]> Errores) : ResultadoMailchimp<T>;

/// <summary>Mailchimp rechazó la operación o no respondió.</summary>
/// <param name="Motivo">Explicación para el usuario final.</param>
/// <param name="Creados">Objetos que sí se crearon en Mailchimp antes del fallo (nombre → Id.), para revisarlos o eliminarlos.</param>
public sealed record OperacionMailchimpRechazada<T>(string Motivo, IReadOnlyDictionary<string, string>? Creados = null) : ResultadoMailchimp<T>;
