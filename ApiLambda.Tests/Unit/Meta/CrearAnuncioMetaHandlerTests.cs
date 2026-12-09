using ApiLambda.Application.Meta;
using ApiLambda.Application.Meta.CrearAnuncioMeta;
using ApiLambda.Contracts.Meta;
using Microsoft.Extensions.Time.Testing;

namespace ApiLambda.Tests.Unit.Meta;

public sealed class CrearAnuncioMetaHandlerTests
{
    private static readonly byte[] Jpg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0x10];

    [Fact]
    public async Task HandleAsync_SolicitudValida_CreaTodoEnOrdenConLaImagenPrimero()
    {
        var cliente = new ClienteMetaFalso();

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        var correcta = Assert.IsType<OperacionMetaCorrecta<CrearAnuncioMetaResponse>>(resultado);
        Assert.Equal(new CrearAnuncioMetaResponse("500", "200", "300", "100", "400", "hash-imagen"), correcta.Respuesta);
        Assert.Equal(["imagen", "formulario", "campana", "conjunto", "creativo", "anuncio"], cliente.Operaciones);
        Assert.All(cliente.Tokens, t => Assert.Equal("token-meta", t));
        Assert.Equal("imagen.jpg", cliente.NombreImagen);
    }

    [Fact]
    public async Task HandleAsync_SolicitudValida_NormalizaLosDatosComoElClr()
    {
        var cliente = new ClienteMetaFalso();
        var solicitud = SolicitudValida() with
        {
            AdAccountId = " act_1310718230798493 ",
            Preguntas = ["full_name;email", "phone_number"],
            Generos = ["male;female"],
            Idiomas = ["es_MX;en_US"],
            Intereses = ["6003139266461"],
            TituloAgradecimiento = "  ",
            Agradecimiento = "Te contactaremos",
            InstagramActorId = "",
        };

        await CrearHandler(cliente).HandleAsync(solicitud, CancellationToken.None);

        // Marca de tiempo con la hora local del servidor (CLR: AppendDateTime).
        Assert.Equal("Formulario Lead_20251222_183000", cliente.Formulario!.Nombre);
        Assert.Equal(["FULL_NAME", "EMAIL", "PHONE_NUMBER"], cliente.Formulario.Preguntas);
        Assert.Null(cliente.Formulario.TituloAgradecimiento);
        Assert.Equal("Te contactaremos", cliente.Formulario.Agradecimiento);

        Assert.Equal("1310718230798493", cliente.Campana!.CuentaPublicitariaId);
        Assert.Equal("Campaña Prueba_20251222_183000", cliente.Campana.Nombre);
        Assert.Equal("2025-12-23T00:00:00-0600", cliente.Campana.Inicio);

        var conjunto = cliente.Conjunto!;
        Assert.Equal("200", conjunto.CampanaId);
        Assert.Equal(10000, conjunto.PresupuestoDiario);
        Assert.Equal(["MX"], conjunto.Paises);
        Assert.Equal(["facebook"], conjunto.Plataformas);
        Assert.Equal([1, 2], conjunto.Generos);
        Assert.Equal([1002, 6], conjunto.Idiomas);
        Assert.Equal(["6003139266461"], conjunto.Intereses);
        Assert.Equal((18, 50, 500), (conjunto.EdadMinima, conjunto.EdadMaxima, conjunto.Puja));

        var creativo = cliente.Creativo!;
        Assert.Equal(("100", "hash-imagen", "Anuncio Prueba"), (creativo.FormularioId, creativo.ImagenHash, creativo.Titulo));
        Assert.Null(creativo.InstagramActorId);

        Assert.Equal(("300", "400", "PAUSED"), (cliente.Anuncio!.ConjuntoId, cliente.Anuncio.CreativoId, cliente.Anuncio.Estatus));
    }

    [Fact]
    public async Task HandleAsync_SinPreguntasNiPlataformas_UsaLosValoresPredeterminadosDelClr()
    {
        var cliente = new ClienteMetaFalso();

        await CrearHandler(cliente).HandleAsync(SolicitudValida() with { Preguntas = null, Plataformas = [""] }, CancellationToken.None);

        Assert.Equal(["FULL_NAME", "EMAIL", "PHONE"], cliente.Formulario!.Preguntas);
        Assert.Equal(["facebook"], cliente.Conjunto!.Plataformas);
    }

    [Theory]
    [InlineData("", "", "MX", "", "")]
    [InlineData("", "3886", "", "3886", "")]
    [InlineData("2673660", "3886", "", "", "2673660")]
    public async Task HandleAsync_Ubicaciones_PriorizaCiudadesLuegoRegionesLuegoPaises(
        string ciudades, string regiones, string paisesEsperados, string regionesEsperadas, string ciudadesEsperadas)
    {
        var cliente = new ClienteMetaFalso();
        var solicitud = SolicitudValida() with { Paises = ["MX"], Regiones = [regiones], Ciudades = [ciudades] };

        await CrearHandler(cliente).HandleAsync(solicitud, CancellationToken.None);

        var conjunto = cliente.Conjunto!;
        Assert.Equal(CatalogosMeta.Valores([paisesEsperados]), conjunto.Paises);
        Assert.Equal(CatalogosMeta.Valores([regionesEsperadas]), conjunto.Regiones);
        Assert.Equal(CatalogosMeta.Valores([ciudadesEsperadas]), conjunto.Ciudades);
    }

    [Fact]
    public async Task HandleAsync_DatosInvalidos_DevuelveTodosLosErroresSinContactarAMeta()
    {
        var cliente = new ClienteMetaFalso();
        var solicitud = SolicitudValida() with
        {
            AccessToken = " ",
            PageId = "pagina",
            UrlPrivacidad = "alfreds.shop",
            Preguntas = ["full name"],
            FechaInicio = "23/12/2025",
            PresupuestoDiario = "100.50",
            Paises = ["Mexico"],
            Plataformas = ["tiktok"],
            Generos = ["otro"],
            Idiomas = ["klingon"],
            EdadMinima = 10,
            EdadMaxima = null,
            Puja = 0,
            NombreAnuncio = "",
            Imagen = [1, 2, 3, 4],
            InstagramActorId = "@cuenta",
        };

        var resultado = await CrearHandler(cliente).HandleAsync(solicitud, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudMetaInvalida<CrearAnuncioMetaResponse>>(resultado);
        Assert.Equal(
            ["accessToken", "pageId", "urlPrivacidad", "preguntas", "fechaInicio", "presupuestoDiario", "paises", "plataformas", "generos", "idiomas", "edadMinima", "edadMaxima", "puja", "nombreAnuncio", "imagen", "instagramActorId"],
            invalida.Errores.Keys);
        Assert.Contains("ISO 8601", Assert.Single(invalida.Errores["fechaInicio"]), StringComparison.Ordinal);
        Assert.Empty(cliente.Operaciones);
    }

    [Fact]
    public async Task HandleAsync_SinUbicacionYFechasInvertidas_LoInforma()
    {
        var solicitud = SolicitudValida() with { Paises = [], FechaInicio = "2025-12-24T00:00:00-06:00", FechaFin = "2025-12-23T23:59:00-06:00" };

        var resultado = await CrearHandler(new ClienteMetaFalso()).HandleAsync(solicitud, CancellationToken.None);

        var errores = Assert.IsType<SolicitudMetaInvalida<CrearAnuncioMetaResponse>>(resultado).Errores;
        Assert.Contains("posterior", Assert.Single(errores["fechaFin"]), StringComparison.Ordinal);
        Assert.Contains("Meta exige una ubicación", Assert.Single(errores["paises"]), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2025-12-23T00:00:00-0600")]
    [InlineData("2025-12-23T00:00:00-06:00")]
    [InlineData("2025-12-23T06:00:00Z")]
    [InlineData("2025-12-23T00:00-0600")]
    public async Task HandleAsync_FechaIsoConZona_LaAceptaYLaEnviaSinCambios(string fecha)
    {
        var cliente = new ClienteMetaFalso();

        await CrearHandler(cliente).HandleAsync(SolicitudValida() with { FechaInicio = fecha, FechaFin = null }, CancellationToken.None);

        Assert.Equal(fecha, cliente.Campana!.Inicio);
        Assert.Null(cliente.Campana.Fin);
    }

    [Fact]
    public async Task HandleAsync_FallaElConjunto_IndicaElPasoYLoQueYaSeCreo()
    {
        var cliente = new ClienteMetaFalso { Rechazar = "conjunto", MotivoRechazo = "La puja es demasiado baja." };

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        var rechazada = Assert.IsType<OperacionMetaRechazada<CrearAnuncioMetaResponse>>(resultado);
        Assert.Equal(
            "No se creó el conjunto de anuncios: La puja es demasiado baja. Ya se habían creado en Meta: formulario 100, campaña 200. Revíselos en el Administrador de anuncios.",
            rechazada.Motivo);
        Assert.Equal(new Dictionary<string, string> { ["formulario"] = "100", ["campana"] = "200" }, rechazada.Creados);
        Assert.Equal(["imagen", "formulario", "campana", "conjunto"], cliente.Operaciones);
    }

    [Fact]
    public async Task HandleAsync_FallaLaImagen_NoCreaNada()
    {
        var cliente = new ClienteMetaFalso { Rechazar = "imagen", MotivoRechazo = "Imagen demasiado pequeña." };

        var resultado = await CrearHandler(cliente).HandleAsync(SolicitudValida(), CancellationToken.None);

        var rechazada = Assert.IsType<OperacionMetaRechazada<CrearAnuncioMetaResponse>>(resultado);
        Assert.Equal("No se subió la imagen: Imagen demasiado pequeña.", rechazada.Motivo);
        Assert.Null(rechazada.Creados);
        Assert.Equal(["imagen"], cliente.Operaciones);
    }

    [Theory]
    [InlineData(new byte[] { 0xFF, 0xD8, 0xFF, 0xDB }, ".jpg")]
    [InlineData(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D }, ".png")]
    [InlineData(new byte[] { 0x47, 0x49, 0x46, 0x38, 0x39 }, ".gif")]
    [InlineData(new byte[] { 0x42, 0x4D, 0, 0 }, ".bmp")]
    [InlineData(new byte[] { 0x49, 0x49, 0x2A, 0x00 }, ".tiff")]
    [InlineData(new byte[] { 0x25, 0x50, 0x44, 0x46 }, null)]
    public void ExtensionImagen_SegunLaFirma_DevuelveLaExtensionONulo(byte[] contenido, string? esperada)
    {
        Assert.Equal(esperada, CrearAnuncioMetaHandler.ExtensionImagen(contenido));
    }

    [Fact]
    public void ToString_NoIncluyeElToken()
    {
        Assert.DoesNotContain("token-meta", SolicitudValida().ToString(), StringComparison.Ordinal);
    }

    private static CrearAnuncioMetaHandler CrearHandler(ClienteMetaFalso cliente)
    {
        var reloj = new FakeTimeProvider(new DateTimeOffset(2025, 12, 23, 0, 30, 0, TimeSpan.Zero));
        reloj.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("Prueba-06", TimeSpan.FromHours(-6), "Prueba-06", "Prueba-06"));
        return new(cliente, reloj);
    }

    /// <summary>Los valores del ejemplo de <c>dbo.CRMMetaCrearAnuncio</c>.</summary>
    internal static CrearAnuncioMetaRequest SolicitudValida() => new(
        AccessToken: "token-meta",
        PageId: "721071717752517",
        AdAccountId: "1310718230798493",
        NombreFormulario: "Formulario Lead",
        TituloAgradecimiento: "¡Gracias!",
        Agradecimiento: "Te contactaremos pronto",
        BotonAgradecimiento: "Ver sitio",
        UrlPrivacidad: "https://alfreds.shop/",
        Preguntas: ["full_name;email;phone"],
        UrlSitio: "https://alfreds.shop/",
        NombreCampana: "Campaña Prueba",
        FechaInicio: "2025-12-23T00:00:00-0600",
        FechaFin: "2025-12-24T23:59:00-0600",
        NombreConjunto: "Adset Test",
        PresupuestoDiario: "10000",
        Paises: ["MX"],
        Plataformas: ["facebook"],
        Generos: ["male;female"],
        Intereses: [""],
        Comportamientos: [""],
        Idiomas: [""],
        Regiones: [""],
        Ciudades: [""],
        EdadMinima: 18,
        EdadMaxima: 50,
        Puja: 500,
        NombreAnuncio: "Anuncio Prueba",
        Mensaje: "Grandes ofertas en alfreds shop",
        UrlPagina: "https://web.facebook.com/profile.php?id=61577659989546",
        Imagen: Jpg,
        InstagramActorId: null);
}
