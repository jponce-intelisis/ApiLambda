using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Twilio;

namespace ApiLambda.Tests.Unit.Twilio;

/// <summary>
/// Sustituto de <see cref="IClienteTwilio"/> que guarda los mensajes y responde con un SID fijo o un rechazo.
/// </summary>
public sealed class ClienteTwilioFalso : IClienteTwilio
{
    public string? MotivoRechazo { get; init; }

    public List<(CredencialesTwilio Credenciales, MensajeTwilio Mensaje)> Enviados { get; } = [];

    public Task<RespuestaTwilio> EnviarMensajeAsync(CredencialesTwilio credenciales, MensajeTwilio mensaje, CancellationToken cancellationToken)
    {
        Enviados.Add((credenciales, mensaje));
        return Task.FromResult(MotivoRechazo is null
            ? RespuestaTwilio.Aceptado(new MensajeTwilioResponse("SM123", "queued", mensaje.Para, mensaje.De, "Tue, 10 Nov 2026 18:00:00 +0000"))
            : RespuestaTwilio.Rechazado(MotivoRechazo));
    }
}
