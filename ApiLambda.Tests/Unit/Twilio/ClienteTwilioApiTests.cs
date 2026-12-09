using System.Net;
using System.Text;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Twilio;
using ApiLambda.Infrastructure.Twilio;
using Microsoft.Extensions.Logging.Abstractions;

namespace ApiLambda.Tests.Unit.Twilio;

public sealed class ClienteTwilioApiTests
{
    private static readonly CredencialesTwilio Credenciales = new(TwilioHandlersTests.AccountSid, TwilioHandlersTests.AuthToken);

    [Fact]
    public async Task EnviarMensajeAsync_TwilioAcepta_EnviaFormularioConBasicYDevuelveElMensaje()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.Created, """{"sid":"SM42","status":"queued","to":"whatsapp:+5215512345678","from":"whatsapp:+14155238886","body":"Hola","date_created":"Tue, 10 Nov 2026 18:00:00 +0000"}"""));
        var mensaje = new MensajeTwilio("whatsapp:+14155238886", "whatsapp:+5215512345678", "Hola ñ & más", [new Uri("https://x.mx/a.pdf?t=1"), new Uri("https://x.mx/b.png")]);

        var respuesta = await CrearCliente(servidor).EnviarMensajeAsync(Credenciales, mensaje, CancellationToken.None);

        Assert.Equal(RespuestaTwilio.Aceptado(new MensajeTwilioResponse("SM42", "queued", "whatsapp:+5215512345678", "whatsapp:+14155238886", "Tue, 10 Nov 2026 18:00:00 +0000")), respuesta);
        var solicitud = Assert.Single(servidor.Solicitudes);
        Assert.Equal((HttpMethod.Post, $"https://api.twilio.com/2010-04-01/Accounts/{TwilioHandlersTests.AccountSid}/Messages.json"), (solicitud.Metodo, solicitud.Uri.ToString()));
        Assert.Equal("Basic", solicitud.Esquema);
        Assert.Equal($"{TwilioHandlersTests.AccountSid}:{TwilioHandlersTests.AuthToken}", Encoding.UTF8.GetString(Convert.FromBase64String(solicitud.Credencial!)));
        Assert.Equal("application/x-www-form-urlencoded", solicitud.TipoContenido);
        Assert.Equal(
            "From=whatsapp%3A%2B14155238886&To=whatsapp%3A%2B5215512345678&Body=Hola+%C3%B1+%26+m%C3%A1s&MediaUrl=https%3A%2F%2Fx.mx%2Fa.pdf%3Ft%3D1&MediaUrl=https%3A%2F%2Fx.mx%2Fb.png",
            solicitud.Cuerpo);
    }

    [Fact]
    public void Parametros_Plantilla_IncluyeContentSidYContentVariablesSinBody()
    {
        var mensaje = new MensajeTwilio("whatsapp:+1", "whatsapp:+2", null, [], TwilioHandlersTests.ContentSid, """{"1":"Ana"}""");

        Assert.Equal(
            [
                new("From", "whatsapp:+1"),
                new("To", "whatsapp:+2"),
                new("ContentSid", TwilioHandlersTests.ContentSid),
                new KeyValuePair<string, string>("ContentVariables", """{"1":"Ana"}"""),
            ],
            ClienteTwilioApi.Parametros(mensaje));
    }

    [Fact]
    public async Task EnviarMensajeAsync_CredencialesInvalidas_DevuelveMotivoClasificado()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.Unauthorized, """{"code":20003,"message":"Authenticate","more_info":"https://www.twilio.com/docs/errors/20003","status":401}"""));

        var respuesta = await CrearCliente(servidor).EnviarMensajeAsync(Credenciales, new MensajeTwilio("+1", "+2", "x", []), CancellationToken.None);

        Assert.Equal(RespuestaTwilio.Rechazado("Las credenciales de Twilio no son válidas: revise el Account SID y el Auth Token."), respuesta);
    }

    [Fact]
    public async Task EnviarMensajeAsync_RespuestaSinSid_LoInforma()
    {
        var servidor = new ServidorSimulado((HttpStatusCode.Created, "{}"));

        var respuesta = await CrearCliente(servidor).EnviarMensajeAsync(Credenciales, new MensajeTwilio("+1", "+2", "x", []), CancellationToken.None);

        Assert.Equal(RespuestaTwilio.Rechazado("Twilio respondió con un formato inesperado."), respuesta);
    }

    [Fact]
    public async Task EnviarMensajeAsync_SinConexion_DevuelveMotivoClasificado()
    {
        var respuesta = await CrearCliente(new ServidorSimulado(new HttpRequestException("sin red"))).EnviarMensajeAsync(Credenciales, new MensajeTwilio("+1", "+2", "x", []), CancellationToken.None);

        Assert.StartsWith("No se pudo conectar con Twilio.", respuesta.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EnviarMensajeAsync_SolicitudCancelada_PropagaLaCancelacion()
    {
        using var cancelacion = new CancellationTokenSource();
        await cancelacion.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            CrearCliente(new ServidorSimulado()).EnviarMensajeAsync(Credenciales, new MensajeTwilio("+1", "+2", "x", []), cancelacion.Token));
    }

    private static ClienteTwilioApi CrearCliente(ServidorSimulado servidor) => new(new HttpClient(servidor), NullLogger<ClienteTwilioApi>.Instance);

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
