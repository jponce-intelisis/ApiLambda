using System.Diagnostics;
using ApiLambda.Api.Seguridad;
using ApiLambda.Application.Twilio;
using ApiLambda.Application.Twilio.EnviarPlantillaWhatsappTwilio;
using ApiLambda.Application.Twilio.EnviarSmsTwilio;
using ApiLambda.Application.Twilio.EnviarWhatsappTwilio;
using ApiLambda.Contracts.Twilio;
using Microsoft.AspNetCore.Http.HttpResults;

namespace ApiLambda.Api.Twilio;

/// <summary>
/// Endpoints del módulo Twilio (SMS y WhatsApp).
/// </summary>
public static class TwilioEndpoints
{
    private const string DescripcionErrores = "400: datos inválidos (no se contacta a Twilio). 502: Twilio rechazó las credenciales o el mensaje, o no respondió; `detail` explica el motivo para el usuario final. Un 200 indica que Twilio aceptó el mensaje, no que se entregó.";

    public static IEndpointRouteBuilder MapTwilioEndpoints(this IEndpointRouteBuilder rutas)
    {
        var grupo = rutas.MapGroup("/twilio").WithTags("Twilio");

        grupo.MapPost("/sms/enviar", EnviarSmsAsync)
            .WithName("EnviarSmsTwilio")
            .RequiereCredencialesCifradas("accountSid", "authToken")
            .WithSummary("Envía un SMS con Twilio.")
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithDescription(DescripcionErrores);

        grupo.MapPost("/whatsapp/enviar", EnviarWhatsappAsync)
            .WithName("EnviarWhatsappTwilio")
            .RequiereCredencialesCifradas("accountSid", "authToken")
            .WithSummary("Envía un mensaje de WhatsApp de texto libre, con hasta 10 archivos, con Twilio.")
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithDescription($"WhatsApp solo admite texto libre dentro de las 24 horas siguientes al último mensaje del cliente. {DescripcionErrores}");

        grupo.MapPost("/whatsapp/plantilla/enviar", EnviarPlantillaAsync)
            .WithName("EnviarPlantillaWhatsappTwilio")
            .RequiereCredencialesCifradas("accountSid", "authToken")
            .WithSummary("Envía una plantilla aprobada de WhatsApp (Twilio Content) a un celular de México.")
            .ProducesProblem(StatusCodes.Status502BadGateway)
            .WithDescription(DescripcionErrores);

        return rutas;
    }

    private static async Task<Results<Ok<MensajeTwilioResponse>, ValidationProblem, ProblemHttpResult>> EnviarSmsAsync(
        EnviarSmsTwilioRequest solicitud,
        EnviarSmsTwilioHandler handler,
        CancellationToken cancellationToken) =>
        Responder(await handler.HandleAsync(solicitud, cancellationToken));

    private static async Task<Results<Ok<MensajeTwilioResponse>, ValidationProblem, ProblemHttpResult>> EnviarWhatsappAsync(
        EnviarWhatsappTwilioRequest solicitud,
        EnviarWhatsappTwilioHandler handler,
        CancellationToken cancellationToken) =>
        Responder(await handler.HandleAsync(solicitud, cancellationToken));

    private static async Task<Results<Ok<MensajeTwilioResponse>, ValidationProblem, ProblemHttpResult>> EnviarPlantillaAsync(
        EnviarPlantillaWhatsappTwilioRequest solicitud,
        EnviarPlantillaWhatsappTwilioHandler handler,
        CancellationToken cancellationToken) =>
        Responder(await handler.HandleAsync(solicitud, cancellationToken));

    private static Results<Ok<T>, ValidationProblem, ProblemHttpResult> Responder<T>(ResultadoTwilio<T> resultado) =>
        resultado switch
        {
            OperacionTwilioCorrecta<T> correcta => TypedResults.Ok(correcta.Respuesta),
            SolicitudTwilioInvalida<T> invalida => TypedResults.ValidationProblem(
                invalida.Errores,
                title: "Los datos del mensaje de Twilio no son válidos."),
            OperacionTwilioRechazada<T> rechazada => TypedResults.Problem(
                detail: rechazada.Motivo,
                statusCode: StatusCodes.Status502BadGateway,
                title: "Twilio no aceptó el mensaje."),
            _ => throw new UnreachableException($"Resultado no contemplado: {resultado.GetType().Name}"),
        };
}
