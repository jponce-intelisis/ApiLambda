using System.Net;
using System.Text;
using System.Text.Json;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Infrastructure.Mailchimp;
using Microsoft.Extensions.Logging.Abstractions;

namespace ApiLambda.Tests.Unit.Mailchimp;

public sealed class ClienteMailchimpApiTests
{
    private static readonly CuentaMailchimp Cuenta = new("0123456789abcdef0123456789abcdef-us21", "us21");

    [Fact]
    public async Task ObtenerPrimeraAudienciaAsync_HayAudiencias_UsaElCentroDeDatosYAutenticacionBasic()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.OK, """{"lists":[{"id":"aud1"},{"id":"aud2"}]}"""));

        var respuesta = await CrearCliente(servidor).ObtenerPrimeraAudienciaAsync(Cuenta, CancellationToken.None);

        Assert.Equal(RespuestaMailchimp.Correcta("aud1"), respuesta);
        var solicitud = Assert.Single(servidor.Solicitudes);
        Assert.Equal((HttpMethod.Get, "https://us21.api.mailchimp.com/3.0/lists?count=1&fields=lists.id"), (solicitud.Metodo, solicitud.Uri.ToString()));
        Assert.Equal("Basic", solicitud.Esquema);
        Assert.Equal($"apilambda:{Cuenta.ApiKey}", Encoding.UTF8.GetString(Convert.FromBase64String(solicitud.Credencial!)));
        Assert.DoesNotContain(Cuenta.ApiKey, solicitud.Uri.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ObtenerPrimeraAudienciaAsync_SinAudiencias_LoInforma()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.OK, """{"lists":[]}"""));

        var respuesta = await CrearCliente(servidor).ObtenerPrimeraAudienciaAsync(Cuenta, CancellationToken.None);

        Assert.StartsWith("La cuenta de Mailchimp no tiene ninguna audiencia.", respuesta.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ObtenerPrimeraAudienciaAsync_ApiKeyInvalida_DevuelveMotivoClasificado()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.Unauthorized, """{"type":"https://mailchimp.com/developer/marketing/docs/errors/","title":"API Key Invalid","status":401,"detail":"Your API key may be invalid, or you've attempted to access the wrong datacenter.","instance":"x"}"""));

        var respuesta = await CrearCliente(servidor).ObtenerPrimeraAudienciaAsync(Cuenta, CancellationToken.None);

        Assert.StartsWith("La API key de Mailchimp no es válida", respuesta.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task RegistrarContactoAsync_Acepta_HacePutAlHashMd5ConStatusIfNew()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.OK, """{"id":"x","email_address":"ana@cliente.com"}"""));

        var registro = await CrearCliente(servidor).RegistrarContactoAsync(Cuenta, "aud1", new ContactoMailchimp("Ana@Cliente.com", "Ana", "López"), CancellationToken.None);

        Assert.Equal(RegistroContactoMailchimp.Registrado, registro);
        var solicitud = Assert.Single(servidor.Solicitudes);
        // MD5("ana@cliente.com") en minúsculas, como MailchimpCampaignService.MD5Hash.
        Assert.Equal((HttpMethod.Put, $"https://us21.api.mailchimp.com/3.0/lists/aud1/members/{ClienteMailchimpApi.HashSuscriptor("ana@cliente.com")}"), (solicitud.Metodo, solicitud.Uri.ToString()));
        Assert.Equal(
            """{"email_address":"Ana@Cliente.com","status_if_new":"subscribed","merge_fields":{"FNAME":"Ana","LNAME":"López"}}""",
            JsonDocument.Parse(solicitud.Cuerpo).RootElement.GetRawText().Replace("\\u00F3", "ó", StringComparison.Ordinal));
        Assert.Equal("application/json", solicitud.TipoContenido);
    }

    [Fact]
    public void HashSuscriptor_EsElMd5HexadecimalDeLaDireccionEnMinusculas()
    {
        // md5("test@example.com")
        Assert.Equal("55502f40dc8b7c769880b10874abc9d0", ClienteMailchimpApi.HashSuscriptor(" Test@Example.COM "));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, """{"title":"Member In Compliance State","status":400,"detail":"x"}""", EstadoRegistroContacto.Omitido)]
    [InlineData(HttpStatusCode.Unauthorized, """{"title":"API Key Invalid","status":401}""", EstadoRegistroContacto.Fallido)]
    [InlineData(HttpStatusCode.TooManyRequests, """{"title":"Too Many Requests","status":429}""", EstadoRegistroContacto.Fallido)]
    public async Task RegistrarContactoAsync_Rechazo_SoloEl400AfectaAlContacto(HttpStatusCode estado, string cuerpo, EstadoRegistroContacto esperado)
    {
        var servidor = new ServidorSimulado((estado, cuerpo));

        var registro = await CrearCliente(servidor).RegistrarContactoAsync(Cuenta, "aud1", new ContactoMailchimp("ana@cliente.com", "", ""), CancellationToken.None);

        Assert.Equal(esperado, registro.Estado);
        Assert.NotNull(registro.Motivo);
    }

    [Fact]
    public async Task CrearSegmentoAsync_Acepta_EnviaSegmentoEstaticoYDevuelveElIdNumerico()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.OK, """{"id":5001,"name":"SegmentoAuto_1","member_count":2}"""));

        var respuesta = await CrearCliente(servidor).CrearSegmentoAsync(Cuenta, "aud1", "SegmentoAuto_1", ["ana@cliente.com", "luis@cliente.com"], CancellationToken.None);

        Assert.Equal(RespuestaMailchimp.Correcta("5001"), respuesta);
        var solicitud = Assert.Single(servidor.Solicitudes);
        Assert.Equal((HttpMethod.Post, "https://us21.api.mailchimp.com/3.0/lists/aud1/segments"), (solicitud.Metodo, solicitud.Uri.ToString()));
        Assert.Equal("""{"name":"SegmentoAuto_1","static_segment":["ana@cliente.com","luis@cliente.com"]}""", solicitud.Cuerpo);
    }

    [Fact]
    public async Task CrearCampanaAsync_Acepta_EnviaLaCargaDelClr()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.OK, """{"id":"camp9","status":"save"}"""));

        var respuesta = await CrearCliente(servidor).CrearCampanaAsync(Cuenta, new CampanaMailchimp("aud1", 5001, "Asunto", "CRM", "avisos@empresa.com"), CancellationToken.None);

        Assert.Equal(RespuestaMailchimp.Correcta("camp9"), respuesta);
        var solicitud = Assert.Single(servidor.Solicitudes);
        Assert.Equal((HttpMethod.Post, "https://us21.api.mailchimp.com/3.0/campaigns"), (solicitud.Metodo, solicitud.Uri.ToString()));
        Assert.Equal(
            """{"type":"regular","recipients":{"list_id":"aud1","segment_opts":{"saved_segment_id":5001}},"settings":{"subject_line":"Asunto","from_name":"CRM","reply_to":"avisos@empresa.com"}}""",
            solicitud.Cuerpo);
    }

    [Fact]
    public async Task CrearCampanaAsync_RespuestaSinId_LoInforma()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.OK, "{}"));

        var respuesta = await CrearCliente(servidor).CrearCampanaAsync(Cuenta, new CampanaMailchimp("aud1", 1, "A", "B", "c@d.com"), CancellationToken.None);

        Assert.Equal(RespuestaMailchimp.Rechazada("Mailchimp no devolvió el Id. al crear campaña."), respuesta);
    }

    [Fact]
    public async Task AsignarContenidoAsync_Acepta_HacePutDelHtml()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.OK, """{"html":"<p>x</p>"}"""));

        var respuesta = await CrearCliente(servidor).AsignarContenidoAsync(Cuenta, "camp9", "<p>x</p>", CancellationToken.None);

        Assert.Equal(RespuestaMailchimp.Correcta("camp9"), respuesta);
        var solicitud = Assert.Single(servidor.Solicitudes);
        Assert.Equal((HttpMethod.Put, "https://us21.api.mailchimp.com/3.0/campaigns/camp9/content"), (solicitud.Metodo, solicitud.Uri.ToString()));
        Assert.Equal("<p>x</p>", JsonDocument.Parse(solicitud.Cuerpo).RootElement.GetProperty("html").GetString());
    }

    [Fact]
    public async Task EnviarCampanaAsync_Respuesta204SinCuerpo_EsCorrecta()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.NoContent, string.Empty));

        var respuesta = await CrearCliente(servidor).EnviarCampanaAsync(Cuenta, "camp9", CancellationToken.None);

        Assert.Equal(RespuestaMailchimp.Correcta("camp9"), respuesta);
        var solicitud = Assert.Single(servidor.Solicitudes);
        Assert.Equal((HttpMethod.Post, "https://us21.api.mailchimp.com/3.0/campaigns/camp9/actions/send"), (solicitud.Metodo, solicitud.Uri.ToString()));
    }

    [Fact]
    public async Task EnviarCampanaAsync_CampanaNoLista_DevuelveElDetalleDeMailchimp()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.BadRequest, """{"title":"Bad Request","status":400,"detail":"Your Campaign is not ready to send.","errors":[{"field":"reply_to","message":"Use a verified domain."}]}"""));

        var respuesta = await CrearCliente(servidor).EnviarCampanaAsync(Cuenta, "camp9", CancellationToken.None);

        Assert.Equal(RespuestaMailchimp.Rechazada("Your Campaign is not ready to send. reply_to: Use a verified domain. (Bad Request)"), respuesta);
    }

    [Fact]
    public async Task EnviarCampanaAsync_SinConexion_DevuelveMotivoClasificado()
    {
        var servidor = new ServidorSimulado(new HttpRequestException("No such host is known."));

        var respuesta = await CrearCliente(servidor).EnviarCampanaAsync(Cuenta, "camp9", CancellationToken.None);

        Assert.StartsWith("No se pudo conectar con Mailchimp.", respuesta.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EnviarCampanaAsync_SolicitudCancelada_PropagaLaCancelacion()
    {
        using var cancelacion = new CancellationTokenSource();
        await cancelacion.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CrearCliente(new ServidorSimulado()).EnviarCampanaAsync(Cuenta, "camp9", cancelacion.Token));
    }

    private static ClienteMailchimpApi CrearCliente(ServidorSimulado servidor) => new(new HttpClient(servidor), NullLogger<ClienteMailchimpApi>.Instance);

    private sealed record SolicitudRecibida(HttpMethod Metodo, Uri Uri, string? Esquema, string? Credencial, string? TipoContenido, string Cuerpo);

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
            Solicitudes.Add(new SolicitudRecibida(
                request.Method,
                request.RequestUri!,
                request.Headers.Authorization?.Scheme,
                request.Headers.Authorization?.Parameter,
                request.Content?.Headers.ContentType?.MediaType,
                cuerpo));

            var (estado, contenido) = _respuestas.Dequeue();
            return new HttpResponseMessage(estado) { Content = new StringContent(contenido, Encoding.UTF8, "application/json") };
        }
    }
}
