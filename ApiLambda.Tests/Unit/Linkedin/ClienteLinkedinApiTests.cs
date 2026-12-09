using System.Net;
using System.Text;
using System.Text.Json;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Infrastructure.Linkedin;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace ApiLambda.Tests.Unit.Linkedin;

public sealed class ClienteLinkedinApiTests
{
    private static readonly SesionLinkedin Sesion = new("token-secreto", "202610");

    [Fact]
    public async Task IniciarSesionAsync_LinkedinAcepta_EnviaLasCredencialesEnElCuerpoYUsaLaVersionConfigurada()
    {
        var servidor = new ServidorSimulado(new Respuesta(HttpStatusCode.OK, """{"access_token":"token-nuevo","expires_in":5184000}"""));

        var respuesta = await CrearCliente(servidor, versionConfigurada: "202611")
            .IniciarSesionAsync(new CredencialesLinkedin("id-app", "secreto-app", "refresh-app"), null, CancellationToken.None);

        Assert.Equal(new SesionLinkedin("token-nuevo", "202611"), respuesta.Valor);
        var solicitud = Assert.Single(servidor.Solicitudes);
        Assert.Equal((HttpMethod.Post, "https://www.linkedin.com/oauth/v2/accessToken"), (solicitud.Metodo, solicitud.Uri.AbsoluteUri));
        Assert.Equal("application/x-www-form-urlencoded", solicitud.TipoContenido);
        Assert.Equal("grant_type=refresh_token&refresh_token=refresh-app&client_id=id-app&client_secret=secreto-app", solicitud.Cuerpo);
        Assert.DoesNotContain("secreto-app", solicitud.Uri.AbsoluteUri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, null, "202610")]
    [InlineData(" 202509 ", "202611", "202509")]
    public async Task IniciarSesionAsync_Version_LaPedidaTienePrioridadSobreLaConfiguradaYLaPredeterminada(string? pedida, string? configurada, string esperada)
    {
        var servidor = new ServidorSimulado(new Respuesta(HttpStatusCode.OK, """{"access_token":"t"}"""));

        var respuesta = await CrearCliente(servidor, configurada).IniciarSesionAsync(new CredencialesLinkedin("a", "b", "c"), pedida, CancellationToken.None);

        Assert.Equal(esperada, respuesta.Valor!.Version);
    }

    [Fact]
    public async Task IniciarSesionAsync_ClientSecretIncorrecto_DevuelveMotivoClasificado()
    {
        var servidor = new ServidorSimulado(new Respuesta(HttpStatusCode.Unauthorized, """{"error":"invalid_client","error_description":"Client authentication failed"}"""));

        var respuesta = await CrearCliente(servidor).IniciarSesionAsync(new CredencialesLinkedin("a", "b", "c"), null, CancellationToken.None);

        Assert.Null(respuesta.Valor);
        Assert.StartsWith("LinkedIn rechazó el Client ID o el Client Secret", respuesta.Motivo, StringComparison.Ordinal);
        Assert.Equal(401, respuesta.EstadoHttp);
    }

    [Fact]
    public async Task CrearCampanaAsync_LinkedinAcepta_EnviaLasCabecerasVersionadasYDevuelveElUrn()
    {
        var servidor = new ServidorSimulado(new Respuesta(HttpStatusCode.Created, string.Empty, ("x-restli-id", "929623786")));

        var respuesta = await CrearCliente(servidor).CrearCampanaAsync(Sesion, CargasLinkedinTests.Campana(), CancellationToken.None);

        Assert.Equal(RespuestaLinkedin.Correcta("urn:li:sponsoredCampaign:929623786"), respuesta);
        var solicitud = Assert.Single(servidor.Solicitudes);
        Assert.Equal((HttpMethod.Post, "https://api.linkedin.com/rest/adAccounts/512345678/adCampaigns"), (solicitud.Metodo, solicitud.Uri.AbsoluteUri));
        Assert.Equal(("Bearer token-secreto", "202610", "2.0.0", null), (solicitud.Autorizacion, solicitud.Version, solicitud.Protocolo, solicitud.MetodoRestli));
        Assert.Equal("application/json", solicitud.TipoContenido);
        Assert.Equal("DRAFT", JsonDocument.Parse(solicitud.Cuerpo).RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task CrearPostAsync_IdCodificadoEnLaCabecera_LoDecodifica()
    {
        var servidor = new ServidorSimulado(new Respuesta(HttpStatusCode.Created, string.Empty, ("x-restli-id", "urn%3Ali%3Ashare%3A7123")));
        var post = new PostLinkedin("urn:li:organization:1", "urn:li:sponsoredAccount:2", "Hola", ["urn:li:image:I1"], "https://a.mx", "LEARN_MORE", null);

        var respuesta = await CrearCliente(servidor).CrearPostAsync(Sesion, post, CancellationToken.None);

        Assert.Equal("urn:li:share:7123", respuesta.Valor);
        Assert.Equal("https://api.linkedin.com/rest/posts", Assert.Single(servidor.Solicitudes).Uri.AbsoluteUri);
    }

    [Fact]
    public async Task CrearFormularioAsync_SinIdEnLaRespuesta_LoInforma()
    {
        var servidor = new ServidorSimulado(new Respuesta(HttpStatusCode.Created, string.Empty));
        var formulario = new FormularioLinkedin("1", "F", "es_ES", null, null, "https://a.mx/p", null, null, "https://a.mx", [], ["¿Pregunta?"]);

        var respuesta = await CrearCliente(servidor).CrearFormularioAsync(Sesion, formulario, CancellationToken.None);

        Assert.Equal(RespuestaLinkedin.Rechazada<string>("LinkedIn no devolvió el identificador al crear el formulario de lead gen."), respuesta);
    }

    [Fact]
    public async Task CrearGrupoCampanasAsync_VersionVencida_DevuelveMotivoClasificadoConElCodigoHttp()
    {
        var servidor = new ServidorSimulado(new Respuesta((HttpStatusCode)426, """{"status":426,"code":"NONEXISTENT_VERSION","message":"Requested version 20250101 is not active"}"""));
        var grupo = new GrupoCampanasLinkedin("1", "G", "ACTIVE", 100m, "MXN", DateTime.UtcNow, DateTime.UtcNow.AddDays(1));

        var respuesta = await CrearCliente(servidor).CrearGrupoCampanasAsync(Sesion, grupo, CancellationToken.None);

        Assert.StartsWith("La versión de la API de LinkedIn indicada no está activa.", respuesta.Motivo, StringComparison.Ordinal);
        Assert.Equal(426, respuesta.EstadoHttp);
    }

    [Fact]
    public async Task SubirImagenAsync_LinkedinAcepta_InicializaYSubeElArchivoALaUrlFirmada()
    {
        var servidor = new ServidorSimulado(
            new Respuesta(HttpStatusCode.OK, """{"value":{"uploadUrl":"https://www.linkedin.com/dms-uploads/abc?ca=1","image":"urn:li:image:D4E"}}"""),
            new Respuesta(HttpStatusCode.Created, string.Empty));

        var respuesta = await CrearCliente(servidor).SubirImagenAsync(Sesion, "urn:li:organization:98765", [0xFF, 0xD8, 0xFF], CancellationToken.None);

        Assert.Equal("urn:li:image:D4E", respuesta.Valor);
        Assert.Equal(2, servidor.Solicitudes.Count);
        var inicio = servidor.Solicitudes[0];
        Assert.Equal("https://api.linkedin.com/rest/images?action=initializeUpload", inicio.Uri.AbsoluteUri);
        Assert.Equal("""{"initializeUploadRequest":{"owner":"urn:li:organization:98765"}}""", inicio.Cuerpo);
        var subida = servidor.Solicitudes[1];
        Assert.Equal((HttpMethod.Put, "https://www.linkedin.com/dms-uploads/abc?ca=1"), (subida.Metodo, subida.Uri.AbsoluteUri));
        Assert.Equal(("application/octet-stream", 3), (subida.TipoContenido, subida.Bytes));
    }

    [Theory]
    [InlineData("https://ejemplo.com/subida")]
    [InlineData("http://www.linkedin.com/dms-uploads/abc")]
    [InlineData("https://linkedin.com.atacante.mx/subida")]
    public async Task SubirImagenAsync_UrlDeSubidaAjena_NoEnviaElToken(string urlSubida)
    {
        var servidor = new ServidorSimulado(new Respuesta(HttpStatusCode.OK, $$$"""{"value":{"uploadUrl":"{{{urlSubida}}}","image":"urn:li:image:X"}}"""));

        var respuesta = await CrearCliente(servidor).SubirImagenAsync(Sesion, "urn:li:organization:1", [1], CancellationToken.None);

        Assert.Equal("LinkedIn devolvió una URL de subida de la imagen que no es de linkedin.com; no se envió la imagen.", respuesta.Motivo);
        Assert.Single(servidor.Solicitudes);
    }

    [Fact]
    public async Task ObtenerEstadoImagenAsync_CodificaElUrnEnLaRuta()
    {
        var servidor = new ServidorSimulado(new Respuesta(HttpStatusCode.OK, """{"id":"urn:li:image:D4E","status":"AVAILABLE"}"""));

        var respuesta = await CrearCliente(servidor).ObtenerEstadoImagenAsync(Sesion, "urn:li:image:D4E", CancellationToken.None);

        Assert.Equal("AVAILABLE", respuesta.Valor);
        Assert.Equal("https://api.linkedin.com/rest/images/urn%3Ali%3Aimage%3AD4E", Assert.Single(servidor.Solicitudes).Uri.AbsoluteUri);
    }

    [Fact]
    public async Task ObtenerCampanaAsync_LinkedinResponde_LeeMontosFechasYEntrega()
    {
        var servidor = new ServidorSimulado(new Respuesta(HttpStatusCode.OK, """
            {"id":929623786,"name":"camp_1","status":"ACTIVE","type":"SPONSORED_UPDATES","costType":"CPC","objectiveType":"LEAD_GENERATION",
             "campaignGroup":"urn:li:sponsoredCampaignGroup:700","dailyBudget":{"amount":"250.5","currencyCode":"MXN"},
             "totalBudget":{"amount":"7500","currencyCode":"MXN"},"runSchedule":{"start":1764547200000},"servingStatuses":["RUNNABLE"]}
            """));

        var respuesta = await CrearCliente(servidor).ObtenerCampanaAsync(Sesion, "512345678", "929623786", CancellationToken.None);

        var c = respuesta.Valor!;
        Assert.Equal(("929623786", "camp_1", "ACTIVE", "urn:li:sponsoredCampaignGroup:700"), (c.Id, c.Nombre, c.Estado, c.GrupoUrn));
        Assert.Equal((250.5m, 7500m, "MXN"), (c.PresupuestoDiario, c.PresupuestoTotal, c.Moneda));
        Assert.Equal(new DateTime(2025, 12, 1, 0, 0, 0, DateTimeKind.Utc), c.InicioUtc);
        Assert.Null(c.FinUtc);
        Assert.Equal(["RUNNABLE"], c.EstadosEntrega);
        Assert.Equal("https://api.linkedin.com/rest/adAccounts/512345678/adCampaigns/929623786", Assert.Single(servidor.Solicitudes).Uri.AbsoluteUri);
    }

    [Fact]
    public async Task ObtenerCampanaAsync_NoExiste_DevuelveElCodigo404()
    {
        var servidor = new ServidorSimulado(new Respuesta(HttpStatusCode.NotFound, """{"status":404,"message":"Not found"}"""));

        var respuesta = await CrearCliente(servidor).ObtenerCampanaAsync(Sesion, "1", "2", CancellationToken.None);

        Assert.Equal(404, respuesta.EstadoHttp);
        Assert.Null(respuesta.Valor);
    }

    [Fact]
    public async Task ObtenerCampanaAsync_CuerpoQueNoEsJson_LoInforma()
    {
        var servidor = new ServidorSimulado(new Respuesta(HttpStatusCode.OK, "<html></html>"));

        var respuesta = await CrearCliente(servidor).ObtenerCampanaAsync(Sesion, "1", "2", CancellationToken.None);

        Assert.Equal("LinkedIn respondió con un formato inesperado.", respuesta.Motivo);
    }

    [Fact]
    public async Task ListarCreativesAsync_VariasPaginas_LasLeeTodas()
    {
        var servidor = new ServidorSimulado(
            new Respuesta(HttpStatusCode.OK, """{"elements":[{"id":"urn:li:sponsoredCreative:1","intendedStatus":"ACTIVE","review":{"status":"APPROVED"}}],"metadata":{"nextPageToken":"p2"}}"""),
            new Respuesta(HttpStatusCode.OK, """{"elements":[{"id":"urn:li:sponsoredCreative:2","intendedStatus":"PAUSED"}],"metadata":{}}"""));

        var respuesta = await CrearCliente(servidor).ListarCreativesAsync(Sesion, "512345678", "urn:li:sponsoredCampaign:929623786", CancellationToken.None);

        Assert.Equal(
            [new CreativeLeidoLinkedin("urn:li:sponsoredCreative:1", "ACTIVE", "APPROVED"), new CreativeLeidoLinkedin("urn:li:sponsoredCreative:2", "PAUSED", null)],
            respuesta.Valor);
        Assert.Equal(
            "https://api.linkedin.com/rest/adAccounts/512345678/creatives?q=criteria&campaigns=List(urn%3Ali%3AsponsoredCampaign%3A929623786)",
            servidor.Solicitudes[0].Uri.AbsoluteUri);
        Assert.EndsWith("&pageToken=p2", servidor.Solicitudes[1].Uri.AbsoluteUri, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CambiarEstadoCreativeAsync_EnviaPartialUpdateConElUrnCodificado()
    {
        var servidor = new ServidorSimulado(new Respuesta(HttpStatusCode.NoContent, string.Empty));

        var respuesta = await CrearCliente(servidor).CambiarEstadoCreativeAsync(Sesion, "512345678", "urn:li:sponsoredCreative:888", "PAUSED", CancellationToken.None);

        Assert.Equal("PAUSED", respuesta.Valor);
        var solicitud = Assert.Single(servidor.Solicitudes);
        Assert.Equal(
            (HttpMethod.Post, "https://api.linkedin.com/rest/adAccounts/512345678/creatives/urn%3Ali%3AsponsoredCreative%3A888", "PARTIAL_UPDATE"),
            (solicitud.Metodo, solicitud.Uri.AbsoluteUri, solicitud.MetodoRestli));
        Assert.Equal("""{"patch":{"$set":{"intendedStatus":"PAUSED"}}}""", solicitud.Cuerpo);
    }

    [Fact]
    public async Task CambiarEstadoCampanaAsync_SinConexion_DevuelveMotivoSinCodigoHttp()
    {
        var servidor = new ServidorSimulado(new HttpRequestException("No such host is known."));

        var respuesta = await CrearCliente(servidor).CambiarEstadoCampanaAsync(Sesion, "1", "2", "ACTIVE", CancellationToken.None);

        Assert.Equal(RespuestaLinkedin.Rechazada<string>("No se pudo conectar con LinkedIn. Verifique la conexión a internet del servidor."), respuesta);
    }

    [Fact]
    public async Task CambiarEstadoCampanaAsync_SolicitudCancelada_PropagaLaCancelacion()
    {
        using var cancelacion = new CancellationTokenSource();
        await cancelacion.CancelAsync();
        var servidor = new ServidorSimulado(new Respuesta(HttpStatusCode.NoContent, string.Empty));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => CrearCliente(servidor).CambiarEstadoCampanaAsync(Sesion, "1", "2", "ACTIVE", cancelacion.Token));
    }

    private static ClienteLinkedinApi CrearCliente(ServidorSimulado servidor, string? versionConfigurada = null)
    {
        var configuracion = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["LinkedIn:Version"] = versionConfigurada })
            .Build();
        return new ClienteLinkedinApi(new HttpClient(servidor), configuracion, NullLogger<ClienteLinkedinApi>.Instance);
    }

    private sealed record Respuesta(HttpStatusCode Estado, string Cuerpo, params (string Nombre, string Valor)[] Cabeceras);

    private sealed record SolicitudRecibida(
        HttpMethod Metodo,
        Uri Uri,
        string? Autorizacion,
        string? Version,
        string? Protocolo,
        string? MetodoRestli,
        string? TipoContenido,
        string Cuerpo,
        int Bytes);

    private sealed class ServidorSimulado : HttpMessageHandler
    {
        private readonly Queue<Respuesta> _respuestas;
        private readonly Exception? _excepcion;

        public ServidorSimulado(params Respuesta[] respuestas) => _respuestas = new Queue<Respuesta>(respuestas);

        public ServidorSimulado(Exception excepcion) => (_respuestas, _excepcion) = (new Queue<Respuesta>(), excepcion);

        public List<SolicitudRecibida> Solicitudes { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_excepcion is not null)
            {
                throw _excepcion;
            }

            var bytes = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            Solicitudes.Add(new SolicitudRecibida(
                request.Method,
                request.RequestUri!,
                request.Headers.Authorization?.ToString(),
                Cabecera(request, "LinkedIn-Version"),
                Cabecera(request, "X-Restli-Protocol-Version"),
                Cabecera(request, "X-RestLi-Method"),
                request.Content?.Headers.ContentType?.MediaType,
                Encoding.UTF8.GetString(bytes),
                bytes.Length));

            var respuesta = _respuestas.Dequeue();
            var mensaje = new HttpResponseMessage(respuesta.Estado) { Content = new StringContent(respuesta.Cuerpo, Encoding.UTF8, "application/json") };
            foreach (var (nombre, valor) in respuesta.Cabeceras)
            {
                mensaje.Headers.TryAddWithoutValidation(nombre, valor);
            }

            return mensaje;
        }

        private static string? Cabecera(HttpRequestMessage request, string nombre) =>
            request.Headers.TryGetValues(nombre, out var valores) ? valores.FirstOrDefault() : null;
    }
}
