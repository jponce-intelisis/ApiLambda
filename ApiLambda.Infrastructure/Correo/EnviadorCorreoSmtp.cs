using System.Net;
using System.Net.Mail;
using System.Text;
using ApiLambda.Application.Abstracciones;
using Microsoft.Extensions.Logging;

namespace ApiLambda.Infrastructure.Correo;

/// <summary>
/// Envía correos con <see cref="SmtpClient"/>, igual que <c>SMTPCLR.EnvioMAIL</c>: SSL/STARTTLS
/// obligatorio, autenticación con la cuenta principal y cuerpo HTML en UTF-8.
/// </summary>
/// <remarks>
/// La conexión se autentica con <see cref="MensajeCorreo.Usuario"/>, pero el encabezado From usa
/// <see cref="MensajeCorreo.Remitente"/>, que puede ser un alias autorizado de esa cuenta.
/// Versiones anteriores del CLR pasaban el alias como nombre visible
/// (<c>new MailAddress(usuario, alias)</c>) y generaban encabezados como
/// <c>alias@empresa.com &lt;cuenta@empresa.com&gt;</c>.
/// <para>
/// No se reintenta: enviar un correo no es idempotente (ver ADR-005). <see cref="SmtpClient"/>
/// no admite TLS implícito (puerto 465), solo STARTTLS (587, 25).
/// </para>
/// </remarks>
public sealed partial class EnviadorCorreoSmtp(ILogger<EnviadorCorreoSmtp> logger) : IEnviadorCorreo
{
    public async Task<string?> EnviarAsync(MensajeCorreo mensaje, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(mensaje);

        try
        {
            using var correo = CrearMensaje(mensaje);
            using var cliente = new SmtpClient(mensaje.Servidor, mensaje.Puerto)
            {
                EnableSsl = true,
                Credentials = new NetworkCredential(mensaje.Usuario, mensaje.Contrasena),
            };

            await cliente.SendMailAsync(correo, cancellationToken).ConfigureAwait(false);

            RegistrarEnvio(logger, mensaje.Servidor, mensaje.Puerto, mensaje.Remitente, mensaje.Para.Count + mensaje.Copia.Count);
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // La cancelación de la solicitud (timeout o cliente desconectado) no es un rechazo:
            // se propaga para que el Middleware de timeouts responda.
            var motivo = ClasificadorErroresSmtp.Clasificar(ex, mensaje.Servidor, mensaje.Usuario, mensaje.Remitente);
            RegistrarRechazo(logger, ex, mensaje.Servidor, mensaje.Puerto, mensaje.Usuario, motivo);
            return motivo;
        }
    }

    private static MailMessage CrearMensaje(MensajeCorreo mensaje)
    {
        var correo = new MailMessage
        {
            From = new MailAddress(mensaje.Remitente, string.Empty, Encoding.UTF8),
            Subject = mensaje.Asunto,
            SubjectEncoding = Encoding.UTF8,
            Body = mensaje.Cuerpo,
            BodyEncoding = Encoding.UTF8,
            IsBodyHtml = true,
            Priority = MailPriority.Normal,
        };

        try
        {
            foreach (var direccion in mensaje.Para)
            {
                correo.To.Add(new MailAddress(direccion));
            }

            foreach (var direccion in mensaje.Copia)
            {
                correo.CC.Add(new MailAddress(direccion, string.Empty, Encoding.UTF8));
            }

            foreach (var adjunto in mensaje.Adjuntos)
            {
                // MailMessage.Dispose libera el adjunto y su MemoryStream.
                correo.Attachments.Add(new Attachment(new MemoryStream(adjunto.Contenido, writable: false), adjunto.Nombre, TiposMime.Obtener(adjunto.Nombre)));
            }

            return correo;
        }
        catch
        {
            correo.Dispose();
            throw;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Correo aceptado por {Servidor}:{Puerto} desde {Remitente} para {Destinatarios} destinatarios")]
    private static partial void RegistrarEnvio(ILogger logger, string servidor, int puerto, string remitente, int destinatarios);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Envío de correo rechazado por {Servidor}:{Puerto} para la cuenta {Usuario}: {Motivo}")]
    private static partial void RegistrarRechazo(ILogger logger, Exception excepcion, string servidor, int puerto, string usuario, string motivo);
}
