using ApiLambda.Application.Abstracciones;
using ApiLambda.Application.Linkedin;
using ApiLambda.Application.Linkedin.CrearPublicidadLinkedin;
using ApiLambda.Contracts.Linkedin;
using Microsoft.Extensions.Time.Testing;

namespace ApiLambda.Tests.Unit.Linkedin;

public sealed class CrearPublicidadLinkedinHandlerTests
{
    /// <summary>Hora fija de las pruebas: 24/11/2026 15:30:00 UTC.</summary>
    public static readonly DateTimeOffset Ahora = new(2026, 11, 24, 15, 30, 0, TimeSpan.Zero);

    public static readonly byte[] Jpg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10];
    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A];

    [Fact]
    public async Task HandleAsync_SolicitudValida_CreaTodoEnOrdenYActivaLaCampana()
    {
        var cliente = new ClienteLinkedinFalso();

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        var r = Assert.IsType<OperacionLinkedinCorrecta<CrearPublicidadLinkedinResponse>>(resultado).Respuesta;
        Assert.Equal(
            ("929623786", "urn:li:sponsoredCampaign:929623786", "urn:li:sponsoredCampaignGroup:700", "urn:li:adForm:100", "urn:li:share:555", "urn:li:sponsoredCreative:888"),
            (r.IdCampania, r.CampaignUrn, r.CampaignGroupUrn, r.FormularioUrn, r.PostUrn, r.CreativeUrn));
        Assert.Equal(["urn:li:image:I1"], r.Imagenes);
        Assert.Equal(("ACTIVE", 250m, 30), (r.Estado, r.PresupuestoDiario, r.Dias));
        Assert.Equal(
            ["sesion", "imagen", "estadoImagen", "formulario", "grupo", "campana", "post", "creative", "estadoCampana"],
            cliente.Operaciones);
        Assert.Equal([("campana", "929623786", "ACTIVE")], cliente.CambiosEstado);
    }

    [Fact]
    public async Task HandleAsync_SolicitudValida_EnviaLosValoresFijosDelClr()
    {
        var cliente = new ClienteLinkedinFalso();
        var solicitud = SolicitudValida() with
        {
            ClientId = " cliente ",
            Version = "202509",
            CuentaPublicitariaId = "urn:li:sponsoredAccount:512345678",
            PaginaEmpresaId = "urn:li:organization:98765",
            PreguntasPredefinidas = "first_name; EMAIL ;PHONE_NUMBER;EMAIL",
            PreguntasPersonalizadas = "¿Qué producto le interesa?",
            ExpansionAudienciaHabilitada = true,
        };

        await CrearHandler(cliente).HandleAsync(solicitud, CancellationToken.None);

        Assert.Equal("cliente", cliente.Credenciales!.ClientId);
        Assert.Equal("202509", cliente.VersionPedida);

        var formulario = cliente.Formulario!;
        Assert.Equal(("512345678", "camp_24112026_153000 - Formulario", "es_ES"), (formulario.CuentaId, formulario.Nombre, formulario.Locale));
        Assert.Equal(
            [new("FIRST_NAME", "firstName", "Nombre"), new("EMAIL", "emailAddress", "Correo electrónico"), new PreguntaPredefinidaLinkedin("PHONE_NUMBER", "phoneNumber", "Número de teléfono")],
            formulario.PreguntasPredefinidas);
        Assert.Equal(["¿Qué producto le interesa?"], formulario.PreguntasPersonalizadas);
        Assert.Equal(("https://www.ejemplo.com/privacidad", "https://www.ejemplo.com/landing"), (formulario.UrlPrivacidad, formulario.UrlDestino));

        var grupo = cliente.Grupo!;
        Assert.Equal(("camp_24112026_153000 - Grupo", "ACTIVE", 7500m, "MXN"), (grupo.Nombre, grupo.Estado, grupo.PresupuestoTotal, grupo.Moneda));

        var campana = cliente.CampanaCreada!;
        Assert.Equal(("urn:li:sponsoredCampaignGroup:700", "camp_24112026_153000"), (campana.GrupoUrn, campana.Nombre));
        Assert.Equal(("LEAD_GENERATION", "SPONSORED_UPDATES", "CPC", "OPTIMIZED", "NOT_POLITICAL"), (campana.Objetivo, campana.Tipo, campana.TipoCosto, campana.SeleccionCreative, campana.IntencionPolitica));
        Assert.Equal((7500m, 250m, 20.83m), (campana.PresupuestoTotal, campana.PresupuestoDiario, campana.CostoUnitario));
        Assert.Equal(("MXN", "es_MX", "es_ES"), (campana.Moneda, campana.Locale, campana.IdiomaInterfaz));
        Assert.Equal(["urn:li:geo:103323778"], campana.Ubicaciones);
        Assert.True(campana.ExpansionAudiencia);
        Assert.Null(campana.SegmentacionJson);

        var post = cliente.Post!;
        Assert.Equal(("urn:li:organization:98765", "urn:li:sponsoredAccount:512345678", "LEARN_MORE"), (post.OrganizationUrn, post.CuentaUrn, post.BotonLlamadaAccion));
        Assert.Equal(["urn:li:image:I1"], post.Imagenes);

        var creative = cliente.Creative!;
        Assert.Equal(
            ("urn:li:sponsoredCampaign:929623786", "urn:li:share:555", "ACTIVE", "urn:li:adForm:100", "LEARN_MORE"),
            (creative.CampaignUrn, creative.PostUrn, creative.Estado, creative.FormularioUrn, creative.BotonLlamadaAccion));
    }

    [Fact]
    public async Task HandleAsync_FechasSinZonaHoraria_LasTomaComoUtc()
    {
        var cliente = new ClienteLinkedinFalso();
        var solicitud = SolicitudValida() with
        {
            FechaInicio = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Unspecified),
            FechaFin = new DateTime(2026, 12, 11, 8, 0, 0, DateTimeKind.Unspecified),
        };

        var resultado = await CrearHandler(cliente).HandleAsync(solicitud, CancellationToken.None);

        Assert.Equal(10, Assert.IsType<OperacionLinkedinCorrecta<CrearPublicidadLinkedinResponse>>(resultado).Respuesta.Dias);
        Assert.Equal(new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc), cliente.Grupo!.InicioUtc);
        Assert.Equal(DateTimeKind.Utc, cliente.CampanaCreada!.FinUtc.Kind);
    }

    [Fact]
    public async Task HandleAsync_SinFechaInicio_EmpiezaAhora()
    {
        var cliente = new ClienteLinkedinFalso();

        await CrearHandler(cliente).HandleAsync(SolicitudValida() with { FechaInicio = null, PresupuestoTotal = 9000m }, CancellationToken.None);

        Assert.Equal(Ahora.UtcDateTime, cliente.CampanaCreada!.InicioUtc);
    }

    [Fact]
    public async Task HandleAsync_ActivarAlFinalFalso_DejaLaCampanaEnBorrador()
    {
        var cliente = new ClienteLinkedinFalso();

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida() with { ActivarAlFinal = false }, CancellationToken.None);

        Assert.Equal("DRAFT", Assert.IsType<OperacionLinkedinCorrecta<CrearPublicidadLinkedinResponse>>(resultado).Respuesta.Estado);
        Assert.Empty(cliente.CambiosEstado);
    }

    [Fact]
    public async Task HandleAsync_VariasImagenesConHuecos_LasSubeTodasEnOrdenParaElCarrusel()
    {
        var cliente = new ClienteLinkedinFalso();

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida() with { Imagen2 = null, Imagen3 = Png, Imagen7 = Jpg }, CancellationToken.None);

        Assert.IsType<OperacionLinkedinCorrecta<CrearPublicidadLinkedinResponse>>(resultado);
        Assert.Equal(3, cliente.Post!.Imagenes.Count);
        Assert.Equal(3, cliente.Operaciones.Count(o => o == "imagen"));
    }

    [Fact]
    public async Task HandleAsync_SegmentacionValida_LaEnviaCompacta()
    {
        var cliente = new ClienteLinkedinFalso();
        const string segmentacion = """
            { "include": { "and": [ { "or": { "urn:li:adTargetingFacet:industries": ["urn:li:industry:4"] } } ] } }
            """;

        await CrearHandler(cliente).HandleAsync(SolicitudValida() with { SegmentacionJson = segmentacion }, CancellationToken.None);

        Assert.Equal("""{"include":{"and":[{"or":{"urn:li:adTargetingFacet:industries":["urn:li:industry:4"]}}]}}""", cliente.CampanaCreada!.SegmentacionJson);
    }

    [Fact]
    public async Task HandleAsync_DatosInvalidos_DevuelveErroresPorCampoSinLlamarALinkedin()
    {
        var cliente = new ClienteLinkedinFalso();
        var solicitud = SolicitudValida() with
        {
            ClientSecret = " ",
            Version = "2025-09",
            CuentaPublicitariaId = "123/../456",
            PaginaEmpresaId = "",
            Imagen1 = null,
            UrlDestino = "ftp://ejemplo.com",
            PrivacyPolicyUrl = null,
            PreguntasPredefinidas = "NOMBRE_COMPLETO",
            FechaFin = null,
            PresupuestoTotal = 0,
            SegmentacionJson = "[1]",
        };

        var resultado = await CrearHandler(cliente).HandleAsync(solicitud, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudLinkedinInvalida<CrearPublicidadLinkedinResponse>>(resultado);
        Assert.Equal(
            ["clientSecret", "version", "cuentaPublicitariaId", "paginaEmpresaId", "imagen1", "urlDestino", "privacyPolicyUrl", "preguntasPredefinidas", "fechaFin", "presupuestoTotal", "segmentacionJson"],
            invalida.Errores.Keys);
        Assert.Contains("NOMBRE_COMPLETO", invalida.Errores["preguntasPredefinidas"][0], StringComparison.Ordinal);
        Assert.Empty(cliente.Operaciones);
    }

    [Fact]
    public async Task HandleAsync_PresupuestoDiarioMenorQueElMinimo_SugiereTotalODuracion()
    {
        var resultado = await CrearHandler(new ClienteLinkedinFalso()).HandleAsync(SolicitudValida() with { PresupuestoTotal = 3000m }, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudLinkedinInvalida<CrearPublicidadLinkedinResponse>>(resultado);
        Assert.Equal(
            "El presupuesto diario resultante (100.00 MXN durante 30 día(s)) es menor que el mínimo de LinkedIn (225 MXN): aumente el presupuesto total a 6750 MXN o más, o reduzca la duración a 13 día(s).",
            Assert.Single(invalida.Errores["presupuestoTotal"]));
    }

    [Fact]
    public async Task HandleAsync_MinimoPersonalizado_AceptaUnDiarioMenorQue225()
    {
        var resultado = await CrearHandler(new ClienteLinkedinFalso())
            .HandleAsync(SolicitudValida() with { PresupuestoTotal = 3000m, PresupuestoDiarioMinimo = 100m }, CancellationToken.None);

        Assert.Equal(100m, Assert.IsType<OperacionLinkedinCorrecta<CrearPublicidadLinkedinResponse>>(resultado).Respuesta.PresupuestoDiario);
    }

    [Theory]
    [InlineData("2026-12-01T00:00:00Z", "2026-12-01T00:00:00Z", "La fecha de fin debe ser posterior a la de inicio.")]
    [InlineData("2026-11-01T00:00:00Z", "2026-11-20T00:00:00Z", "La fecha de fin ya pasó.")]
    public async Task HandleAsync_FechaFinNoValida_DevuelveError(string inicio, string fin, string mensaje)
    {
        var solicitud = SolicitudValida() with
        {
            FechaInicio = DateTime.Parse(inicio, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal),
            FechaFin = DateTime.Parse(fin, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AdjustToUniversal),
        };

        var resultado = await CrearHandler(new ClienteLinkedinFalso()).HandleAsync(solicitud, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudLinkedinInvalida<CrearPublicidadLinkedinResponse>>(resultado);
        Assert.Equal(mensaje, Assert.Single(invalida.Errores["fechaFin"]));
    }

    [Fact]
    public async Task HandleAsync_ArchivoQueNoEsImagen_DevuelveErrorEnSuCampo()
    {
        var solicitud = SolicitudValida() with { Imagen3 = "%PDF-1.7"u8.ToArray() };

        var resultado = await CrearHandler(new ClienteLinkedinFalso()).HandleAsync(solicitud, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudLinkedinInvalida<CrearPublicidadLinkedinResponse>>(resultado);
        Assert.Equal(["imagen3"], invalida.Errores.Keys);
    }

    [Fact]
    public async Task HandleAsync_ImagenDeMasDe10Mb_DevuelveError()
    {
        var grande = new byte[CrearPublicidadLinkedinHandler.TamanoMaximoImagen + 1];
        Jpg.CopyTo(grande, 0);

        var resultado = await CrearHandler(new ClienteLinkedinFalso()).HandleAsync(SolicitudValida() with { Imagen1 = grande }, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudLinkedinInvalida<CrearPublicidadLinkedinResponse>>(resultado);
        Assert.StartsWith("La imagen pesa 10.0 MB", Assert.Single(invalida.Errores["imagen1"]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task HandleAsync_MasDe12Preguntas_DevuelveError()
    {
        var solicitud = SolicitudValida() with
        {
            PreguntasPredefinidas = string.Join(';', CatalogosLinkedin.PreguntasPredefinidas.Keys.Take(10)),
            PreguntasPersonalizadas = "Uno;Dos;Tres",
        };

        var resultado = await CrearHandler(new ClienteLinkedinFalso()).HandleAsync(solicitud, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudLinkedinInvalida<CrearPublicidadLinkedinResponse>>(resultado);
        Assert.Equal(
            "El formulario tiene 13 preguntas; LinkedIn admite como máximo 12 (predefinidas y personalizadas).",
            Assert.Single(invalida.Errores["preguntasPredefinidas"]));
    }

    [Fact]
    public async Task HandleAsync_SinPreguntas_DevuelveError()
    {
        var resultado = await CrearHandler(new ClienteLinkedinFalso())
            .HandleAsync(SolicitudValida() with { PreguntasPredefinidas = " ; ", PreguntasPersonalizadas = null }, CancellationToken.None);

        Assert.Contains("preguntasPredefinidas", Assert.IsType<SolicitudLinkedinInvalida<CrearPublicidadLinkedinResponse>>(resultado).Errores.Keys);
    }

    [Fact]
    public async Task HandleAsync_SegmentacionConUbicaciones_DevuelveError()
    {
        const string segmentacion = """{"include":{"and":[{"or":{"urn:li:adTargetingFacet:locations":["urn:li:geo:103323778"]}}]}}""";

        var resultado = await CrearHandler(new ClienteLinkedinFalso()).HandleAsync(SolicitudValida() with { SegmentacionJson = segmentacion }, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudLinkedinInvalida<CrearPublicidadLinkedinResponse>>(resultado);
        Assert.Contains("la agrega el backend", Assert.Single(invalida.Errores["segmentacionJson"]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task HandleAsync_LinkedinRechazaLasCredenciales_NoSubeImagenes()
    {
        var cliente = new ClienteLinkedinFalso { Rechazar = "sesion", MotivoRechazo = "El refresh token de LinkedIn venció." };

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        var rechazada = Assert.IsType<OperacionLinkedinRechazada<CrearPublicidadLinkedinResponse>>(resultado);
        Assert.Equal("No se obtuvo el acceso a LinkedIn: El refresh token de LinkedIn venció.", rechazada.Motivo);
        Assert.Null(rechazada.Creados);
        Assert.Equal(["sesion"], cliente.Operaciones);
    }

    [Fact]
    public async Task HandleAsync_LinkedinRechazaUnaImagenDelCarrusel_NoCreaNadaMas()
    {
        var cliente = new ClienteLinkedinFalso { Rechazar = "imagen", MotivoRechazo = "Imagen demasiado pequeña." };

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida() with { Imagen2 = Png }, CancellationToken.None);

        var rechazada = Assert.IsType<OperacionLinkedinRechazada<CrearPublicidadLinkedinResponse>>(resultado);
        Assert.Equal("No se subió la imagen 1: Imagen demasiado pequeña.", rechazada.Motivo);
        Assert.Null(rechazada.Creados);
        Assert.DoesNotContain("formulario", cliente.Operaciones);
    }

    [Fact]
    public async Task HandleAsync_FallaLaCampana_DevuelveLosObjetosYaCreados()
    {
        var cliente = new ClienteLinkedinFalso { Rechazar = "campana", MotivoRechazo = "Presupuesto inválido." };

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        var rechazada = Assert.IsType<OperacionLinkedinRechazada<CrearPublicidadLinkedinResponse>>(resultado);
        Assert.Equal(
            "No se creó la campaña: Presupuesto inválido. Ya se habían creado en LinkedIn: formulario urn:li:adForm:100, grupo de campañas urn:li:sponsoredCampaignGroup:700. Revíselos en Campaign Manager.",
            rechazada.Motivo);
        Assert.Equal(
            new Dictionary<string, string> { ["formulario"] = "urn:li:adForm:100", ["grupoCampanas"] = "urn:li:sponsoredCampaignGroup:700" },
            rechazada.Creados);
        Assert.DoesNotContain("post", cliente.Operaciones);
    }

    [Fact]
    public async Task HandleAsync_FallaLaActivacion_IndicaQueQuedoEnBorradorConTodoCreado()
    {
        var cliente = new ClienteLinkedinFalso { Rechazar = "estadoCampana", MotivoRechazo = "Falta método de pago." };

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        var rechazada = Assert.IsType<OperacionLinkedinRechazada<CrearPublicidadLinkedinResponse>>(resultado);
        Assert.StartsWith("No se activó la campaña (quedó en borrador): Falta método de pago.", rechazada.Motivo, StringComparison.Ordinal);
        Assert.Equal(["formulario", "grupoCampanas", "campana", "post", "creative"], rechazada.Creados!.Keys);
    }

    [Fact]
    public async Task HandleAsync_ImagenEnProceso_EsperaHastaQueEsteDisponible()
    {
        var reloj = new FakeTimeProvider(Ahora);
        var cliente = new ClienteLinkedinFalso { EstadosImagen = ["PROCESSING", "PROCESSING", "AVAILABLE"] };

        var resultado = await EjecutarAvanzandoElReloj(new CrearPublicidadLinkedinHandler(cliente, reloj), reloj, SolicitudValida());

        Assert.IsType<OperacionLinkedinCorrecta<CrearPublicidadLinkedinResponse>>(resultado);
        Assert.Equal(3, cliente.Operaciones.Count(o => o == "estadoImagen"));
    }

    [Fact]
    public async Task HandleAsync_ImagenNuncaDisponible_RechazaTrasDoceConsultas()
    {
        var reloj = new FakeTimeProvider(Ahora);
        var cliente = new ClienteLinkedinFalso { EstadosImagen = ["PROCESSING"] };

        var resultado = await EjecutarAvanzandoElReloj(new CrearPublicidadLinkedinHandler(cliente, reloj), reloj, SolicitudValida());

        var rechazada = Assert.IsType<OperacionLinkedinRechazada<CrearPublicidadLinkedinResponse>>(resultado);
        Assert.Equal("No se subió la imagen: LinkedIn no terminó de procesar la imagen en 17 segundos. Intente de nuevo.", rechazada.Motivo);
        Assert.Equal(CrearPublicidadLinkedinHandler.IntentosEsperaImagen, cliente.Operaciones.Count(o => o == "estadoImagen"));
    }

    [Fact]
    public async Task HandleAsync_LinkedinNoPuedeProcesarLaImagen_RechazaSinEsperar()
    {
        var cliente = new ClienteLinkedinFalso { EstadosImagen = ["PROCESSING_FAILED"] };

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        var rechazada = Assert.IsType<OperacionLinkedinRechazada<CrearPublicidadLinkedinResponse>>(resultado);
        Assert.Contains("PROCESSING_FAILED", rechazada.Motivo, StringComparison.Ordinal);
        Assert.Single(cliente.Operaciones, o => o == "estadoImagen");
    }

    [Theory]
    [InlineData("7500", 30, "250")]
    [InlineData("1000", 3, "333.33")]
    [InlineData("226.999", 1, "226.99")]
    [InlineData("500", 0, "500")]
    public void PresupuestoDiario_TotalYDias_RedondeaHaciaAbajoADosDecimales(string total, int dias, string esperado)
    {
        var ci = System.Globalization.CultureInfo.InvariantCulture;

        Assert.Equal(decimal.Parse(esperado, ci), CrearPublicidadLinkedinHandler.PresupuestoDiario(decimal.Parse(total, ci), dias));
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xDB }, true)]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D }, true)]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39, 0x61 }, true)]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46 }, false)]
    [InlineData(new byte[] { 0xFF, 0xD8 }, false)]
    public void EsImagenAdmitida_FirmaDelArchivo_AceptaSoloJpgPngGif(byte[] contenido, bool esperado) =>
        Assert.Equal(esperado, CrearPublicidadLinkedinHandler.EsImagenAdmitida(contenido));

    public static CrearPublicidadLinkedinRequest SolicitudValida() => new(
        ClientId: "cliente",
        ClientSecret: "secreto",
        RefreshToken: "refresh",
        Version: null,
        CuentaPublicitariaId: "512345678",
        PaginaEmpresaId: "98765",
        PresupuestoTotal: 7500m,
        PresupuestoDiarioMinimo: null,
        TextoAnuncio: "Conoce nuestro ERP",
        TextoAlternativoImagen: "ERP en la nube",
        Imagen1: Jpg,
        Imagen2: null,
        Imagen3: null,
        Imagen4: null,
        Imagen5: null,
        Imagen6: null,
        Imagen7: null,
        Imagen8: null,
        Imagen9: null,
        Imagen10: null,
        UrlDestino: "https://www.ejemplo.com/landing",
        FechaInicio: new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc),
        FechaFin: new DateTime(2026, 12, 31, 0, 0, 0, DateTimeKind.Utc),
        ActivarAlFinal: null,
        ExpansionAudienciaHabilitada: null,
        FormHeadline: "Solicita información",
        FormDetalles: "Te contactamos en 24 h",
        FormMensajeConfirmacion: "¡Gracias!",
        PrivacyPolicyUrl: "https://www.ejemplo.com/privacidad",
        PrivacyPolicyTexto: "Aviso de privacidad",
        PreguntasPredefinidas: "FIRST_NAME;LAST_NAME;EMAIL",
        PreguntasPersonalizadas: null,
        SegmentacionJson: null);

    private static CrearPublicidadLinkedinHandler CrearHandler(ClienteLinkedinFalso cliente) => new(cliente, new FakeTimeProvider(Ahora));

    /// <summary>Avanza el reloj falso hasta que el handler termina las pausas entre consultas de la imagen.</summary>
    private static async Task<ResultadoLinkedin<CrearPublicidadLinkedinResponse>> EjecutarAvanzandoElReloj(
        CrearPublicidadLinkedinHandler handler, FakeTimeProvider reloj, CrearPublicidadLinkedinRequest solicitud)
    {
        var tarea = handler.HandleAsync(solicitud, CancellationToken.None);
        for (var i = 0; i < 100 && !tarea.IsCompleted; i++)
        {
            reloj.Advance(CrearPublicidadLinkedinHandler.PausaEsperaImagen);
            await Task.Delay(10);
        }

        return await tarea;
    }
}
