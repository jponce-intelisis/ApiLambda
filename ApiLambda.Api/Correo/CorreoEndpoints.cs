using System.Diagnostics;
using ApiLambda.Api.Seguridad;
using ApiLambda.Application.Correo.EnviarCorreo;
using ApiLambda.Application.Correo.EnviarCorreoGmail;
using ApiLambda.Application.Correo.EnviarCorreoOutlook;
using ApiLambda.Contracts.Correo;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ApiLambda.Api.Correo;

/// <summary>
/// Endpoints del módulo Correo.
/// </summary>
public static class CorreoEndpoints
{
    public static IEndpointRouteBuilder MapCorreoEndpoints(this IEndpointRouteBuilder rutas)
    {
        var grupo = rutas.MapGroup("/correo").WithTags("Correo");

        grupo.MapPost("/enviar", EnviarAsync)
            .WithName("EnviarCorreo")
            .RequiereCredencialesCifradas("usuario", "contrasena")
            .WithSummary("Envía un correo HTML por SMTP con la cuenta indicada.")
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithDescription("400: datos inválidos (no se contacta al servidor). 502: el servidor SMTP rechazó el mensaje o no respondió; `detail` explica el motivo para el usuario final.");

        grupo.MapPost("/outlook/enviar", EnviarOutlookAsync)
            .WithName("EnviarCorreoOutlook")
            .RequiereCredencialesCifradas("tenantId", "clientId", "clientSecret")
            .WithSummary("Envía un correo HTML con Microsoft Graph desde un buzón de Microsoft 365 con las credenciales de una aplicación (client credentials).")
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithDescription("Un único mensaje para todos los destinatarios, sin copia en Elementos enviados. 400: datos inválidos (no se contacta a Microsoft). 502: Microsoft rechazó las credenciales o el envío; `detail` explica el motivo para el usuario final.");

        grupo.MapPost("/gmail/enviar", EnviarGmailAsync)
            .WithName("EnviarCorreoGmail")
            .RequiereCredencialesCifradas("cuentaServicio", "usuario")
            .WithSummary("Envía un correo HTML con la API de Gmail desde un buzón de Google Workspace con una cuenta de servicio con delegación de todo el dominio.")
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithDescription("Un único mensaje para todos los destinatarios. 400: datos inválidos, incluida una cuenta de servicio mal formada (no se contacta a Google). 502: Google rechazó la cuenta de servicio o el envío; `detail` explica el motivo para el usuario final.");

        return rutas;
    }

    private static async Task<Results<Ok<EnviarCorreoResponse>, ValidationProblem, ProblemHttpResult>> EnviarAsync(
        EnviarCorreoRequest solicitud,
        EnviarCorreoHandler handler,
        CancellationToken cancellationToken) =>
        Responder(await handler.HandleAsync(solicitud, cancellationToken));

    private static async Task<Results<Ok<EnviarCorreoResponse>, ValidationProblem, ProblemHttpResult>> EnviarOutlookAsync(
        EnviarCorreoOutlookRequest solicitud,
        EnviarCorreoOutlookHandler handler,
        CancellationToken cancellationToken) =>
        Responder(await handler.HandleAsync(solicitud, cancellationToken));

    private static async Task<Results<Ok<EnviarCorreoResponse>, ValidationProblem, ProblemHttpResult>> EnviarGmailAsync(
        EnviarCorreoGmailRequest solicitud,
        EnviarCorreoGmailHandler handler,
        CancellationToken cancellationToken) =>
        Responder(await handler.HandleAsync(solicitud, cancellationToken));

    private static Results<Ok<EnviarCorreoResponse>, ValidationProblem, ProblemHttpResult> Responder(ResultadoEnviarCorreo resultado) =>
        resultado switch
        {
            CorreoEnviado enviado => TypedResults.Ok(enviado.Respuesta),
            CorreoInvalido invalido => TypedResults.ValidationProblem(
                invalido.Errores,
                title: "Los datos del correo no son válidos."),
            CorreoRechazado rechazado => TypedResults.Problem(
                detail: rechazado.Motivo,
                statusCode: StatusCodes.Status502BadGateway,
                title: "No se pudo enviar el correo."),
            _ => throw new UnreachableException($"Resultado no contemplado: {resultado.GetType().Name}"),
        };
}
