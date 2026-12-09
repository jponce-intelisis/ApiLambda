using System.Buffers.Text;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ApiLambda.Application.Abstracciones;
using Microsoft.Extensions.Logging;

namespace ApiLambda.Infrastructure.Correo;

/// <summary>
/// Implementa <see cref="IClienteGmail"/> con el flujo JWT bearer de cuentas de servicio de Google
/// (delegación de todo el dominio) y <c>users.messages.send</c> de la API de Gmail, como
/// <c>GmailWorkspace</c> del CLR, sin las bibliotecas de Google.
/// </summary>
/// <remarks>
/// Diferencias con el CLR: la clave se carga con <see cref="RSA.ImportFromPem(ReadOnlySpan{char})"/> en lugar
/// del analizador ASN.1 manual; el token se pide siempre a <c>https://oauth2.googleapis.com/token</c>
/// (se ignora <c>token_uri</c> del JSON para no enviar la aserción firmada a otro host); y el mensaje se
/// sube como <c>message/rfc822</c> al endpoint de carga (hasta 35 MB) en lugar de ir en Base64url dentro
/// de un JSON. Como en el CLR, se pide un token por envío.
/// <para>
/// Registrado con <c>AddResilientHttpClient</c>: ninguna de las dos llamadas (POST) se reintenta.
/// </para>
/// </remarks>
public sealed partial class ClienteGmailApi(HttpClient http, TimeProvider reloj, ILogger<ClienteGmailApi> logger) : IClienteGmail
{
    public const string Alcance = "https://www.googleapis.com/auth/gmail.send";

    public static readonly Uri EndpointToken = new("https://oauth2.googleapis.com/token");

    public static Uri EndpointEnvio(string usuario) =>
        new($"https://gmail.googleapis.com/upload/gmail/v1/users/{Uri.EscapeDataString(usuario)}/messages/send?uploadType=media");

    public async Task<AccesoGmail> ObtenerAccesoAsync(CuentaServicioGmail cuenta, string usuario, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cuenta);

        try
        {
            using var formulario = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:jwt-bearer",
                ["assertion"] = CrearAsercion(cuenta, usuario, reloj.GetUtcNow()),
            });

            using var respuesta = await http.PostAsync(EndpointToken, formulario, cancellationToken).ConfigureAwait(false);
            var cuerpo = await respuesta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (respuesta.IsSuccessStatusCode && LeerTexto(cuerpo, "access_token") is { } token)
            {
                return new AccesoGmail(token, null);
            }

            var motivo = ClasificadorErroresGmail.ClasificarToken(respuesta.StatusCode, cuerpo, usuario);
            RegistrarRechazoToken(logger, cuenta.ClientEmail, usuario, (int)respuesta.StatusCode, motivo);
            return new AccesoGmail(null, motivo);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // La cancelación de la solicitud (timeout entrante o cliente desconectado) se propaga.
            var motivo = ClasificadorErroresGmail.ClasificarExcepcion(ex);
            RegistrarFalloToken(logger, ex, cuenta.ClientEmail, usuario, motivo);
            return new AccesoGmail(null, motivo);
        }
    }

    public async Task<string?> EnviarAsync(string tokenAcceso, MensajeGmail mensaje, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mensaje);

        try
        {
            var contenido = new ByteArrayContent(MensajeMimeGmail.Crear(mensaje, $"=_ApiLambda_{Guid.NewGuid():N}"));
            contenido.Headers.ContentType = new MediaTypeHeaderValue("message/rfc822");

            using var solicitud = new HttpRequestMessage(HttpMethod.Post, EndpointEnvio(mensaje.Usuario)) { Content = contenido };
            solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenAcceso);

            using var respuesta = await http.SendAsync(solicitud, cancellationToken).ConfigureAwait(false);
            var cuerpo = await respuesta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (respuesta.IsSuccessStatusCode)
            {
                var idMensaje = LeerTexto(cuerpo, "id");
                RegistrarEnvio(logger, mensaje.Usuario, mensaje.Para.Count, mensaje.Adjuntos.Count, idMensaje);
                return null;
            }

            var motivo = ClasificadorErroresGmail.ClasificarEnvio(respuesta.StatusCode, cuerpo, mensaje.Usuario);
            RegistrarRechazoEnvio(logger, mensaje.Usuario, (int)respuesta.StatusCode, cuerpo);
            return motivo;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            var motivo = ClasificadorErroresGmail.ClasificarExcepcion(ex);
            RegistrarFalloEnvio(logger, ex, mensaje.Usuario, motivo);
            return motivo;
        }
    }

    /// <summary>
    /// Aserción JWT firmada con RS256 que identifica a la cuenta de servicio (<c>iss</c>) y al usuario
    /// suplantado (<c>sub</c>), válida una hora.
    /// </summary>
    public static string CrearAsercion(CuentaServicioGmail cuenta, string usuario, DateTimeOffset ahora)
    {
        ArgumentNullException.ThrowIfNull(cuenta);

        var emitido = ahora.ToUnixTimeSeconds();
        var cabecera = new JsonObject { ["alg"] = "RS256", ["typ"] = "JWT" };
        var reclamaciones = new JsonObject
        {
            ["iss"] = cuenta.ClientEmail,
            ["sub"] = usuario,
            ["scope"] = Alcance,
            ["aud"] = EndpointToken.AbsoluteUri,
            ["iat"] = emitido,
            ["exp"] = emitido + 3600,
        };

        var firmado = $"{Base64Url.EncodeToString(Encoding.UTF8.GetBytes(cabecera.ToJsonString()))}.{Base64Url.EncodeToString(Encoding.UTF8.GetBytes(reclamaciones.ToJsonString()))}";

        using var rsa = RSA.Create();
        rsa.ImportFromPem(cuenta.ClavePrivada);
        var firma = rsa.SignData(Encoding.ASCII.GetBytes(firmado), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

        return $"{firmado}.{Base64Url.EncodeToString(firma)}";
    }

    private static string? LeerTexto(string cuerpo, string propiedad)
    {
        try
        {
            using var documento = JsonDocument.Parse(cuerpo);
            return documento.RootElement.ValueKind == JsonValueKind.Object
                && documento.RootElement.TryGetProperty(propiedad, out var valor)
                && valor.ValueKind == JsonValueKind.String
                    ? valor.GetString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Google rechazó la cuenta de servicio {CuentaServicio} para suplantar a {Usuario} con HTTP {Estado}: {Motivo}")]
    private static partial void RegistrarRechazoToken(ILogger logger, string cuentaServicio, string usuario, int estado, string motivo);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo obtener el token de Gmail de la cuenta de servicio {CuentaServicio} para {Usuario}: {Motivo}")]
    private static partial void RegistrarFalloToken(ILogger logger, Exception excepcion, string cuentaServicio, string usuario, string motivo);

    [LoggerMessage(Level = LogLevel.Information, Message = "Correo aceptado por Gmail desde {Usuario} para {Destinatarios} destinatarios con {Adjuntos} adjuntos (Id. {IdMensaje})")]
    private static partial void RegistrarEnvio(ILogger logger, string usuario, int destinatarios, int adjuntos, string? idMensaje);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Gmail rechazó el correo desde {Usuario} con HTTP {Estado}: {Respuesta}")]
    private static partial void RegistrarRechazoEnvio(ILogger logger, string usuario, int estado, string respuesta);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo enviar el correo desde {Usuario} con Gmail: {Motivo}")]
    private static partial void RegistrarFalloEnvio(ILogger logger, Exception excepcion, string usuario, string motivo);
}
