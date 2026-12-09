using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Sistema;

namespace ApiLambda.Application.Sistema.ObtenerEstado;

/// <summary>
/// Caso de uso: informa la versión y el estado operativo de ApiLambda.
/// </summary>
/// <remarks>
/// Si el proceso puede ejecutar este código, está en línea; el estado de las
/// dependencias externas se expone por separado mediante Health Checks.
/// </remarks>
public sealed class ObtenerEstadoSistemaHandler(IInformacionAplicacion informacion, TimeProvider reloj)
{
    public EstadoSistemaResponse Handle() => new(
        Nombre: informacion.Nombre,
        Version: informacion.Version,
        Estatus: EstatusSistema.Online,
        Entorno: informacion.Entorno,
        FechaUtc: reloj.GetUtcNow().UtcDateTime);
}
