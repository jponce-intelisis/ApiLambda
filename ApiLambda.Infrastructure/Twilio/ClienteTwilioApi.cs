using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Twilio;
using Microsoft.Extensions.Logging;

namespace ApiLambda.Infrastructure.Twilio;

/// <summary>
/// Implementa <see cref="IClienteTwilio"/> con la API REST 2010-04-01 de Twilio, igual que
/// <c>TwilioWhatsappService</c> del CLR: formulario <c>application/x-www-form-urlencoded</c> con
/// autenticación Basic (Account SID y Auth Token).
/// </summary>
/// <remarks>
/// Registrado con <c>AddResilientHttpClient</c>: el POST no se reintenta, para no enviar el mensaje
/// dos veces. El Account SID llega validado (<c>AC</c> + 32 hexadecimales) porque forma parte de la URL.
/// </remarks>
public sealed partial class ClienteTwilioApi(HttpClient http, ILogger<ClienteTwilioApi> logger) : IClienteTwilio
{
    public static readonly Uri BaseApi = new("https://api.twilio.com/2010-04-01/");

    public async Task<RespuestaTwilio> EnviarMensajeAsync(CredencialesTwilio credenciales, MensajeTwilio mensaje, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credenciales);
        ArgumentNullException.ThrowIfNull(mensaje);

        try
        {
            using var solicitud = new HttpRequestMessage(HttpMethod.Post, new Uri(BaseApi, $"Accounts/{Uri.EscapeDataString(credenciales.AccountSid)}/Messages.json"))
            {
                Content = new FormUrlEncodedContent(Parametros(mensaje)),
            };
            solicitud.Headers.Authorization = new AuthenticationHeaderValue(
                "Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{credenciales.AccountSid}:{credenciales.AuthToken}")));

            using var respuesta = await http.SendAsync(solicitud, cancellationToken).ConfigureAwait(false);
            var cuerpo = await respuesta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (respuesta.IsSuccessStatusCode && LeerMensaje(cuerpo) is { } aceptado)
            {
                RegistrarAceptado(logger, aceptado.Sid, aceptado.Estatus);
                return RespuestaTwilio.Aceptado(aceptado);
            }

            var motivo = respuesta.IsSuccessStatusCode
                ? "Twilio respondió con un formato inesperado."
                : ClasificadorErroresTwilio.Clasificar(respuesta.StatusCode, cuerpo);
            RegistrarRechazo(logger, (int)respuesta.StatusCode, cuerpo);
            return RespuestaTwilio.Rechazado(motivo);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            var motivo = ClasificadorErroresTwilio.ClasificarExcepcion(ex);
            RegistrarFallo(logger, ex, motivo);
            return RespuestaTwilio.Rechazado(motivo);
        }
    }

    /// <summary>Parámetros del formulario en el orden del CLR.</summary>
    public static IEnumerable<KeyValuePair<string, string>> Parametros(MensajeTwilio mensaje)
    {
        ArgumentNullException.ThrowIfNull(mensaje);

        yield return new("From", mensaje.De);
        yield return new("To", mensaje.Para);

        if (mensaje.PlantillaSid is not null)
        {
            yield return new("ContentSid", mensaje.PlantillaSid);
        }

        if (mensaje.Texto is not null)
        {
            yield return new("Body", mensaje.Texto);
        }

        foreach (var archivo in mensaje.Archivos)
        {
            yield return new("MediaUrl", archivo.AbsoluteUri);
        }

        if (mensaje.VariablesPlantilla is not null)
        {
            yield return new("ContentVariables", mensaje.VariablesPlantilla);
        }
    }

    private static MensajeTwilioResponse? LeerMensaje(string cuerpo)
    {
        try
        {
            using var documento = JsonDocument.Parse(cuerpo);
            var raiz = documento.RootElement;
            return raiz.ValueKind == JsonValueKind.Object && Texto(raiz, "sid") is { } sid
                ? new MensajeTwilioResponse(sid, Texto(raiz, "status"), Texto(raiz, "to"), Texto(raiz, "from"), Texto(raiz, "date_created"))
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Texto(JsonElement elemento, string propiedad) =>
        elemento.TryGetProperty(propiedad, out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;

    [LoggerMessage(Level = LogLevel.Information, Message = "Twilio aceptó el mensaje {Sid} ({Estatus})")]
    private static partial void RegistrarAceptado(ILogger logger, string sid, string? estatus);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Twilio rechazó el mensaje con HTTP {Estado}: {Respuesta}")]
    private static partial void RegistrarRechazo(ILogger logger, int estado, string respuesta);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo enviar el mensaje a Twilio: {Motivo}")]
    private static partial void RegistrarFallo(ILogger logger, Exception excepcion, string motivo);
}
