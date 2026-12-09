using System.Diagnostics;
using ApiLambda.Api.Configuracion;
using ApiLambda.Api.Seguridad;
using ApiLambda.Application.Mailchimp;
using ApiLambda.Application.Mailchimp.EnviarCampanaMailchimp;
using ApiLambda.Contracts.Mailchimp;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ApiLambda.Api.Mailchimp;

/// <summary>
/// Endpoints del módulo Mailchimp (campañas de correo).
/// </summary>
public static class MailchimpEndpoints
{
    public static IEndpointRouteBuilder MapMailchimpEndpoints(this IEndpointRouteBuilder rutas)
    {
        var grupo = rutas.MapGroup("/mailchimp/campanas").WithTags("Mailchimp");

        // Registra un contacto por destinatario antes de crear la campaña: con listas largas supera
        // el timeout estándar de 30 s.
        grupo.MapPost("/enviar", EnviarAsync)
            .WithName("EnviarCampanaMailchimp")
            .RequiereCredencialesCifradas("apiKey")
            .WithSummary("Registra los destinatarios en la primera audiencia de la cuenta, crea un segmento con ellos y les envía una campaña HTML.")
            .WithRequestTimeout(ResilienciaOptions.PoliticaOperacionLarga)
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithDescription("400: datos inválidos (no se contacta a Mailchimp). 502: Mailchimp rechazó la API key o un paso, o no respondió; `detail` explica el motivo y, si ya se habían creado el segmento o la campaña, `creados` los lista (la campaña queda como borrador). Los destinatarios con dirección inválida o rechazados por Mailchimp se omiten y se listan en `omitidos` de la respuesta 200.");

        return rutas;
    }

    private static async Task<Results<Ok<EnviarCampanaMailchimpResponse>, ValidationProblem, ProblemHttpResult>> EnviarAsync(
        EnviarCampanaMailchimpRequest solicitud,
        EnviarCampanaMailchimpHandler handler,
        CancellationToken cancellationToken) =>
        Responder(await handler.HandleAsync(solicitud, cancellationToken));

    private static Results<Ok<T>, ValidationProblem, ProblemHttpResult> Responder<T>(ResultadoMailchimp<T> resultado) =>
        resultado switch
        {
            OperacionMailchimpCorrecta<T> correcta => TypedResults.Ok(correcta.Respuesta),
            SolicitudMailchimpInvalida<T> invalida => TypedResults.ValidationProblem(
                invalida.Errores,
                title: "Los datos de la campaña de Mailchimp no son válidos."),
            OperacionMailchimpRechazada<T> rechazada => TypedResults.Problem(
                detail: rechazada.Motivo,
                statusCode: StatusCodes.Status502BadGateway,
                title: "Mailchimp no completó la operación.",
                extensions: rechazada.Creados is null ? null : new Dictionary<string, object?> { ["creados"] = rechazada.Creados }),
            _ => throw new UnreachableException($"Resultado no contemplado: {resultado.GetType().Name}"),
        };
}
