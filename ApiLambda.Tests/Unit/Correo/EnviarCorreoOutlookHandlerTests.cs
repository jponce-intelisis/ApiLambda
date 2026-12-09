using ApiLambda.Application.Abstracciones;
using ApiLambda.Application.Correo.EnviarCorreo;
using ApiLambda.Application.Correo.EnviarCorreoOutlook;
using ApiLambda.Contracts.Correo;
using Microsoft.Extensions.Time.Testing;

namespace ApiLambda.Tests.Unit.Correo;

public sealed class EnviarCorreoOutlookHandlerTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 10, 23, 15, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task HandleAsync_SolicitudValida_EnviaUnSoloMensajeNormalizadoATodosLosDestinatarios()
    {
        var cliente = new ClienteFalso();
        var solicitud = SolicitudValida() with
        {
            TenantId = " contoso.onmicrosoft.com ",
            Remitente = " avisos@empresa.com ",
            Para = ["uno@cliente.com; dos@cliente.com", "UNO@cliente.com;"],
            Asunto = null,
        };

        var resultado = await CrearHandler(cliente).HandleAsync(solicitud, CancellationToken.None);

        var enviado = Assert.IsType<CorreoEnviado>(resultado);
        Assert.Equal(2, enviado.Respuesta.Destinatarios);
        Assert.Equal(Ahora.UtcDateTime, enviado.Respuesta.FechaEnvioUtc);
        Assert.Equal(new CredencialesOutlook("contoso.onmicrosoft.com", "00000000-0000-0000-0000-000000000001", "secreto-de-prueba"), Assert.Single(cliente.Accesos));

        var mensaje = Assert.Single(cliente.Mensajes);
        Assert.Equal("avisos@empresa.com", mensaje.Remitente);
        Assert.Equal(["uno@cliente.com", "dos@cliente.com"], mensaje.Para);
        Assert.Equal(string.Empty, mensaje.Asunto);
    }

    [Theory]
    [InlineData("8f3c2b1a-0000-4000-8000-000000000000")]
    [InlineData("empresa.com")]
    public async Task HandleAsync_TenantComoGuidODominio_LoAcepta(string tenantId)
    {
        var resultado = await CrearHandler(new ClienteFalso()).HandleAsync(SolicitudValida() with { TenantId = tenantId }, CancellationToken.None);

        Assert.IsType<CorreoEnviado>(resultado);
    }

    [Fact]
    public async Task HandleAsync_RemitenteComoIdDeObjeto_LoAcepta()
    {
        var cliente = new ClienteFalso();

        await CrearHandler(cliente).HandleAsync(SolicitudValida() with { Remitente = "11111111-2222-3333-4444-555555555555" }, CancellationToken.None);

        Assert.Equal("11111111-2222-3333-4444-555555555555", Assert.Single(cliente.Mensajes).Remitente);
    }

    [Fact]
    public async Task HandleAsync_DatosInvalidos_DevuelveTodosLosErroresSinContactarAMicrosoft()
    {
        var cliente = new ClienteFalso();
        var solicitud = new EnviarCorreoOutlookRequest(
            TenantId: "no es tenant",
            ClientId: "no-es-guid",
            ClientSecret: "",
            Remitente: "sin-arroba",
            Para: ["bien@cliente.com;mal@"],
            Adjuntos: [new AdjuntoCorreo(" ", [1]), new AdjuntoCorreo("grande.bin", new byte[EnviarCorreoOutlookHandler.TamanoMaximoAdjuntos])]);

        var resultado = await CrearHandler(cliente).HandleAsync(solicitud, CancellationToken.None);

        var invalido = Assert.IsType<CorreoInvalido>(resultado);
        Assert.Equal(["tenantId", "clientId", "clientSecret", "remitente", "para", "adjuntos[0].nombre", "adjuntos"], invalido.Errores.Keys);
        Assert.Contains("'mal@'", Assert.Single(invalido.Errores["para"]), StringComparison.Ordinal);
        Assert.Contains("3 MB", Assert.Single(invalido.Errores["adjuntos"]), StringComparison.Ordinal);
        Assert.Empty(cliente.Accesos);
    }

    [Fact]
    public async Task HandleAsync_SinDestinatarios_InformaElCampoPara()
    {
        var resultado = await CrearHandler(new ClienteFalso()).HandleAsync(SolicitudValida() with { Para = [" ; "] }, CancellationToken.None);

        Assert.Equal("No se indicó ninguna dirección de destino.", Assert.Single(Assert.IsType<CorreoInvalido>(resultado).Errores["para"]));
    }

    [Fact]
    public async Task HandleAsync_CredencialesRechazadas_DevuelveElMotivoSinEnviar()
    {
        var cliente = new ClienteFalso { MotivoAcceso = "El client secret caducó." };

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        Assert.Equal("El client secret caducó.", Assert.IsType<CorreoRechazado>(resultado).Motivo);
        Assert.Empty(cliente.Mensajes);
    }

    [Fact]
    public async Task HandleAsync_GraphRechaza_DevuelveElMotivo()
    {
        var cliente = new ClienteFalso { MotivoEnvio = "No existe un buzón 'avisos@empresa.com' en el tenant." };

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        Assert.Equal("No existe un buzón 'avisos@empresa.com' en el tenant.", Assert.IsType<CorreoRechazado>(resultado).Motivo);
    }

    [Fact]
    public void ToString_NoIncluyeElSecreto()
    {
        Assert.DoesNotContain("secreto-de-prueba", SolicitudValida().ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("secreto-de-prueba", new CredencialesOutlook("t", "c", "secreto-de-prueba").ToString(), StringComparison.Ordinal);
    }

    private static EnviarCorreoOutlookHandler CrearHandler(IClienteOutlook cliente) =>
        new(cliente, new FakeTimeProvider(Ahora));

    private static EnviarCorreoOutlookRequest SolicitudValida() => new(
        TenantId: "contoso.onmicrosoft.com",
        ClientId: " 00000000-0000-0000-0000-000000000001 ",
        ClientSecret: "secreto-de-prueba",
        Remitente: "avisos@empresa.com",
        Para: ["destino@cliente.com"],
        Asunto: "Asunto",
        Cuerpo: "<p>Hola</p>");

    private sealed class ClienteFalso : IClienteOutlook
    {
        public string? MotivoAcceso { get; init; }

        public string? MotivoEnvio { get; init; }

        public List<CredencialesOutlook> Accesos { get; } = [];

        public List<MensajeOutlook> Mensajes { get; } = [];

        public Task<AccesoOutlook> ObtenerAccesoAsync(CredencialesOutlook credenciales, CancellationToken cancellationToken)
        {
            Accesos.Add(credenciales);
            return Task.FromResult(MotivoAcceso is null ? new AccesoOutlook("token-de-prueba", null) : new AccesoOutlook(null, MotivoAcceso));
        }

        public Task<string?> EnviarAsync(string tokenAcceso, MensajeOutlook mensaje, CancellationToken cancellationToken)
        {
            Assert.Equal("token-de-prueba", tokenAcceso);
            Mensajes.Add(mensaje);
            return Task.FromResult(MotivoEnvio);
        }
    }
}
