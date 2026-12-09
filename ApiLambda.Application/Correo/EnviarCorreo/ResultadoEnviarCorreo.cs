using ApiLambda.Contracts.Correo;

namespace ApiLambda.Application.Correo.EnviarCorreo;

/// <summary>
/// Resultado de <see cref="EnviarCorreoHandler"/>; el Endpoint lo traduce a la respuesta HTTP.
/// </summary>
public abstract record ResultadoEnviarCorreo;

/// <summary>El servidor SMTP aceptó el mensaje.</summary>
public sealed record CorreoEnviado(EnviarCorreoResponse Respuesta) : ResultadoEnviarCorreo;

/// <summary>La solicitud tiene datos inválidos; no se intentó el envío.</summary>
/// <param name="Errores">Mensajes por campo, con el nombre de la propiedad JSON como clave.</param>
public sealed record CorreoInvalido(IReadOnlyDictionary<string, string[]> Errores) : ResultadoEnviarCorreo;

/// <summary>El servidor SMTP rechazó el mensaje o no se pudo contactar.</summary>
/// <param name="Motivo">Explicación para el usuario final, sin detalle técnico.</param>
public sealed record CorreoRechazado(string Motivo) : ResultadoEnviarCorreo;
