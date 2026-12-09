using ApiLambda.Application.Abstracciones;
using ApiLambda.Application.Mailchimp;
using ApiLambda.Application.Mailchimp.EnviarCampanaMailchimp;
using ApiLambda.Contracts.Mailchimp;
using Microsoft.Extensions.Time.Testing;

namespace ApiLambda.Tests.Unit.Mailchimp;

public sealed class EnviarCampanaMailchimpHandlerTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 11, 9, 18, 30, 15, 123, TimeSpan.Zero);

    public static EnviarCampanaMailchimpRequest SolicitudValida() => new(
        Subject: "Promoción de noviembre",
        FromName: "Notificaciones CRM",
        ReplyTo: "avisos@empresa.com",
        Email: "ana@cliente.com;luis@cliente.com",
        Name: "Ana López;Luis",
        Html: "<h1>Hola</h1>",
        ApiKey: "0123456789abcdef0123456789abcdef-us21");

    [Fact]
    public async Task HandleAsync_SolicitudValida_SigueLosPasosDelClrYDevuelveLosId()
    {
        var cliente = new ClienteMailchimpFalso();

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        var correcta = Assert.IsType<OperacionMailchimpCorrecta<EnviarCampanaMailchimpResponse>>(resultado);
        Assert.Equal(new EnviarCampanaMailchimpResponse("sent", "aud1", "5001", "camp9", 2, []), correcta.Respuesta with { Omitidos = [] });
        Assert.Empty(correcta.Respuesta.Omitidos);
        Assert.Equal(["audiencia", "segmento", "campana", "contenido", "envio"], cliente.Operaciones);
        Assert.Equal(new CuentaMailchimp("0123456789abcdef0123456789abcdef-us21", "us21"), cliente.Cuenta);
        Assert.Equal("SegmentoAuto_20261109183015123", cliente.NombreSegmento);
        Assert.Equal(new CampanaMailchimp("aud1", 5001, "Promoción de noviembre", "Notificaciones CRM", "avisos@empresa.com"), cliente.Campana);
        Assert.Equal("<h1>Hola</h1>", cliente.Html);
    }

    [Fact]
    public async Task HandleAsync_Nombres_PrimeraPalabraEsNombreYElRestoApellido()
    {
        var cliente = new ClienteMailchimpFalso();
        var solicitud = SolicitudValida() with
        {
            Email = " ana@cliente.com ; luis@cliente.com;sofia@cliente.com",
            Name = " Ana  María López ;Luis",
        };

        await CrearHandler(cliente).HandleAsync(solicitud, CancellationToken.None);

        // El CLR fallaba con IndexOutOfRange cuando había menos nombres que correos.
        Assert.Equal(
            [
                new ContactoMailchimp("ana@cliente.com", "Ana", "María López"),
                new ContactoMailchimp("luis@cliente.com", "Luis", ""),
                new ContactoMailchimp("sofia@cliente.com", "", ""),
            ],
            cliente.Contactos.OrderBy(c => c.Correo, StringComparer.Ordinal));
    }

    [Fact]
    public async Task HandleAsync_DireccionesRepetidasEInvalidas_LasOmiteYEnviaALasDemas()
    {
        var cliente = new ClienteMailchimpFalso();
        var solicitud = SolicitudValida() with
        {
            Email = "Ana@Cliente.com;no-es-correo;ana@cliente.com;;Luis <luis@cliente.com>",
            Name = "Ana;X;Ana2;;Luis",
        };

        var resultado = await CrearHandler(cliente).HandleAsync(solicitud, CancellationToken.None);

        var correcta = Assert.IsType<OperacionMailchimpCorrecta<EnviarCampanaMailchimpResponse>>(resultado);
        Assert.Equal(1, correcta.Respuesta.Contactos);
        Assert.Equal(["no-es-correo", "Luis <luis@cliente.com>"], correcta.Respuesta.Omitidos.Select(o => o.Email));
        Assert.Equal(new ContactoMailchimp("Ana@Cliente.com", "Ana", ""), Assert.Single(cliente.Contactos));
        Assert.Equal(["ana@cliente.com"], cliente.CorreosSegmento);
    }

    [Fact]
    public async Task HandleAsync_MailchimpRechazaUnContacto_LoOmiteDelSegmentoYLoInforma()
    {
        var cliente = new ClienteMailchimpFalso
        {
            RegistrosContacto = new Dictionary<string, RegistroContactoMailchimp>(StringComparer.OrdinalIgnoreCase)
            {
                ["luis@cliente.com"] = new(EstadoRegistroContacto.Omitido, "Dado de baja."),
            },
        };

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        var correcta = Assert.IsType<OperacionMailchimpCorrecta<EnviarCampanaMailchimpResponse>>(resultado);
        Assert.Equal(1, correcta.Respuesta.Contactos);
        Assert.Equal([new ContactoOmitidoMailchimp("luis@cliente.com", "Dado de baja.")], correcta.Respuesta.Omitidos);
        Assert.Equal(["ana@cliente.com"], cliente.CorreosSegmento);
    }

    [Fact]
    public async Task HandleAsync_MailchimpRechazaTodosLosContactos_NoCreaLaCampana()
    {
        var omitido = new RegistroContactoMailchimp(EstadoRegistroContacto.Omitido, "Dirección falsa.");
        var cliente = new ClienteMailchimpFalso
        {
            RegistrosContacto = new Dictionary<string, RegistroContactoMailchimp>(StringComparer.OrdinalIgnoreCase)
            {
                ["ana@cliente.com"] = omitido,
                ["luis@cliente.com"] = omitido,
            },
        };

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        var rechazada = Assert.IsType<OperacionMailchimpRechazada<EnviarCampanaMailchimpResponse>>(resultado);
        Assert.StartsWith("Mailchimp rechazó todos los destinatarios. ana@cliente.com: Dirección falsa.", rechazada.Motivo, StringComparison.Ordinal);
        Assert.Null(rechazada.Creados);
        Assert.Equal(["audiencia"], cliente.Operaciones);
    }

    [Fact]
    public async Task HandleAsync_FallaElRegistroDeUnContacto_NoCreaLaCampana()
    {
        var cliente = new ClienteMailchimpFalso
        {
            RegistrosContacto = new Dictionary<string, RegistroContactoMailchimp>(StringComparer.OrdinalIgnoreCase)
            {
                ["luis@cliente.com"] = new(EstadoRegistroContacto.Fallido, "Mailchimp no respondió a tiempo."),
            },
        };

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        var rechazada = Assert.IsType<OperacionMailchimpRechazada<EnviarCampanaMailchimpResponse>>(resultado);
        Assert.Equal("No se registraron los destinatarios en Mailchimp: Mailchimp no respondió a tiempo.", rechazada.Motivo);
        Assert.Equal(["audiencia"], cliente.Operaciones);
    }

    [Fact]
    public async Task HandleAsync_FallaLaAudiencia_NoRegistraContactos()
    {
        var cliente = new ClienteMailchimpFalso { Rechazar = "audiencia", MotivoRechazo = "API key inválida." };

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        var rechazada = Assert.IsType<OperacionMailchimpRechazada<EnviarCampanaMailchimpResponse>>(resultado);
        Assert.Equal("No se obtuvo la audiencia de Mailchimp: API key inválida.", rechazada.Motivo);
        Assert.Empty(cliente.Contactos);
    }

    [Theory]
    [InlineData("segmento", "No se creó el segmento de destinatarios: X", null)]
    [InlineData("campana", "No se creó la campaña: X", "segmento=5001")]
    [InlineData("contenido", "No se asignó el contenido de la campaña; quedó como borrador en Mailchimp: X", "segmento=5001,campana=camp9")]
    [InlineData("envio", "Mailchimp no envió la campaña; quedó como borrador: X", "segmento=5001,campana=camp9")]
    public async Task HandleAsync_FallaUnPaso_InformaElMotivoYLoCreado(string paso, string motivo, string? creados)
    {
        var cliente = new ClienteMailchimpFalso { Rechazar = paso, MotivoRechazo = "X" };

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        // El CLR devolvía éxito a SQL Server aunque Mailchimp no enviara la campaña.
        var rechazada = Assert.IsType<OperacionMailchimpRechazada<EnviarCampanaMailchimpResponse>>(resultado);
        Assert.Equal(motivo, rechazada.Motivo);
        Assert.Equal(creados, rechazada.Creados is null ? null : string.Join(",", rechazada.Creados.Select(c => $"{c.Key}={c.Value}")));
        Assert.Equal(paso, cliente.Operaciones[^1]);
    }

    [Fact]
    public async Task HandleAsync_IdDeSegmentoNoNumerico_NoCreaLaCampana()
    {
        var cliente = new ClienteMailchimpFalso { IdSegmento = "abc" };

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        var rechazada = Assert.IsType<OperacionMailchimpRechazada<EnviarCampanaMailchimpResponse>>(resultado);
        Assert.Equal("Mailchimp devolvió un Id. de segmento inesperado (abc).", rechazada.Motivo);
        Assert.Equal(["audiencia", "segmento"], cliente.Operaciones);
    }

    [Fact]
    public async Task HandleAsync_TodoVacio_InformaTodosLosErroresSinContactarAMailchimp()
    {
        var cliente = new ClienteMailchimpFalso();

        var resultado = await CrearHandler(cliente).HandleAsync(new EnviarCampanaMailchimpRequest(null, " ", null, null, null, "  ", null), CancellationToken.None);

        var invalida = Assert.IsType<SolicitudMailchimpInvalida<EnviarCampanaMailchimpResponse>>(resultado);
        Assert.Equal(["apiKey", "subject", "fromName", "replyTo", "html", "email"], invalida.Errores.Keys);
        Assert.Equal("No se indicó ningún destinatario.", Assert.Single(invalida.Errores["email"]));
        Assert.Empty(cliente.Operaciones);
    }

    [Theory]
    [InlineData("sin-centro-de-datos-")]
    [InlineData("f00dbabef00dbabe")]
    [InlineData("f00dbabe-us21.evil.com/x?")]
    [InlineData("f00dbabe-US21")]
    [InlineData("f00d babe-us21")]
    public async Task HandleAsync_ApiKeyMalFormada_LaRechazaSinRepetirla(string apiKey)
    {
        var cliente = new ClienteMailchimpFalso();

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida() with { ApiKey = apiKey }, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudMailchimpInvalida<EnviarCampanaMailchimpResponse>>(resultado);
        var mensaje = Assert.Single(invalida.Errores["apiKey"]);
        Assert.DoesNotContain(apiKey, mensaje, StringComparison.Ordinal);
        Assert.Empty(cliente.Operaciones);
    }

    [Fact]
    public async Task HandleAsync_DireccionesInvalidas_InformaLasDirecciones()
    {
        var resultado = await CrearHandler(new ClienteMailchimpFalso()).HandleAsync(
            SolicitudValida() with { Email = "ana;luis@", ReplyTo = "avisos" }, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudMailchimpInvalida<EnviarCampanaMailchimpResponse>>(resultado);
        Assert.Equal("La dirección de respuesta 'avisos' no es válida.", Assert.Single(invalida.Errores["replyTo"]));
        Assert.Equal("Ninguna dirección de destino es válida: 'ana', 'luis@'. Separe varias direcciones con punto y coma.", Assert.Single(invalida.Errores["email"]));
    }

    [Fact]
    public void ToString_NoIncluyeLaApiKey()
    {
        var solicitud = SolicitudValida();

        Assert.DoesNotContain(solicitud.ApiKey!, solicitud.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(solicitud.ApiKey!, new CuentaMailchimp(solicitud.ApiKey!, "us21").ToString(), StringComparison.Ordinal);
    }

    private static EnviarCampanaMailchimpHandler CrearHandler(IClienteMailchimp cliente) => new(cliente, new FakeTimeProvider(Ahora));
}
