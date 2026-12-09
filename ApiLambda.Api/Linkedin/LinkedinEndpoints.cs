using System.Diagnostics;
using ApiLambda.Api.Configuracion;
using ApiLambda.Api.Seguridad;
using ApiLambda.Application.Linkedin;
using ApiLambda.Application.Linkedin.CambiarEstadoPublicidadLinkedin;
using ApiLambda.Application.Linkedin.ConsultarEstadoCampanaLinkedin;
using ApiLambda.Application.Linkedin.CrearPublicidadLinkedin;
using ApiLambda.Contracts.Linkedin;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Http.Metadata;

namespace ApiLambda.Api.Linkedin;

/// <summary>
/// Endpoints del módulo LinkedIn (publicidad de generación de contactos en LinkedIn Ads).
/// </summary>
/// <remarks>
/// Todas las operaciones son POST, incluida la consulta, porque las credenciales OAuth viajan en el
/// cuerpo y no deben quedar en la URL.
/// </remarks>
public static class LinkedinEndpoints
{
    /// <summary>
    /// Cuerpo máximo de <c>/crear</c>: 10 imágenes de hasta 10 MB en Base64 (≈ 134 MB) más el resto
    /// de los campos. Los demás Endpoints conservan el límite de Kestrel (30 MB).
    /// </summary>
    public const long TamanoMaximoCuerpoCrear = 150L * 1024 * 1024;

    private const string DescripcionErrores = "400: datos inválidos (no se contacta a LinkedIn). 502: LinkedIn rechazó las credenciales o la operación, o no respondió; `detail` explica el motivo para el usuario final.";

    public static IEndpointRouteBuilder MapLinkedinEndpoints(this IEndpointRouteBuilder rutas)
    {
        var grupo = rutas.MapGroup("/linkedin/campanas").WithTags("LinkedIn");

        grupo.MapPost("/crear", CrearAsync)
            .WithName("CrearPublicidadLinkedin")
            .RequiereCredencialesCifradas("clientId", "clientSecret", "refreshToken")
            .WithSummary("Crea una publicidad de generación de contactos para México: imágenes, formulario de lead gen, grupo de campañas, campaña, post patrocinado, creative y activación.")
            .WithRequestTimeout(ResilienciaOptions.PoliticaOperacionLarga)
            .WithMetadata(new LimiteCuerpo(TamanoMaximoCuerpoCrear))
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithDescription($"{DescripcionErrores} Si un paso falla después de crear objetos en LinkedIn, el 502 los lista en `creados` (LinkedIn no los revierte).");

        grupo.MapPost("/estado/cambiar", CambiarEstadoAsync)
            .WithName("CambiarEstadoPublicidadLinkedin")
            .RequiereCredencialesCifradas("clientId", "clientSecret", "refreshToken")
            .WithSummary("Activa o pausa una publicidad en cascada: grupo de campañas, campaña y creatives.")
            .WithRequestTimeout(ResilienciaOptions.PoliticaOperacionLarga)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithDescription(DescripcionErrores);

        grupo.MapPost("/estado/consultar", ConsultarEstadoAsync)
            .WithName("ConsultarEstadoCampanaLinkedin")
            .RequiereCredencialesCifradas("clientId", "clientSecret", "refreshToken")
            .WithSummary("Consulta el estado de una campaña en español: estado, entrega, objetivo, presupuesto y fechas.")
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithDescription(DescripcionErrores);

        return rutas;
    }

    private static async Task<Results<Ok<CrearPublicidadLinkedinResponse>, ValidationProblem, ProblemHttpResult>> CrearAsync(
        CrearPublicidadLinkedinRequest solicitud,
        CrearPublicidadLinkedinHandler handler,
        CancellationToken cancellationToken) =>
        Responder(await handler.HandleAsync(solicitud, cancellationToken));

    private static async Task<Results<Ok<CambiarEstadoPublicidadLinkedinResponse>, ValidationProblem, ProblemHttpResult>> CambiarEstadoAsync(
        CambiarEstadoPublicidadLinkedinRequest solicitud,
        CambiarEstadoPublicidadLinkedinHandler handler,
        CancellationToken cancellationToken) =>
        Responder(await handler.HandleAsync(solicitud, cancellationToken));

    private static async Task<Results<Ok<EstadoCampanaLinkedinResponse>, ValidationProblem, ProblemHttpResult>> ConsultarEstadoAsync(
        ConsultarEstadoCampanaLinkedinRequest solicitud,
        ConsultarEstadoCampanaLinkedinHandler handler,
        CancellationToken cancellationToken) =>
        Responder(await handler.HandleAsync(solicitud, cancellationToken));

    private static Results<Ok<T>, ValidationProblem, ProblemHttpResult> Responder<T>(ResultadoLinkedin<T> resultado) =>
        resultado switch
        {
            OperacionLinkedinCorrecta<T> correcta => TypedResults.Ok(correcta.Respuesta),
            SolicitudLinkedinInvalida<T> invalida => TypedResults.ValidationProblem(
                invalida.Errores,
                title: "Los datos de la solicitud a LinkedIn no son válidos."),
            OperacionLinkedinRechazada<T> rechazada => TypedResults.Problem(
                detail: rechazada.Motivo,
                statusCode: StatusCodes.Status502BadGateway,
                title: "LinkedIn no completó la operación.",
                extensions: rechazada.Creados is null ? null : new Dictionary<string, object?> { ["creados"] = rechazada.Creados }),
            _ => throw new UnreachableException($"Resultado no contemplado: {resultado.GetType().Name}"),
        };

    /// <summary>Límite del cuerpo de la solicitud por Endpoint; el enrutamiento lo aplica a Kestrel.</summary>
    private sealed class LimiteCuerpo(long maximo) : IRequestSizeLimitMetadata
    {
        public long? MaxRequestBodySize => maximo;
    }
}
