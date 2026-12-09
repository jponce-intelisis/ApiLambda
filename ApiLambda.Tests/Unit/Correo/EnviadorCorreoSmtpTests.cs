using System.Net;
using System.Net.Sockets;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Infrastructure.Correo;
using Microsoft.Extensions.Logging.Abstractions;

namespace ApiLambda.Tests.Unit.Correo;

public sealed class EnviadorCorreoSmtpTests
{
    [Fact]
    public async Task EnviarAsync_ServidorSinEscuchar_DevuelveMensajeDeConexion()
    {
        var enviador = new EnviadorCorreoSmtp(NullLogger<EnviadorCorreoSmtp>.Instance);

        var motivo = await enviador.EnviarAsync(Mensaje("127.0.0.1", PuertoLibre()), CancellationToken.None);

        Assert.Equal("No se pudo conectar con el servidor de correo '127.0.0.1'. Verifique el nombre del servidor y el puerto.", motivo);
    }

    [Fact]
    public async Task EnviarAsync_SolicitudCancelada_PropagaLaCancelacion()
    {
        var enviador = new EnviadorCorreoSmtp(NullLogger<EnviadorCorreoSmtp>.Instance);
        using var cancelacion = new CancellationTokenSource();
        await cancelacion.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => enviador.EnviarAsync(Mensaje("127.0.0.1", PuertoLibre()), cancelacion.Token));
    }

    private static MensajeCorreo Mensaje(string servidor, int puerto) => new(
        Servidor: servidor,
        Puerto: puerto,
        Usuario: "cuenta@empresa.com",
        Contrasena: "secreto-de-prueba",
        Remitente: "cuenta@empresa.com",
        Para: ["destino@cliente.com"],
        Copia: [],
        Asunto: "Prueba",
        Cuerpo: "<p>Prueba</p>",
        Adjuntos: [new("nota.txt", "hola"u8.ToArray())]);

    // Puerto que estaba libre al consultarlo: la conexión se rechaza de inmediato.
    private static int PuertoLibre()
    {
        using var escucha = new TcpListener(IPAddress.Loopback, 0);
        escucha.Start();
        return ((IPEndPoint)escucha.LocalEndpoint).Port;
    }
}
