using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ApiLambda.Application.Abstracciones;
using Microsoft.Extensions.Logging;

namespace ApiLambda.Infrastructure.Mailchimp;

/// <summary>
/// Implementa <see cref="IClienteMailchimp"/> con la Marketing API 3.0 de Mailchimp, igual que
/// <c>MailchimpCampaignService</c> del CLR.
/// </summary>
/// <remarks>
/// Autenticación HTTP Basic con cualquier usuario y la API key como contraseña, como el CLR. El host
/// depende del centro de datos de la clave (<c>https://us21.api.mailchimp.com/3.0/</c>); el handler
/// solo admite centros de datos de letras y dígitos, así que la clave no puede desviar la llamada a
/// otro host.
/// <para>
/// Registrado con <c>AddResilientHttpClient</c>: las consultas GET se reintentan; PUT y POST no
/// (enviar dos veces una campaña llegaría dos veces a los destinatarios).
/// </para>
/// </remarks>
public sealed partial class ClienteMailchimpApi(HttpClient http, ILogger<ClienteMailchimpApi> logger) : IClienteMailchimp
{
    /// <summary>URL base de la API para el centro de datos indicado.</summary>
    public static Uri BaseApi(string centroDatos) => new($"https://{centroDatos}.api.mailchimp.com/3.0/");

    public async Task<RespuestaMailchimp> ObtenerPrimeraAudienciaAsync(CuentaMailchimp cuenta, CancellationToken cancellationToken)
    {
        var respuesta = await SolicitarAsync(cuenta, HttpMethod.Get, "lists?count=1&fields=lists.id", null, "consultar audiencias", cancellationToken).ConfigureAwait(false);
        if (respuesta.Motivo is not null)
        {
            return RespuestaMailchimp.Rechazada(respuesta.Motivo);
        }

        var id = respuesta.Raiz.TryGetProperty("lists", out var listas) && listas.ValueKind == JsonValueKind.Array
            ? listas.EnumerateArray().Select(l => Texto(l, "id")).FirstOrDefault(i => i is not null)
            : null;
        return id is null
            ? RespuestaMailchimp.Rechazada("La cuenta de Mailchimp no tiene ninguna audiencia. Cree una en Mailchimp (Audience) antes de enviar campañas.")
            : Correcta("consultar audiencias", id);
    }

    public async Task<RegistroContactoMailchimp> RegistrarContactoAsync(CuentaMailchimp cuenta, string audienciaId, ContactoMailchimp contacto, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(contacto);

        // status_if_new: un contacto que ya existe conserva su estatus (no se vuelve a suscribir a quien se dio de baja).
        var cuerpo = new JsonObject
        {
            ["email_address"] = contacto.Correo,
            ["status_if_new"] = "subscribed",
            ["merge_fields"] = new JsonObject { ["FNAME"] = contacto.Nombre, ["LNAME"] = contacto.Apellido },
        };

        var ruta = $"lists/{Uri.EscapeDataString(audienciaId)}/members/{HashSuscriptor(contacto.Correo)}";
        var respuesta = await SolicitarAsync(cuenta, HttpMethod.Put, ruta, Json(cuerpo), "registrar contacto", cancellationToken).ConfigureAwait(false);

        if (respuesta.Motivo is null)
        {
            return RegistroContactoMailchimp.Registrado;
        }

        // Como el CLR: un 400 afecta solo a ese contacto (dirección falsa, dado de baja, borrado por GDPR).
        return new RegistroContactoMailchimp(
            respuesta.Estado == HttpStatusCode.BadRequest ? EstadoRegistroContacto.Omitido : EstadoRegistroContacto.Fallido,
            respuesta.Motivo);
    }

    public async Task<RespuestaMailchimp> CrearSegmentoAsync(CuentaMailchimp cuenta, string audienciaId, string nombre, IReadOnlyList<string> correos, CancellationToken cancellationToken)
    {
        var cuerpo = new JsonObject
        {
            ["name"] = nombre,
            ["static_segment"] = new JsonArray([.. correos.Select(c => (JsonNode?)JsonValue.Create(c))]),
        };

        var respuesta = await SolicitarAsync(cuenta, HttpMethod.Post, $"lists/{Uri.EscapeDataString(audienciaId)}/segments", Json(cuerpo), "crear segmento", cancellationToken).ConfigureAwait(false);
        return Id(respuesta, "crear segmento");
    }

    public async Task<RespuestaMailchimp> CrearCampanaAsync(CuentaMailchimp cuenta, CampanaMailchimp campana, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(campana);

        var cuerpo = new JsonObject
        {
            ["type"] = "regular",
            ["recipients"] = new JsonObject
            {
                ["list_id"] = campana.AudienciaId,
                ["segment_opts"] = new JsonObject { ["saved_segment_id"] = campana.SegmentoId },
            },
            ["settings"] = new JsonObject
            {
                ["subject_line"] = campana.Asunto,
                ["from_name"] = campana.NombreRemitente,
                ["reply_to"] = campana.ResponderA,
            },
        };

        var respuesta = await SolicitarAsync(cuenta, HttpMethod.Post, "campaigns", Json(cuerpo), "crear campaña", cancellationToken).ConfigureAwait(false);
        return Id(respuesta, "crear campaña");
    }

    public async Task<RespuestaMailchimp> AsignarContenidoAsync(CuentaMailchimp cuenta, string campanaId, string html, CancellationToken cancellationToken)
    {
        var respuesta = await SolicitarAsync(cuenta, HttpMethod.Put, $"campaigns/{Uri.EscapeDataString(campanaId)}/content", Json(new JsonObject { ["html"] = html }), "asignar contenido", cancellationToken).ConfigureAwait(false);
        return respuesta.Motivo is null ? Correcta("asignar contenido", campanaId) : RespuestaMailchimp.Rechazada(respuesta.Motivo);
    }

    public async Task<RespuestaMailchimp> EnviarCampanaAsync(CuentaMailchimp cuenta, string campanaId, CancellationToken cancellationToken)
    {
        // Mailchimp responde 204 sin cuerpo.
        var respuesta = await SolicitarAsync(cuenta, HttpMethod.Post, $"campaigns/{Uri.EscapeDataString(campanaId)}/actions/send", null, "enviar campaña", cancellationToken).ConfigureAwait(false);
        return respuesta.Motivo is null ? Correcta("enviar campaña", campanaId) : RespuestaMailchimp.Rechazada(respuesta.Motivo);
    }

    /// <summary>
    /// Id. de un contacto en la audiencia: MD5 de la dirección en minúsculas, en hexadecimal.
    /// </summary>
    [SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "Mailchimp identifica a los contactos con el MD5 de su dirección; no es un uso criptográfico.")]
    public static string HashSuscriptor(string correo)
    {
        ArgumentNullException.ThrowIfNull(correo);
        return Convert.ToHexStringLower(MD5.HashData(Encoding.UTF8.GetBytes(correo.Trim().ToLowerInvariant())));
    }

    private sealed record Respuesta(JsonElement Raiz, HttpStatusCode? Estado, string? Motivo);

    /// <summary>
    /// Envía la solicitud y devuelve el JSON de una respuesta correcta (vacío si no tiene cuerpo) o el
    /// motivo del rechazo. La cancelación de la solicitud entrante se propaga.
    /// </summary>
    private async Task<Respuesta> SolicitarAsync(
        CuentaMailchimp cuenta, HttpMethod metodo, string ruta, HttpContent? contenido, string operacion, CancellationToken cancellationToken)
    {
        try
        {
            using var solicitud = new HttpRequestMessage(metodo, new Uri(BaseApi(cuenta.CentroDatos), ruta)) { Content = contenido };
            solicitud.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"apilambda:{cuenta.ApiKey}")));

            using var respuesta = await http.SendAsync(solicitud, cancellationToken).ConfigureAwait(false);
            var cuerpo = await respuesta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (respuesta.IsSuccessStatusCode)
            {
                if (string.IsNullOrWhiteSpace(cuerpo))
                {
                    return new Respuesta(default, respuesta.StatusCode, null);
                }

                if (LeerJson(cuerpo) is { } raiz)
                {
                    return new Respuesta(raiz, respuesta.StatusCode, null);
                }
            }

            var motivo = respuesta.IsSuccessStatusCode
                ? "Mailchimp respondió con un formato inesperado."
                : ClasificadorErroresMailchimp.Clasificar(respuesta.StatusCode, cuerpo);
            RegistrarRechazo(logger, operacion, (int)respuesta.StatusCode, cuerpo);
            return new Respuesta(default, respuesta.StatusCode, motivo);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            var motivo = ClasificadorErroresMailchimp.ClasificarExcepcion(ex);
            RegistrarFallo(logger, ex, operacion, motivo);
            return new Respuesta(default, null, motivo);
        }
    }

    // Mailchimp devuelve el Id. de los segmentos como número y el de las campañas como texto.
    private RespuestaMailchimp Id(Respuesta respuesta, string operacion)
    {
        if (respuesta.Motivo is not null)
        {
            return RespuestaMailchimp.Rechazada(respuesta.Motivo);
        }

        var id = respuesta.Raiz.ValueKind == JsonValueKind.Object && respuesta.Raiz.TryGetProperty("id", out var valor)
            ? valor.ValueKind switch
            {
                JsonValueKind.String => valor.GetString(),
                JsonValueKind.Number when valor.TryGetInt64(out var numero) => numero.ToString(CultureInfo.InvariantCulture),
                _ => null,
            }
            : null;

        return string.IsNullOrEmpty(id)
            ? RespuestaMailchimp.Rechazada($"Mailchimp no devolvió el Id. al {operacion}.")
            : Correcta(operacion, id);
    }

    private RespuestaMailchimp Correcta(string operacion, string valor)
    {
        RegistrarCorrecta(logger, operacion, valor);
        return RespuestaMailchimp.Correcta(valor);
    }

    // StringContent fija Content-Length; JsonContent enviaría el cuerpo por chunks.
    private static StringContent Json(JsonObject cuerpo) => new(cuerpo.ToJsonString(), Encoding.UTF8, "application/json");

    private static JsonElement? LeerJson(string cuerpo)
    {
        try
        {
            using var documento = JsonDocument.Parse(cuerpo);
            return documento.RootElement.ValueKind == JsonValueKind.Object ? documento.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? Texto(JsonElement elemento, string propiedad) =>
        elemento.ValueKind == JsonValueKind.Object && elemento.TryGetProperty(propiedad, out var valor) && valor.ValueKind == JsonValueKind.String
            ? valor.GetString()
            : null;

    [LoggerMessage(Level = LogLevel.Information, Message = "Mailchimp: {Operacion} correcto ({Valor})")]
    private static partial void RegistrarCorrecta(ILogger logger, string operacion, string valor);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Mailchimp rechazó {Operacion} con HTTP {Estado}: {Respuesta}")]
    private static partial void RegistrarRechazo(ILogger logger, string operacion, int estado, string respuesta);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo {Operacion} en Mailchimp: {Motivo}")]
    private static partial void RegistrarFallo(ILogger logger, Exception excepcion, string operacion, string motivo);
}
