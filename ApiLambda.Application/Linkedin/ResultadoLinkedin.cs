namespace ApiLambda.Application.Linkedin;

/// <summary>
/// Resultado de los handlers del módulo LinkedIn; el Endpoint lo traduce a la respuesta HTTP.
/// </summary>
public abstract record ResultadoLinkedin<T>;

/// <summary>LinkedIn completó la operación.</summary>
public sealed record OperacionLinkedinCorrecta<T>(T Respuesta) : ResultadoLinkedin<T>;

/// <summary>La solicitud tiene datos inválidos; no se contactó a LinkedIn.</summary>
/// <param name="Errores">Mensajes por campo, con el nombre de la propiedad JSON como clave.</param>
public sealed record SolicitudLinkedinInvalida<T>(IReadOnlyDictionary<string, string[]> Errores) : ResultadoLinkedin<T>;

/// <summary>LinkedIn rechazó la operación o no respondió.</summary>
/// <param name="Motivo">Explicación para el usuario final.</param>
/// <param name="Creados">Objetos que sí se crearon antes del fallo (nombre → URN), porque LinkedIn no los revierte.</param>
public sealed record OperacionLinkedinRechazada<T>(string Motivo, IReadOnlyDictionary<string, string>? Creados = null) : ResultadoLinkedin<T>;

/// <summary>
/// Acumula errores de validación por campo conservando el orden en que se detectan.
/// </summary>
internal sealed class ErroresValidacionLinkedin
{
    private readonly Dictionary<string, List<string>> _errores = [];

    public bool HayErrores => _errores.Count > 0;

    public bool HayErroresEn(string campo) => _errores.ContainsKey(campo);

    public void Agregar(string campo, string mensaje)
    {
        if (!_errores.TryGetValue(campo, out var mensajes))
        {
            mensajes = [];
            _errores[campo] = mensajes;
        }

        mensajes.Add(mensaje);
    }

    /// <summary>Exige un texto no vacío y lo devuelve sin espacios a los lados.</summary>
    public string Requerido(string campo, string? valor, string mensaje)
    {
        var texto = valor?.Trim() ?? string.Empty;
        if (texto.Length == 0)
        {
            Agregar(campo, mensaje);
        }

        return texto;
    }

    public SolicitudLinkedinInvalida<T> ComoResultado<T>() => new(_errores.ToDictionary(e => e.Key, e => e.Value.ToArray()));
}
