using System.Diagnostics;
using ApiLambda.Api.Configuracion;
using ApiLambda.Api.Seguridad;
using ApiLambda.Application.Meta;
using ApiLambda.Application.Meta.ActualizarEstatusAnuncioMeta;
using ApiLambda.Application.Meta.ConsultarEstatusAnuncioMeta;
using ApiLambda.Application.Meta.ConsultarProspectosMeta;
using ApiLambda.Application.Meta.CrearAnuncioMeta;
using ApiLambda.Contracts.Meta;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ApiLambda.Api.Meta;

/// <summary>
/// Endpoints del módulo Meta (anuncios de clientes potenciales en Facebook e Instagram).
/// </summary>
/// <remarks>
/// Todas las operaciones son POST, incluidas las consultas, porque el access token viaja en el
/// cuerpo y no debe quedar en la URL.
/// </remarks>
public static class MetaEndpoints
{
    private const string DescripcionErrores = "400: datos inválidos (no se contacta a Meta). 502: Meta rechazó el token o la operación, o no respondió; `detail` explica el motivo para el usuario final.";

    public static IEndpointRouteBuilder MapMetaEndpoints(this IEndpointRouteBuilder rutas)
    {
        var grupo = rutas.MapGroup("/meta/anuncios").WithTags("Meta");

        grupo.MapPost("/crear", CrearAsync)
            .WithName("CrearAnuncioMeta")
            .RequiereCredencialesCifradas("accessToken")
            .WithSummary("Crea un anuncio de clientes potenciales: formulario instantáneo, campaña, conjunto de anuncios, imagen, creativo y anuncio en pausa.")
            .WithRequestTimeout(ResilienciaOptions.PoliticaOperacionLarga)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithDescription($"{DescripcionErrores} Si un paso falla después de crear objetos en Meta, el 502 los lista en `creados` (Meta no los revierte).");

        grupo.MapPost("/estatus/consultar", ConsultarEstatusAsync)
            .WithName("ConsultarEstatusAnuncioMeta")
            .RequiereCredencialesCifradas("accessToken")
            .WithSummary("Consulta el estatus efectivo de un anuncio, conjunto de anuncios o campaña.")
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithDescription(DescripcionErrores);

        grupo.MapPost("/estatus/actualizar", ActualizarEstatusAsync)
            .WithName("ActualizarEstatusAnuncioMeta")
            .RequiereCredencialesCifradas("accessToken")
            .WithSummary("Activa, pausa, archiva o elimina un anuncio, conjunto de anuncios o campaña.")
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithDescription(DescripcionErrores);

        grupo.MapPost("/prospectos/consultar", ConsultarProspectosAsync)
            .WithName("ConsultarProspectosMeta")
            .RequiereCredencialesCifradas("accessToken")
            .WithSummary("Obtiene los prospectos del formulario instantáneo de un anuncio, un elemento por campo y valor.")
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithDescription(DescripcionErrores);

        return rutas;
    }

    private static async Task<Results<Ok<CrearAnuncioMetaResponse>, ValidationProblem, ProblemHttpResult>> CrearAsync(
        CrearAnuncioMetaRequest solicitud,
        CrearAnuncioMetaHandler handler,
        CancellationToken cancellationToken) =>
        Responder(await handler.HandleAsync(solicitud, cancellationToken));

    private static async Task<Results<Ok<EstatusAnuncioMetaResponse>, ValidationProblem, ProblemHttpResult>> ConsultarEstatusAsync(
        ConsultarEstatusAnuncioMetaRequest solicitud,
        ConsultarEstatusAnuncioMetaHandler handler,
        CancellationToken cancellationToken) =>
        Responder(await handler.HandleAsync(solicitud, cancellationToken));

    private static async Task<Results<Ok<EstatusAnuncioMetaResponse>, ValidationProblem, ProblemHttpResult>> ActualizarEstatusAsync(
        ActualizarEstatusAnuncioMetaRequest solicitud,
        ActualizarEstatusAnuncioMetaHandler handler,
        CancellationToken cancellationToken) =>
        Responder(await handler.HandleAsync(solicitud, cancellationToken));

    private static async Task<Results<Ok<ProspectosMetaResponse>, ValidationProblem, ProblemHttpResult>> ConsultarProspectosAsync(
        ConsultarProspectosMetaRequest solicitud,
        ConsultarProspectosMetaHandler handler,
        CancellationToken cancellationToken) =>
        Responder(await handler.HandleAsync(solicitud, cancellationToken));

    private static Results<Ok<T>, ValidationProblem, ProblemHttpResult> Responder<T>(ResultadoMeta<T> resultado) =>
        resultado switch
        {
            OperacionMetaCorrecta<T> correcta => TypedResults.Ok(correcta.Respuesta),
            SolicitudMetaInvalida<T> invalida => TypedResults.ValidationProblem(
                invalida.Errores,
                title: "Los datos de la solicitud a Meta no son válidos."),
            OperacionMetaRechazada<T> rechazada => TypedResults.Problem(
                detail: rechazada.Motivo,
                statusCode: StatusCodes.Status502BadGateway,
                title: "Meta no completó la operación.",
                extensions: rechazada.Creados is null ? null : new Dictionary<string, object?> { ["creados"] = rechazada.Creados }),
            _ => throw new UnreachableException($"Resultado no contemplado: {resultado.GetType().Name}"),
        };
}
