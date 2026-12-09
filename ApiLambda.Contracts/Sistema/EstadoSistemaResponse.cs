namespace ApiLambda.Contracts.Sistema;

/// <summary>
/// Respuesta de <c>GET /api/sistema/estado</c>.
/// </summary>
/// <param name="Nombre">Nombre del producto.</param>
/// <param name="Version">Versión semántica de la API.</param>
/// <param name="Estatus">Estado operativo; ver <see cref="EstatusSistema"/>.</param>
/// <param name="Entorno">Entorno de ejecución (Development, Staging, Production...).</param>
/// <param name="FechaUtc">Fecha y hora UTC en que se generó la respuesta.</param>
public sealed record EstadoSistemaResponse(
    string Nombre,
    string Version,
    string Estatus,
    string Entorno,
    DateTime FechaUtc);
