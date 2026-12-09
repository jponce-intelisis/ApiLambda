namespace ApiLambda.Application.Meta;

/// <summary>
/// Resultado de los handlers del módulo Meta; el Endpoint lo traduce a la respuesta HTTP.
/// </summary>
public abstract record ResultadoMeta<T>;

/// <summary>Meta completó la operación.</summary>
public sealed record OperacionMetaCorrecta<T>(T Respuesta) : ResultadoMeta<T>;

/// <summary>La solicitud tiene datos inválidos; no se contactó a Meta.</summary>
/// <param name="Errores">Mensajes por campo, con el nombre de la propiedad JSON como clave.</param>
public sealed record SolicitudMetaInvalida<T>(IReadOnlyDictionary<string, string[]> Errores) : ResultadoMeta<T>;

/// <summary>Meta rechazó la operación o no respondió.</summary>
/// <param name="Motivo">Explicación para el usuario final.</param>
/// <param name="Creados">Objetos que sí se crearon antes del fallo (nombre → Id.), para limpiarlos o reutilizarlos.</param>
public sealed record OperacionMetaRechazada<T>(string Motivo, IReadOnlyDictionary<string, string>? Creados = null) : ResultadoMeta<T>;

/// <summary>
/// Acumula errores de validación por campo conservando el orden en que se detectan.
/// </summary>
internal sealed class ErroresValidacion
{
    private readonly Dictionary<string, List<string>> _errores = [];

    public bool HayErrores => _errores.Count > 0;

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

    public SolicitudMetaInvalida<T> ComoResultado<T>() => new(_errores.ToDictionary(e => e.Key, e => e.Value.ToArray()));
}
