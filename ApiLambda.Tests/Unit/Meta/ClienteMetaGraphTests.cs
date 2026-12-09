using System.Net;
using System.Text;
using System.Text.Json;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Infrastructure.Meta;
using Microsoft.Extensions.Logging.Abstractions;

namespace ApiLambda.Tests.Unit.Meta;

public sealed class ClienteMetaGraphTests
{
    [Fact]
    public async Task CrearCampanaAsync_MetaAcepta_EnviaElTokenEnLaCabeceraYNoEnLaUrl()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.OK, """{"id":"120200"}"""));

        var respuesta = await CrearCliente(servidor).CrearCampanaAsync("token-secreto", new CampanaMeta("131", "C_1", null, null), CancellationToken.None);

        Assert.Equal(RespuestaMeta.Correcta("120200"), respuesta);
        var solicitud = Assert.Single(servidor.Solicitudes);
        Assert.Equal((HttpMethod.Post, "https://graph.facebook.com/v23.0/act_131/campaigns"), (solicitud.Metodo, solicitud.Uri.ToString()));
        Assert.Equal("Bearer token-secreto", solicitud.Autorizacion);
        Assert.DoesNotContain("token-secreto", solicitud.Uri.ToString(), StringComparison.Ordinal);
        Assert.Equal("application/json", solicitud.TipoContenido);
        Assert.Equal("OUTCOME_LEADS", JsonDocument.Parse(solicitud.Cuerpo).RootElement.GetProperty("objective").GetString());
    }

    [Fact]
    public async Task CrearFormularioAsync_TokenCaducado_DevuelveMotivoClasificado()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.BadRequest, """{"error":{"message":"Session has expired","type":"OAuthException","code":190,"error_subcode":463}}"""));
        var formulario = new FormularioMeta("721", "F", ["EMAIL"], "https://a.mx/p", "https://a.mx/", null, null, null);

        var respuesta = await CrearCliente(servidor).CrearFormularioAsync("token", formulario, CancellationToken.None);

        Assert.Equal(RespuestaMeta.Rechazada("El access token de Meta caducó. Genere uno nuevo."), respuesta);
        Assert.Equal("https://graph.facebook.com/v23.0/721/leadgen_forms", Assert.Single(servidor.Solicitudes).Uri.ToString());
    }

    [Fact]
    public async Task CrearAnuncioAsync_RespuestaSinId_LoInforma()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.OK, "{}"));

        var respuesta = await CrearCliente(servidor).CrearAnuncioAsync("token", new AnuncioMeta("131", "A", "300", "400", "PAUSED"), CancellationToken.None);

        Assert.Equal(RespuestaMeta.Rechazada("Meta no devolvió el resultado al crear anuncio."), respuesta);
    }

    [Fact]
    public async Task SubirImagenAsync_MetaAcepta_EnviaMultipartConElCampoFilenameYDevuelveElHash()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.OK, """{"images":{"imagen.png":{"hash":"abc123","url":"https://x"}}}"""));

        var respuesta = await CrearCliente(servidor).SubirImagenAsync("token", "131", "imagen.png", [0x89, 0x50, 0x4E, 0x47], CancellationToken.None);

        Assert.Equal(RespuestaMeta.Correcta("abc123"), respuesta);
        var solicitud = Assert.Single(servidor.Solicitudes);
        Assert.Equal("https://graph.facebook.com/v23.0/act_131/adimages", solicitud.Uri.ToString());
        Assert.Equal("multipart/form-data", solicitud.TipoContenido);
        Assert.Contains("name=filename; filename=imagen.png", solicitud.Cuerpo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ObtenerEstatusAsync_MetaResponde_DevuelveElEstatusEfectivo()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.OK, """{"effective_status":"PAUSED","id":"120236"}"""));

        var respuesta = await CrearCliente(servidor).ObtenerEstatusAsync("token", "120236", CancellationToken.None);

        Assert.Equal(RespuestaMeta.Correcta("PAUSED"), respuesta);
        var solicitud = Assert.Single(servidor.Solicitudes);
        Assert.Equal((HttpMethod.Get, "https://graph.facebook.com/v23.0/120236?fields=effective_status"), (solicitud.Metodo, solicitud.Uri.ToString()));
    }

    [Theory]
    [InlineData("""{"success":true}""", true)]
    [InlineData("""{"success":false}""", false)]
    public async Task ActualizarEstatusAsync_SegunLaConfirmacion_DevuelveElEstatusOElRechazo(string cuerpo, bool correcto)
    {
        var servidor = new ServidorSimulado((HttpStatusCode.OK, cuerpo));

        var respuesta = await CrearCliente(servidor).ActualizarEstatusAsync("token", "120236", "ACTIVE", CancellationToken.None);

        Assert.Equal(correcto ? RespuestaMeta.Correcta("ACTIVE") : RespuestaMeta.Rechazada("Meta no confirmó el cambio de estatus."), respuesta);
        var solicitud = Assert.Single(servidor.Solicitudes);
        Assert.Equal((HttpMethod.Post, "https://graph.facebook.com/v23.0/120236", """{"status":"ACTIVE"}"""), (solicitud.Metodo, solicitud.Uri.ToString(), solicitud.Cuerpo));
    }

    [Fact]
    public async Task ObtenerProspectosAsync_VariasPaginas_SigueElCursorHastaQueNoHayNext()
    {
        var servidor = new ServidorSimulado(
            (HttpStatusCode.OK, """{"creative":{"id":"400"},"id":"120236"}"""),
            (HttpStatusCode.OK, """{"object_story_spec":{"page_id":"721","link_data":{"call_to_action":{"type":"LEARN_MORE","value":{"lead_gen_form_id":"900"}}}},"id":"400"}"""),
            (HttpStatusCode.OK, """
                {"data":[{"id":"L1","created_time":"2025-12-23T10:15:00+0000","ad_id":"120236","platform":"fb",
                          "field_data":[{"name":"email","values":["ana@correo.com"]},{"name":"edad","values":[]}]}],
                 "paging":{"cursors":{"before":"A","after":"B"},"next":"https://graph.facebook.com/v23.0/900/leads?after=B"}}
                """),
            (HttpStatusCode.OK, """{"data":[{"id":"L2","field_data":[]}],"paging":{"cursors":{"before":"B","after":"C"}}}"""));

        var leidos = await CrearCliente(servidor).ObtenerProspectosAsync("token", "120236", CancellationToken.None);

        Assert.Null(leidos.Motivo);
        Assert.Equal("900", leidos.FormularioId);
        Assert.Equal(["L1", "L2"], leidos.Leads.Select(l => l.Id));
        var primero = leidos.Leads[0];
        Assert.Equal(("120236", "2025-12-23T10:15:00+0000", "fb"), (primero.AnuncioId, primero.FechaCreacion, primero.Plataforma));
        Assert.Equal(["email", "edad"], primero.Campos.Select(c => c.Key));
        Assert.Equal(["ana@correo.com"], primero.Campos[0].Value);
        Assert.Empty(primero.Campos[1].Value);

        Assert.Equal(
        [
            "https://graph.facebook.com/v23.0/120236?fields=creative",
            "https://graph.facebook.com/v23.0/400?fields=object_story_spec",
            "https://graph.facebook.com/v23.0/900/leads?fields=id%2Ccreated_time%2Cad_id%2Cform_id%2Cfield_data%2Cplatform&limit=100",
            "https://graph.facebook.com/v23.0/900/leads?fields=id%2Ccreated_time%2Cad_id%2Cform_id%2Cfield_data%2Cplatform&limit=100&after=B",
        ],
        servidor.Solicitudes.Select(s => s.Uri.ToString()));
        Assert.All(servidor.Solicitudes, s => Assert.Equal("Bearer token", s.Autorizacion));
    }

    [Fact]
    public async Task ObtenerProspectosAsync_AnuncioSinFormulario_LoInforma()
    {
        var servidor = new ServidorSimulado(
            (HttpStatusCode.OK, """{"creative":{"id":"400"}}"""),
            (HttpStatusCode.OK, """{"object_story_spec":{"page_id":"721","link_data":{"link":"https://a.mx/"}}}"""));

        var leidos = await CrearCliente(servidor).ObtenerProspectosAsync("token", "120236", CancellationToken.None);

        Assert.Equal("El anuncio 120236 no usa un formulario instantáneo; no tiene prospectos.", leidos.Motivo);
        Assert.Null(leidos.FormularioId);
    }

    [Fact]
    public async Task ObtenerProspectosAsync_AnuncioInexistente_DevuelveMotivoClasificado()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.BadRequest, """{"error":{"message":"Unsupported get request.","code":100,"error_subcode":33}}"""));

        var leidos = await CrearCliente(servidor).ObtenerProspectosAsync("token", "120236", CancellationToken.None);

        Assert.Equal("El objeto no existe o el token no tiene acceso a él (código 100/33).", leidos.Motivo);
        Assert.Single(servidor.Solicitudes);
    }

    [Theory]
    [InlineData("""{"video_data":{"call_to_action":{"value":{"lead_gen_form_id":"901"}}}}""", "901")]
    [InlineData("""{"template_data":{"call_to_action":{"value":{"lead_gen_form_id":"902"}}}}""", "902")]
    [InlineData("""{"link_data":{"child_attachments":[{"link":"x"},{"call_to_action":{"value":{"lead_gen_form_id":"903"}}}]}}""", "903")]
    [InlineData("""{"link_data":{"call_to_action":{"value":{"link":"x"}}}}""", null)]
    [InlineData("""[]""", null)]
    public void BuscarFormularioId_VariantesDelClr_EncuentraElFormulario(string historia, string? esperado)
    {
        using var documento = JsonDocument.Parse(historia);

        Assert.Equal(esperado, ClienteMetaGraph.BuscarFormularioId(documento.RootElement));
    }

    [Fact]
    public async Task SolicitarAsync_SinConexion_DevuelveMotivoDeConexion()
    {
        var servidor = new ServidorSimulado(new HttpRequestException("sin red"));

        var respuesta = await CrearCliente(servidor).ObtenerEstatusAsync("token", "1", CancellationToken.None);

        Assert.Equal(RespuestaMeta.Rechazada("No se pudo conectar con Meta. Verifique la conexión a internet del servidor."), respuesta);
    }

    [Fact]
    public async Task SolicitarAsync_SolicitudCancelada_PropagaLaCancelacion()
    {
        using var cancelacion = new CancellationTokenSource();
        await cancelacion.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CrearCliente(new ServidorSimulado((HttpStatusCode.OK, "{}"))).ObtenerEstatusAsync("token", "1", cancelacion.Token));
    }

    private static ClienteMetaGraph CrearCliente(ServidorSimulado servidor) => new(new HttpClient(servidor), NullLogger<ClienteMetaGraph>.Instance);

    private sealed record SolicitudRecibida(HttpMethod Metodo, Uri Uri, string? Autorizacion, string? TipoContenido, string Cuerpo);

    /// <summary>Devuelve las respuestas en orden, una por solicitud.</summary>
    private sealed class ServidorSimulado : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Estado, string Cuerpo)> _respuestas = new();
        private readonly Exception? _excepcion;

        public ServidorSimulado(params (HttpStatusCode Estado, string Cuerpo)[] respuestas)
        {
            foreach (var respuesta in respuestas)
            {
                _respuestas.Enqueue(respuesta);
            }
        }

        public ServidorSimulado(Exception excepcion) => _excepcion = excepcion;

        public List<SolicitudRecibida> Solicitudes { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (_excepcion is not null)
            {
                throw _excepcion;
            }

            var cuerpo = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Solicitudes.Add(new SolicitudRecibida(request.Method, request.RequestUri!, request.Headers.Authorization?.ToString(), request.Content?.Headers.ContentType?.MediaType, cuerpo));

            var (estado, contenido) = _respuestas.Dequeue();
            return new HttpResponseMessage(estado) { Content = new StringContent(contenido, Encoding.UTF8, "application/json") };
        }
    }
}
