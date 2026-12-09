namespace ApiLambda.Application.Abstracciones;

/// <summary>
/// Acceso a la Marketing API 3.0 de Mailchimp. La implementación vive en Infrastructure para que
/// Application no dependa de HTTP.
/// </summary>
/// <remarks>
/// Cada operación devuelve <see cref="RespuestaMailchimp"/>: el Id. que devolvió Mailchimp o el motivo
/// del rechazo redactado para el usuario final.
/// </remarks>
public interface IClienteMailchimp
{
    /// <summary><c>GET /lists</c>; el valor es el Id. de la primera audiencia de la cuenta.</summary>
    Task<RespuestaMailchimp> ObtenerPrimeraAudienciaAsync(CuentaMailchimp cuenta, CancellationToken cancellationToken);

    /// <summary>
    /// <c>PUT /lists/{audiencia}/members/{hash}</c>: agrega el contacto como suscrito o actualiza su
    /// nombre si ya existe, sin cambiar su estatus de suscripción.
    /// </summary>
    Task<RegistroContactoMailchimp> RegistrarContactoAsync(CuentaMailchimp cuenta, string audienciaId, ContactoMailchimp contacto, CancellationToken cancellationToken);

    /// <summary><c>POST /lists/{audiencia}/segments</c> con un segmento estático; el valor es el Id. del segmento.</summary>
    Task<RespuestaMailchimp> CrearSegmentoAsync(CuentaMailchimp cuenta, string audienciaId, string nombre, IReadOnlyList<string> correos, CancellationToken cancellationToken);

    /// <summary><c>POST /campaigns</c> de tipo <c>regular</c>; el valor es el Id. de la campaña.</summary>
    Task<RespuestaMailchimp> CrearCampanaAsync(CuentaMailchimp cuenta, CampanaMailchimp campana, CancellationToken cancellationToken);

    /// <summary><c>PUT /campaigns/{campana}/content</c>; el valor es el Id. de la campaña.</summary>
    Task<RespuestaMailchimp> AsignarContenidoAsync(CuentaMailchimp cuenta, string campanaId, string html, CancellationToken cancellationToken);

    /// <summary><c>POST /campaigns/{campana}/actions/send</c>; el valor es el Id. de la campaña.</summary>
    Task<RespuestaMailchimp> EnviarCampanaAsync(CuentaMailchimp cuenta, string campanaId, CancellationToken cancellationToken);
}

/// <summary>
/// API key de Mailchimp y el centro de datos al que pertenece (sufijo de la clave, p. ej. <c>us21</c>).
/// </summary>
public sealed record CuentaMailchimp(string ApiKey, string CentroDatos)
{
    // El ToString generado por el record incluiría la API key en cualquier log.
    public override string ToString() => $"{nameof(CuentaMailchimp)} {{ CentroDatos = {CentroDatos} }}";
}

/// <summary>Id. devuelto por Mailchimp o motivo del rechazo; exactamente uno de los dos no es nulo.</summary>
public sealed record RespuestaMailchimp(string? Valor, string? Motivo)
{
    public static RespuestaMailchimp Correcta(string valor) => new(valor, null);

    public static RespuestaMailchimp Rechazada(string motivo) => new(null, motivo);
}

/// <summary>Destinatario ya normalizado.</summary>
/// <param name="Correo">Dirección tal como la indicó el llamante (Mailchimp la compara sin distinguir mayúsculas).</param>
/// <param name="Nombre">Campo <c>FNAME</c>.</param>
/// <param name="Apellido">Campo <c>LNAME</c>.</param>
public sealed record ContactoMailchimp(string Correo, string Nombre, string Apellido);

/// <summary>Resultado de registrar un contacto.</summary>
public enum EstadoRegistroContacto
{
    /// <summary>Mailchimp agregó o actualizó el contacto.</summary>
    Registrado,

    /// <summary>Mailchimp rechazó solo este contacto (HTTP 400); el CLR lo omitía y seguía con los demás.</summary>
    Omitido,

    /// <summary>Falló la llamada (API key, cuenta, conexión); no tiene sentido seguir.</summary>
    Fallido,
}

/// <summary>Resultado de <see cref="IClienteMailchimp.RegistrarContactoAsync"/>.</summary>
/// <param name="Motivo">Nulo si el contacto quedó registrado.</param>
public sealed record RegistroContactoMailchimp(EstadoRegistroContacto Estado, string? Motivo)
{
    public static RegistroContactoMailchimp Registrado { get; } = new(EstadoRegistroContacto.Registrado, null);
}

/// <summary>Campaña regular dirigida a un segmento guardado de la audiencia.</summary>
public sealed record CampanaMailchimp(
    string AudienciaId,
    long SegmentoId,
    string Asunto,
    string NombreRemitente,
    string ResponderA);
