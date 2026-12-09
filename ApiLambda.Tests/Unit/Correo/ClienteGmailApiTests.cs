using System.Buffers.Text;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Correo;
using ApiLambda.Infrastructure.Correo;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace ApiLambda.Tests.Unit.Correo;

public sealed class ClienteGmailApiTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 10, 27, 15, 30, 0, TimeSpan.Zero);
    private static readonly CuentaServicioGmail Cuenta = new(CuentaServicioDePrueba.ClientEmail, CuentaServicioDePrueba.ClavePrivada);

    [Fact]
    public async Task ObtenerAccesoAsync_CuentaValida_CanjeaUnJwtFirmadoQueSuplantaAlUsuario()
    {
        var servidor = new ServidorSimulado(HttpStatusCode.OK, """{"access_token":"token-nuevo","expires_in":3599,"token_type":"Bearer"}""");

        var acceso = await CrearCliente(servidor).ObtenerAccesoAsync(Cuenta, "avisos@empresa.com", CancellationToken.None);

        Assert.Equal("token-nuevo", acceso.TokenAcceso);
        var solicitud = Assert.Single(servidor.Solicitudes);
        Assert.Equal(new Uri("https://oauth2.googleapis.com/token"), solicitud.Uri);

        var formulario = solicitud.Cuerpo.Split('&').Select(p => p.Split('=')).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1]));
        Assert.Equal("urn:ietf:params:oauth:grant-type:jwt-bearer", formulario["grant_type"]);

        var partes = formulario["assertion"].Split('.');
        Assert.Equal(3, partes.Length);
        using var publica = CuentaServicioDePrueba.ClavePublica;
        Assert.True(publica.VerifyData(Encoding.ASCII.GetBytes($"{partes[0]}.{partes[1]}"), Base64Url.DecodeFromChars(partes[2]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));

        using var cabecera = JsonDocument.Parse(Base64Url.DecodeFromChars(partes[0]));
        Assert.Equal("RS256", cabecera.RootElement.GetProperty("alg").GetString());

        using var reclamaciones = JsonDocument.Parse(Base64Url.DecodeFromChars(partes[1]));
        var r = reclamaciones.RootElement;
        Assert.Equal(CuentaServicioDePrueba.ClientEmail, r.GetProperty("iss").GetString());
        Assert.Equal("avisos@empresa.com", r.GetProperty("sub").GetString());
        Assert.Equal("https://www.googleapis.com/auth/gmail.send", r.GetProperty("scope").GetString());
        Assert.Equal("https://oauth2.googleapis.com/token", r.GetProperty("aud").GetString());
        Assert.Equal(Ahora.ToUnixTimeSeconds(), r.GetProperty("iat").GetInt64());
        Assert.Equal(Ahora.ToUnixTimeSeconds() + 3600, r.GetProperty("exp").GetInt64());
    }

    [Fact]
    public async Task ObtenerAccesoAsync_SinDelegacion_DevuelveMotivoClasificado()
    {
        var servidor = new ServidorSimulado(HttpStatusCode.Unauthorized, """{"error":"unauthorized_client","error_description":"Client is unauthorized to retrieve access tokens using this method, or client not authorized for any of the scopes requested."}""");

        var acceso = await CrearCliente(servidor).ObtenerAccesoAsync(Cuenta, "avisos@empresa.com", CancellationToken.None);

        Assert.Null(acceso.TokenAcceso);
        Assert.Contains("delegación de todo el dominio", acceso.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ObtenerAccesoAsync_SinConexion_DevuelveMotivoDeConexion()
    {
        var acceso = await CrearCliente(new ServidorSimulado(new HttpRequestException("sin red"))).ObtenerAccesoAsync(Cuenta, "avisos@empresa.com", CancellationToken.None);

        Assert.Equal("No se pudo conectar con Google. Verifique la conexión a internet del servidor.", acceso.Motivo);
    }

    [Fact]
    public async Task EnviarAsync_GmailAcepta_SubeElMensajeMimeAlBuzonDelUsuario()
    {
        var servidor = new ServidorSimulado(HttpStatusCode.OK, """{"id":"18f0a1b2c3","threadId":"18f0a1b2c3","labelIds":["SENT"]}""");
        var mensaje = new MensajeGmail(
            Usuario: "avisos@empresa.com",
            Remitente: "Avisos <avisos@empresa.com>",
            Para: ["uno@cliente.com"],
            Asunto: "Asunto",
            Cuerpo: "<p>Hola</p>",
            Adjuntos: [new AdjuntoCorreo("factura.pdf", "%PDF-1.7"u8.ToArray())]);

        var motivo = await CrearCliente(servidor).EnviarAsync("token-1", mensaje, CancellationToken.None);

        Assert.Null(motivo);
        var solicitud = Assert.Single(servidor.Solicitudes);
        Assert.Equal(new Uri("https://gmail.googleapis.com/upload/gmail/v1/users/avisos%40empresa.com/messages/send?uploadType=media"), solicitud.Uri);
        Assert.Equal("Bearer token-1", solicitud.Autorizacion);
        Assert.Equal("message/rfc822", solicitud.TipoContenido);
        Assert.StartsWith("From: Avisos <avisos@empresa.com>\r\nTo: uno@cliente.com\r\n", solicitud.Cuerpo, StringComparison.Ordinal);
        Assert.Contains("Content-Type: multipart/mixed; boundary=\"=_ApiLambda_", solicitud.Cuerpo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EnviarAsync_GmailRechaza_DevuelveElMotivoClasificado()
    {
        var servidor = new ServidorSimulado(HttpStatusCode.BadRequest, """{"error":{"code":400,"message":"Invalid To header","errors":[{"message":"Invalid To header","domain":"global","reason":"invalidArgument"}],"status":"INVALID_ARGUMENT"}}""");

        var motivo = await CrearCliente(servidor).EnviarAsync("token-1", MensajeSimple(), CancellationToken.None);

        Assert.Equal("Gmail rechazó una dirección de destino. Verifique que estén bien escritas.", motivo);
    }

    [Fact]
    public async Task EnviarAsync_SolicitudCancelada_PropagaLaCancelacion()
    {
        using var cancelacion = new CancellationTokenSource();
        await cancelacion.CancelAsync();
        var cliente = CrearCliente(new ServidorSimulado(HttpStatusCode.OK, "{}"));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cliente.EnviarAsync("token-1", MensajeSimple(), cancelacion.Token));
    }

    private static MensajeGmail MensajeSimple() => new("avisos@empresa.com", "avisos@empresa.com", ["destino@cliente.com"], "A", "B", []);

    private static ClienteGmailApi CrearCliente(ServidorSimulado servidor) =>
        new(new HttpClient(servidor), new FakeTimeProvider(Ahora), NullLogger<ClienteGmailApi>.Instance);

    private sealed record SolicitudRecibida(Uri? Uri, string? Autorizacion, string? TipoContenido, string Cuerpo);

    private sealed class ServidorSimulado : HttpMessageHandler
    {
        private readonly HttpStatusCode _estado;
        private readonly string _cuerpo = string.Empty;
        private readonly Exception? _excepcion;

        public ServidorSimulado(HttpStatusCode estado, string cuerpo) => (_estado, _cuerpo) = (estado, cuerpo);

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
            Solicitudes.Add(new SolicitudRecibida(request.RequestUri, request.Headers.Authorization?.ToString(), request.Content?.Headers.ContentType?.MediaType, cuerpo));

            return new HttpResponseMessage(_estado) { Content = new StringContent(_cuerpo, Encoding.UTF8, "application/json") };
        }
    }
}
