using ApiLambda.Application.Abstracciones;
using ApiLambda.Application.Correo.EnviarCorreo;
using ApiLambda.Application.Correo.EnviarCorreoGmail;
using ApiLambda.Contracts.Correo;
using Microsoft.Extensions.Time.Testing;

namespace ApiLambda.Tests.Unit.Correo;

public sealed class EnviarCorreoGmailHandlerTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 10, 27, 15, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task HandleAsync_SolicitudValida_EnviaUnSoloMensajeNormalizadoDesdeElUsuario()
    {
        var cliente = new ClienteFalso();
        var solicitud = SolicitudValida() with
        {
            Usuario = " avisos@empresa.com ",
            Para = ["uno@cliente.com; dos@cliente.com", "Uno <UNO@cliente.com>, tres@cliente.com"],
            Asunto = null,
        };

        var resultado = await CrearHandler(cliente).HandleAsync(solicitud, CancellationToken.None);

        var enviado = Assert.IsType<CorreoEnviado>(resultado);
        Assert.Equal(3, enviado.Respuesta.Destinatarios);
        Assert.Equal(Ahora.UtcDateTime, enviado.Respuesta.FechaEnvioUtc);

        var (cuenta, usuario) = Assert.Single(cliente.Accesos);
        Assert.Equal(CuentaServicioDePrueba.ClientEmail, cuenta.ClientEmail);
        Assert.Equal("avisos@empresa.com", usuario);

        var mensaje = Assert.Single(cliente.Mensajes);
        Assert.Equal("avisos@empresa.com", mensaje.Usuario);
        Assert.Equal("avisos@empresa.com", mensaje.Remitente);
        Assert.Equal(["uno@cliente.com", "dos@cliente.com", "tres@cliente.com"], mensaje.Para);
        Assert.Equal(string.Empty, mensaje.Asunto);
    }

    [Fact]
    public async Task HandleAsync_RemitenteConNombre_LoUsaComoFrom()
    {
        var cliente = new ClienteFalso();

        await CrearHandler(cliente).HandleAsync(SolicitudValida() with { Remitente = " Avisos Empresa <avisos@empresa.com> " }, CancellationToken.None);

        Assert.Equal("Avisos Empresa <avisos@empresa.com>", Assert.Single(cliente.Mensajes).Remitente);
    }

    [Fact]
    public async Task HandleAsync_AdjuntosSinNombre_LosNombraComoElClrSegunSuContenido()
    {
        var cliente = new ClienteFalso();
        var solicitud = SolicitudValida() with
        {
            Adjuntos = [new AdjuntoCorreo(" ", "%PDF-1.7"u8.ToArray()), new AdjuntoCorreo(null!, [1, 2]), new AdjuntoCorreo("nota.txt", "hola"u8.ToArray())],
        };

        await CrearHandler(cliente).HandleAsync(solicitud, CancellationToken.None);

        Assert.Equal(["Adjunto_1.pdf", "Adjunto_2.bin", "nota.txt"], Assert.Single(cliente.Mensajes).Adjuntos.Select(a => a.Nombre));
    }

    [Fact]
    public async Task HandleAsync_DatosInvalidos_DevuelveTodosLosErroresSinContactarAGoogle()
    {
        var cliente = new ClienteFalso();
        var solicitud = new EnviarCorreoGmailRequest(
            CuentaServicio: "{ no es json",
            Usuario: "Avisos <avisos@empresa.com>",
            Para: ["bien@cliente.com,mal@"],
            Remitente: "sin-arroba",
            Adjuntos: [new AdjuntoCorreo("vacio.txt", null!), new AdjuntoCorreo("grande.bin", new byte[EnviarCorreoGmailHandler.TamanoMaximoAdjuntos + 1])]);

        var resultado = await CrearHandler(cliente).HandleAsync(solicitud, CancellationToken.None);

        var invalido = Assert.IsType<CorreoInvalido>(resultado);
        Assert.Equal(["cuentaServicio", "usuario", "remitente", "para", "adjuntos[0].contenido", "adjuntos"], invalido.Errores.Keys);
        Assert.Contains("no es un JSON válido", Assert.Single(invalido.Errores["cuentaServicio"]), StringComparison.Ordinal);
        Assert.Contains("'mal@'", Assert.Single(invalido.Errores["para"]), StringComparison.Ordinal);
        Assert.Contains("18 MB", Assert.Single(invalido.Errores["adjuntos"]), StringComparison.Ordinal);
        Assert.Empty(cliente.Accesos);
    }

    [Theory]
    [InlineData("authorized_user", CuentaServicioDePrueba.ClientEmail, null, "es de tipo 'authorized_user'")]
    [InlineData("service_account", null, null, "client_email válido")]
    [InlineData("service_account", CuentaServicioDePrueba.ClientEmail, "", "no tiene private_key")]
    [InlineData("service_account", CuentaServicioDePrueba.ClientEmail, "-----BEGIN PRIVATE KEY-----\nAAAA\n-----END PRIVATE KEY-----\n", "no es una clave RSA válida")]
    public async Task HandleAsync_CuentaServicioIncompleta_ExplicaQueFalta(string tipo, string? clientEmail, string? clavePrivada, string esperado)
    {
        var json = CuentaServicioDePrueba.Json(tipo, clientEmail, clavePrivada);

        var resultado = await CrearHandler(new ClienteFalso()).HandleAsync(SolicitudValida() with { CuentaServicio = json }, CancellationToken.None);

        Assert.Contains(esperado, Assert.Single(Assert.IsType<CorreoInvalido>(resultado).Errores["cuentaServicio"]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task HandleAsync_SinDestinatarios_InformaElCampoPara()
    {
        var resultado = await CrearHandler(new ClienteFalso()).HandleAsync(SolicitudValida() with { Para = [" ; , "] }, CancellationToken.None);

        Assert.Equal("No se indicó ninguna dirección de destino.", Assert.Single(Assert.IsType<CorreoInvalido>(resultado).Errores["para"]));
    }

    [Fact]
    public async Task HandleAsync_GoogleRechazaLaCuenta_DevuelveElMotivoSinEnviar()
    {
        var cliente = new ClienteFalso { MotivoAcceso = "La cuenta de servicio no tiene autorizada la delegación." };

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        Assert.Equal("La cuenta de servicio no tiene autorizada la delegación.", Assert.IsType<CorreoRechazado>(resultado).Motivo);
        Assert.Empty(cliente.Mensajes);
    }

    [Fact]
    public async Task HandleAsync_GmailRechaza_DevuelveElMotivo()
    {
        var cliente = new ClienteFalso { MotivoEnvio = "Gmail rechazó una dirección de destino." };

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        Assert.Equal("Gmail rechazó una dirección de destino.", Assert.IsType<CorreoRechazado>(resultado).Motivo);
    }

    [Theory]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D }, ".pdf")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, ".png")]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 }, ".jpg")]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38 }, ".gif")]
    [InlineData(new byte[] { 0x50, 0x4B, 0x03, 0x04 }, ".zip")]
    [InlineData(new byte[] { 0x52, 0x61, 0x72, 0x21 }, ".rar")]
    [InlineData(new byte[] { 0, 0, 0, 0x20, 0x66, 0x74, 0x79, 0x70, 0x69 }, ".mp4")]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF }, ".bin")]
    [InlineData(new byte[] { 1, 2, 3, 4 }, ".bin")]
    public void ExtensionPorContenido_FirmaConocida_DevuelveLaExtensionDelClr(byte[] contenido, string esperada)
    {
        Assert.Equal(esperada, EnviarCorreoGmailHandler.ExtensionPorContenido(contenido));
    }

    [Fact]
    public void ToString_NoIncluyeLaClavePrivada()
    {
        var solicitud = SolicitudValida();

        Assert.DoesNotContain("PRIVATE KEY", solicitud.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("PRIVATE KEY", new CuentaServicioGmail("c@x.com", CuentaServicioDePrueba.ClavePrivada).ToString(), StringComparison.Ordinal);
    }

    private static EnviarCorreoGmailHandler CrearHandler(IClienteGmail cliente) =>
        new(cliente, new FakeTimeProvider(Ahora));

    private static EnviarCorreoGmailRequest SolicitudValida() => new(
        CuentaServicio: CuentaServicioDePrueba.Json(),
        Usuario: "avisos@empresa.com",
        Para: ["destino@cliente.com"],
        Asunto: "Asunto",
        Cuerpo: "<p>Hola</p>");

    private sealed class ClienteFalso : IClienteGmail
    {
        public string? MotivoAcceso { get; init; }

        public string? MotivoEnvio { get; init; }

        public List<(CuentaServicioGmail Cuenta, string Usuario)> Accesos { get; } = [];

        public List<MensajeGmail> Mensajes { get; } = [];

        public Task<AccesoGmail> ObtenerAccesoAsync(CuentaServicioGmail cuenta, string usuario, CancellationToken cancellationToken)
        {
            Accesos.Add((cuenta, usuario));
            return Task.FromResult(MotivoAcceso is null ? new AccesoGmail("token-de-prueba", null) : new AccesoGmail(null, MotivoAcceso));
        }

        public Task<string?> EnviarAsync(string tokenAcceso, MensajeGmail mensaje, CancellationToken cancellationToken)
        {
            Assert.Equal("token-de-prueba", tokenAcceso);
            Mensajes.Add(mensaje);
            return Task.FromResult(MotivoEnvio);
        }
    }
}
