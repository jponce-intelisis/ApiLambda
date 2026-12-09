using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ApiLambda.Application.Abstracciones;
using Microsoft.Extensions.Logging;

namespace ApiLambda.Infrastructure.Correo;

/// <summary>
/// Implementa <see cref="IClienteOutlook"/> con el flujo client credentials de Microsoft Entra ID y
/// <c>POST /users/{remitente}/sendMail</c> de Microsoft Graph, igual que <c>GraphMailService</c> del CLR.
/// </summary>
/// <remarks>
/// El CLR pedía el token al endpoint v1 (<c>/oauth2/token</c> con <c>resource</c>); aquí se usa el v2
/// (<c>/oauth2/v2.0/token</c> con <c>scope=.default</c>), que emite el mismo token para Graph y es el
/// vigente. Como en el CLR, se pide un token por envío y el mensaje no se guarda en Elementos enviados.
/// <para>
/// Registrado con <c>AddResilientHttpClient</c>: ninguna de las dos llamadas (POST) se reintenta.
/// </para>
/// </remarks>
public sealed partial class ClienteOutlookGraph(HttpClient http, ILogger<ClienteOutlookGraph> logger) : IClienteOutlook
{
    private const string Alcance = "https://graph.microsoft.com/.default";

    public static Uri EndpointToken(string tenantId) =>
        new($"https://login.microsoftonline.com/{Uri.EscapeDataString(tenantId)}/oauth2/v2.0/token");

    public static Uri EndpointEnvio(string remitente) =>
        new($"https://graph.microsoft.com/v1.0/users/{Uri.EscapeDataString(remitente)}/sendMail");

    public async Task<AccesoOutlook> ObtenerAccesoAsync(CredencialesOutlook credenciales, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credenciales);

        try
        {
            using var formulario = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "client_credentials",
                ["client_id"] = credenciales.ClientId,
                ["client_secret"] = credenciales.ClientSecret,
                ["scope"] = Alcance,
            });

            using var respuesta = await http.PostAsync(EndpointToken(credenciales.TenantId), formulario, cancellationToken).ConfigureAwait(false);
            var cuerpo = await respuesta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (respuesta.IsSuccessStatusCode && LeerTokenAcceso(cuerpo) is { } token)
            {
                return new AccesoOutlook(token, null);
            }

            var motivo = ClasificadorErroresOutlook.ClasificarToken(respuesta.StatusCode, cuerpo);
            RegistrarRechazoToken(logger, credenciales.TenantId, credenciales.ClientId, (int)respuesta.StatusCode, motivo);
            return new AccesoOutlook(null, motivo);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // La cancelación de la solicitud (timeout entrante o cliente desconectado) se propaga.
            var motivo = ClasificadorErroresOutlook.ClasificarExcepcion(ex);
            RegistrarFalloToken(logger, ex, credenciales.TenantId, credenciales.ClientId, motivo);
            return new AccesoOutlook(null, motivo);
        }
    }

    public async Task<string?> EnviarAsync(string tokenAcceso, MensajeOutlook mensaje, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mensaje);

        try
        {
            using var solicitud = new HttpRequestMessage(HttpMethod.Post, EndpointEnvio(mensaje.Remitente))
            {
                // StringContent fija Content-Length; JsonContent enviaría el cuerpo por chunks.
                Content = new StringContent(CrearCuerpo(mensaje).ToJsonString(), Encoding.UTF8, "application/json"),
            };
            solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenAcceso);

            using var respuesta = await http.SendAsync(solicitud, cancellationToken).ConfigureAwait(false);
            if (respuesta.IsSuccessStatusCode)
            {
                RegistrarEnvio(logger, mensaje.Remitente, mensaje.Para.Count, mensaje.Adjuntos.Count);
                return null;
            }

            var cuerpo = await respuesta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var motivo = ClasificadorErroresOutlook.ClasificarEnvio(respuesta.StatusCode, cuerpo, mensaje.Remitente);
            RegistrarRechazoEnvio(logger, mensaje.Remitente, (int)respuesta.StatusCode, cuerpo);
            return motivo;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            var motivo = ClasificadorErroresOutlook.ClasificarExcepcion(ex);
            RegistrarFalloEnvio(logger, ex, mensaje.Remitente, motivo);
            return motivo;
        }
    }

    /// <summary>
    /// Cuerpo de <c>sendMail</c>: HTML, todos los destinatarios en <c>toRecipients</c>, sin copia en
    /// Elementos enviados y adjuntos en línea (<c>fileAttachment</c>).
    /// </summary>
    public static JsonObject CrearCuerpo(MensajeOutlook mensaje)
    {
        ArgumentNullException.ThrowIfNull(mensaje);

        var destinatarios = new JsonArray();
        foreach (var direccion in mensaje.Para)
        {
            destinatarios.Add(new JsonObject { ["emailAddress"] = new JsonObject { ["address"] = direccion } });
        }

        var adjuntos = new JsonArray();
        foreach (var adjunto in mensaje.Adjuntos)
        {
            var nombre = adjunto.Nombre.Trim();
            adjuntos.Add(new JsonObject
            {
                ["@odata.type"] = "#microsoft.graph.fileAttachment",
                ["name"] = nombre,
                ["contentBytes"] = Convert.ToBase64String(adjunto.Contenido),
                ["contentType"] = TiposMime.Obtener(nombre),
            });
        }

        return new JsonObject
        {
            ["message"] = new JsonObject
            {
                ["subject"] = mensaje.Asunto,
                ["body"] = new JsonObject { ["contentType"] = "html", ["content"] = mensaje.Cuerpo },
                ["toRecipients"] = destinatarios,
                ["attachments"] = adjuntos,
            },
            ["saveToSentItems"] = false,
        };
    }

    private static string? LeerTokenAcceso(string cuerpo)
    {
        try
        {
            using var documento = JsonDocument.Parse(cuerpo);
            return documento.RootElement.TryGetProperty("access_token", out var token) && token.ValueKind == JsonValueKind.String
                ? token.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Microsoft Entra ID rechazó las credenciales de la aplicación {ClientId} en el tenant {TenantId} con HTTP {Estado}: {Motivo}")]
    private static partial void RegistrarRechazoToken(ILogger logger, string tenantId, string clientId, int estado, string motivo);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo obtener el token de Microsoft Graph para la aplicación {ClientId} en el tenant {TenantId}: {Motivo}")]
    private static partial void RegistrarFalloToken(ILogger logger, Exception excepcion, string tenantId, string clientId, string motivo);

    [LoggerMessage(Level = LogLevel.Information, Message = "Correo aceptado por Microsoft Graph desde {Remitente} para {Destinatarios} destinatarios con {Adjuntos} adjuntos")]
    private static partial void RegistrarEnvio(ILogger logger, string remitente, int destinatarios, int adjuntos);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Microsoft Graph rechazó el correo desde {Remitente} con HTTP {Estado}: {Respuesta}")]
    private static partial void RegistrarRechazoEnvio(ILogger logger, string remitente, int estado, string respuesta);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo enviar el correo desde {Remitente} con Microsoft Graph: {Motivo}")]
    private static partial void RegistrarFalloEnvio(ILogger logger, Exception excepcion, string remitente, string motivo);
}
