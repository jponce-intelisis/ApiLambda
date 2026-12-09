using ApiLambda.Application.Abstracciones;
using ApiLambda.Application.Correo.EnviarCorreo;
using ApiLambda.Contracts.Correo;
using Microsoft.Extensions.Time.Testing;

namespace ApiLambda.Tests.Unit.Correo;

public sealed class EnviarCorreoHandlerTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 10, 21, 15, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task HandleAsync_SolicitudValida_EnviaMensajeNormalizadoYDevuelveDestinatarios()
    {
        var enviador = new EnviadorFalso();
        var handler = CrearHandler(enviador);
        var solicitud = SolicitudValida() with
        {
            Usuario = " cuenta@empresa.com ",
            Alias = "avisos@empresa.com",
            Para = ["uno@cliente.com; dos@cliente.com", "UNO@cliente.com"],
            Copia = ["copia@cliente.com;"],
            Asunto = null,
        };

        var resultado = await handler.HandleAsync(solicitud, CancellationToken.None);

        var enviado = Assert.IsType<CorreoEnviado>(resultado);
        Assert.Equal(3, enviado.Respuesta.Destinatarios);
        Assert.Equal(Ahora.UtcDateTime, enviado.Respuesta.FechaEnvioUtc);

        var mensaje = Assert.Single(enviador.Mensajes);
        Assert.Equal("cuenta@empresa.com", mensaje.Usuario);
        Assert.Equal("avisos@empresa.com", mensaje.Remitente);
        Assert.Equal(["uno@cliente.com", "dos@cliente.com"], mensaje.Para);
        Assert.Equal(["copia@cliente.com"], mensaje.Copia);
        Assert.Equal(string.Empty, mensaje.Asunto);
    }

    [Fact]
    public async Task HandleAsync_SinAlias_UsaLaCuentaComoRemitente()
    {
        var enviador = new EnviadorFalso();

        await CrearHandler(enviador).HandleAsync(SolicitudValida() with { Alias = "  " }, CancellationToken.None);

        Assert.Equal("cuenta@empresa.com", Assert.Single(enviador.Mensajes).Remitente);
    }

    [Fact]
    public async Task HandleAsync_DatosInvalidos_DevuelveTodosLosErroresSinEnviar()
    {
        var enviador = new EnviadorFalso();
        var solicitud = new EnviarCorreoRequest(
            Servidor: "",
            Usuario: "no-es-correo",
            Contrasena: "",
            Para: ["bien@cliente.com;mal@", "otro mal"],
            Puerto: 70000,
            Copia: ["@sin-usuario"],
            Adjuntos: [new AdjuntoCorreo("", [1])]);

        var resultado = await CrearHandler(enviador).HandleAsync(solicitud, CancellationToken.None);

        var invalido = Assert.IsType<CorreoInvalido>(resultado);
        Assert.Equal(
            ["adjuntos[0].nombre", "contrasena", "copia", "para", "puerto", "servidor", "usuario"],
            invalido.Errores.Keys.Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(2, invalido.Errores["para"].Length);
        Assert.Contains("'mal@'", invalido.Errores["para"][0], StringComparison.Ordinal);
        Assert.Equal("El puerto '70000' no es válido. Normalmente se usa el puerto 587.", invalido.Errores["puerto"][0]);
        Assert.Equal("La cuenta de correo 'no-es-correo' no es una dirección válida.", invalido.Errores["usuario"][0]);
        Assert.Empty(enviador.Mensajes);
    }

    [Fact]
    public async Task HandleAsync_ConAliasValido_NoExigeQueLaCuentaSeaUnaDireccion()
    {
        var enviador = new EnviadorFalso();
        var solicitud = SolicitudValida() with { Usuario = "DOMINIO\\cuenta", Alias = "avisos@empresa.com" };

        var resultado = await CrearHandler(enviador).HandleAsync(solicitud, CancellationToken.None);

        Assert.IsType<CorreoEnviado>(resultado);
    }

    [Fact]
    public async Task HandleAsync_AliasInvalido_DevuelveErrorDeAlias()
    {
        var resultado = await CrearHandler(new EnviadorFalso())
            .HandleAsync(SolicitudValida() with { Alias = "avisos" }, CancellationToken.None);

        var invalido = Assert.IsType<CorreoInvalido>(resultado);
        Assert.Equal(["alias"], invalido.Errores.Keys.ToArray());
    }

    [Fact]
    public async Task HandleAsync_SinDestinatarios_DevuelveErrorDePara()
    {
        var resultado = await CrearHandler(new EnviadorFalso())
            .HandleAsync(SolicitudValida() with { Para = [" ; "] }, CancellationToken.None);

        var invalido = Assert.IsType<CorreoInvalido>(resultado);
        Assert.Equal("No se indicó ninguna dirección de destino.", Assert.Single(invalido.Errores["para"]));
    }

    [Fact]
    public async Task HandleAsync_ServidorRechaza_DevuelveElMotivo()
    {
        const string motivo = "La dirección de destino no existe. Verifique que esté bien escrita.";

        var resultado = await CrearHandler(new EnviadorFalso(motivo)).HandleAsync(SolicitudValida(), CancellationToken.None);

        Assert.Equal(motivo, Assert.IsType<CorreoRechazado>(resultado).Motivo);
    }

    [Fact]
    public void ToString_NoExponeLaContrasena()
    {
        var solicitud = SolicitudValida();

        Assert.DoesNotContain(solicitud.Contrasena, solicitud.ToString(), StringComparison.Ordinal);
    }

    private static EnviarCorreoHandler CrearHandler(IEnviadorCorreo enviador) => new(enviador, new FakeTimeProvider(Ahora));

    private static EnviarCorreoRequest SolicitudValida() => new(
        Servidor: "smtp.empresa.com",
        Usuario: "cuenta@empresa.com",
        Contrasena: "secreto-de-prueba",
        Para: ["destino@cliente.com"],
        Asunto: "Asunto",
        Cuerpo: "<p>Hola</p>");

    private sealed class EnviadorFalso(string? motivo = null) : IEnviadorCorreo
    {
        public List<MensajeCorreo> Mensajes { get; } = [];

        public Task<string?> EnviarAsync(MensajeCorreo mensaje, CancellationToken cancellationToken)
        {
            Mensajes.Add(mensaje);
            return Task.FromResult(motivo);
        }
    }
}
