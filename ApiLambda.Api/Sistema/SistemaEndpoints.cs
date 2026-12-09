using ApiLambda.Application.Sistema.ObtenerEstado;

namespace ApiLambda.Api.Sistema;

/// <summary>
/// Endpoints del módulo Sistema.
/// </summary>
public static class SistemaEndpoints
{
    public static IEndpointRouteBuilder MapSistemaEndpoints(this IEndpointRouteBuilder rutas)
    {
        var grupo = rutas.MapGroup("/sistema").WithTags("Sistema");

        grupo.MapGet("/estado", (ObtenerEstadoSistemaHandler handler) => TypedResults.Ok(handler.Handle()))
            .WithName("ObtenerEstadoSistema")
            .WithSummary("Versión y estado operativo de ApiLambda.");

        return rutas;
    }
}
