using System.Net.Mail;
using System.Net.Sockets;
using System.Security.Authentication;
using ApiLambda.Infrastructure.Correo;

namespace ApiLambda.Tests.Unit.Correo;

public sealed class ClasificadorErroresSmtpTests
{
    private const string Servidor = "smtp.empresa.com";
    private const string Usuario = "cuenta@empresa.com";
    private const string Remitente = "avisos@empresa.com";

    [Theory]
    [InlineData("5.7.8 Username and Password not accepted", "rechazó la contraseña de la cuenta 'cuenta@empresa.com'")]
    [InlineData("5.7.139 Authentication unsuccessful, the user credentials were incorrect", "rechazó la contraseña")]
    [InlineData("5.7.0 Authentication Required", "rechazó la contraseña")]
    [InlineData("5.7.60 SMTP; Client does not have permissions to send as this sender", "no permite enviar como 'avisos@empresa.com'")]
    [InlineData("5.2.252 SendAsDenied; cuenta@empresa.com not allowed to send as avisos@empresa.com", "no permite enviar como")]
    [InlineData("5.7.0 From address is not one of your addresses", "no permite enviar como")]
    [InlineData("5.7.0 The sender is being refused by policy: denied", "no permite enviar como")]
    [InlineData("5.7.64 TenantAttribution; Relay Access Denied", "no permite enviar a ese destinatario")]
    [InlineData("5.1.1 The email account that you tried to reach does not exist", "La dirección de destino no existe")]
    [InlineData("5.4.5 Daily user sending limit exceeded", "límite de envío")]
    [InlineData("Must issue a STARTTLS command first", "exige una conexión segura")]
    [InlineData("5.7.1 Message rejected", "no autorizó el envío desde 'avisos@empresa.com'")]
    public void Clasificar_RespuestaDelServidor_DevuelveMensajeParaElUsuario(string respuesta, string esperado)
    {
        var excepcion = new SmtpException(SmtpStatusCode.MailboxUnavailable, respuesta);

        var mensaje = ClasificadorErroresSmtp.Clasificar(excepcion, Servidor, Usuario, Remitente);

        Assert.Contains(esperado, mensaje, StringComparison.Ordinal);
    }

    [Fact]
    public void Clasificar_DestinatariosRechazados_ListaLasDirecciones()
    {
        var excepcion = new SmtpFailedRecipientsException(
            "Unable to send to all recipients.",
            [
                new SmtpFailedRecipientException(SmtpStatusCode.MailboxUnavailable, "uno@cliente.com"),
                new SmtpFailedRecipientException(SmtpStatusCode.MailboxUnavailable, "dos@cliente.com"),
            ]);

        var mensaje = ClasificadorErroresSmtp.Clasificar(excepcion, Servidor, Usuario, Remitente);

        Assert.Equal("El servidor de correo rechazó estas direcciones de destino: uno@cliente.com, dos@cliente.com.", mensaje);
    }

    [Fact]
    public void Clasificar_SocketAnidado_DevuelveMensajeDeConexionConElServidor()
    {
        var excepcion = new SmtpException("Failure sending mail.", new SocketException((int)SocketError.ConnectionRefused));

        var mensaje = ClasificadorErroresSmtp.Clasificar(excepcion, Servidor, Usuario, Remitente);

        Assert.Equal("No se pudo conectar con el servidor de correo 'smtp.empresa.com'. Verifique el nombre del servidor y el puerto.", mensaje);
    }

    [Fact]
    public void Clasificar_FalloTls_DevuelveMensajeDeConexionSegura()
    {
        var excepcion = new SmtpException("Failure sending mail.", new AuthenticationException("handshake"));

        var mensaje = ClasificadorErroresSmtp.Clasificar(excepcion, Servidor, Usuario, Remitente);

        Assert.StartsWith("No se pudo establecer una conexión segura", mensaje, StringComparison.Ordinal);
    }

    [Fact]
    public void Clasificar_ErrorNoIdentificado_DevuelveGenericoConReferenciaEstable()
    {
        var primero = ClasificadorErroresSmtp.Clasificar(new InvalidOperationException("a"), Servidor, Usuario, Remitente);
        var segundo = ClasificadorErroresSmtp.Clasificar(new InvalidOperationException("b"), Servidor, Usuario, Remitente);

        Assert.StartsWith(ClasificadorErroresSmtp.MensajeGenerico + " (Ref. ", primero, StringComparison.Ordinal);
        Assert.Equal(primero, segundo);
    }

    [Fact]
    public void Clasificar_SmtpSinFraseConocida_UsaElCodigoDeEstadoComoReferencia()
    {
        var excepcion = new SmtpException(SmtpStatusCode.TransactionFailed, "something unexpected");

        var mensaje = ClasificadorErroresSmtp.Clasificar(excepcion, Servidor, Usuario, Remitente);

        Assert.EndsWith("(Ref. 554)", mensaje, StringComparison.Ordinal);
    }
}
