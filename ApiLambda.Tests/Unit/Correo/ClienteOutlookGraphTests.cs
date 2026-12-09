using System.Net;
using System.Text;
using System.Text.Json;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Correo;
using ApiLambda.Infrastructure.Correo;
using Microsoft.Extensions.Logging.Abstractions;

namespace ApiLambda.Tests.Unit.Correo;

public sealed class ClienteOutlookGraphTests
{
    private static readonly CredencialesOutlook Credenciales = new("contoso.onmicrosoft.com", "cliente-1", "secreto&1");

    [Fact]
    public async Task ObtenerAccesoAsync_CredencialesValidas_PideElTokenClientCredentialsDelTenant()
    {
        var servidor = new ServidorSimulado(HttpStatusCode.OK, """{"token_type":"Bearer","expires_in":3599,"access_token":"token-nuevo"}""");

        var acceso = await CrearCliente(servidor).ObtenerAccesoAsync(Credenciales, CancellationToken.None);

        Assert.Equal("token-nuevo", acceso.TokenAcceso);
        Assert.Null(acceso.Motivo);
        var solicitud = Assert.Single(servidor.Solicitudes);
        Assert.Equal(new Uri("https://login.microsoftonline.com/contoso.onmicrosoft.com/oauth2/v2.0/token"), solicitud.Uri);
        Assert.Equal(
            "grant_type=client_credentials&client_id=cliente-1&client_secret=secreto%261&scope=https%3A%2F%2Fgraph.microsoft.com%2F.default",
            solicitud.Cuerpo);
    }

    [Fact]
    public async Task ObtenerAccesoAsync_SecretoInvalido_DevuelveMotivoConElCodigoAadsts()
    {
        var servidor = new ServidorSimulado(HttpStatusCode.Unauthorized, """{"error":"invalid_client","error_description":"AADSTS7000215: Invalid client secret provided."}""");

        var acceso = await CrearCliente(servidor).ObtenerAccesoAsync(Credenciales, CancellationToken.None);

        Assert.Null(acceso.TokenAcceso);
        Assert.Contains("client secret no es válido", acceso.Motivo, StringComparison.Ordinal);
        Assert.Contains("AADSTS7000215", acceso.Motivo, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ObtenerAccesoAsync_SinConexion_DevuelveMotivoDeConexion()
    {
        var acceso = await CrearCliente(new ServidorSimulado(new HttpRequestException("sin red"))).ObtenerAccesoAsync(Credenciales, CancellationToken.None);

        Assert.Equal("No se pudo conectar con Microsoft. Verifique la conexión a internet del servidor.", acceso.Motivo);
    }

    [Fact]
    public async Task EnviarAsync_GraphAcepta_EnviaUnMensajeDesdeElBuzonRemitente()
    {
        var servidor = new ServidorSimulado(HttpStatusCode.Accepted, string.Empty);
        var mensaje = new MensajeOutlook(
            Remitente: "avisos@empresa.com",
            Para: ["uno@cliente.com", "dos@cliente.com"],
            Asunto: "Asunto",
            Cuerpo: "<p>Hola</p>",
            Adjuntos: [new AdjuntoCorreo("factura.pdf", "%PDF-1.7"u8.ToArray()), new AdjuntoCorreo("Adjunto_2.bin", [1, 2])]);

        var motivo = await CrearCliente(servidor).EnviarAsync("token-1", mensaje, CancellationToken.None);

        Assert.Null(motivo);
        var solicitud = Assert.Single(servidor.Solicitudes);
        Assert.Equal(new Uri("https://graph.microsoft.com/v1.0/users/avisos%40empresa.com/sendMail"), solicitud.Uri);
        Assert.Equal("Bearer token-1", solicitud.Autorizacion);
        Assert.NotNull(solicitud.Longitud);

        using var json = JsonDocument.Parse(solicitud.Cuerpo);
        Assert.False(json.RootElement.GetProperty("saveToSentItems").GetBoolean());
        var correo = json.RootElement.GetProperty("message");
        Assert.Equal("Asunto", correo.GetProperty("subject").GetString());
        Assert.Equal("html", correo.GetProperty("body").GetProperty("contentType").GetString());
        Assert.Equal(
            ["uno@cliente.com", "dos@cliente.com"],
            correo.GetProperty("toRecipients").EnumerateArray().Select(d => d.GetProperty("emailAddress").GetProperty("address").GetString()));

        var adjuntos = correo.GetProperty("attachments");
        Assert.Equal("#microsoft.graph.fileAttachment", adjuntos[0].GetProperty("@odata.type").GetString());
        Assert.Equal("factura.pdf", adjuntos[0].GetProperty("name").GetString());
        Assert.Equal("application/pdf", adjuntos[0].GetProperty("contentType").GetString());
        Assert.Equal(Convert.ToBase64String("%PDF-1.7"u8), adjuntos[0].GetProperty("contentBytes").GetString());
        Assert.Equal("application/octet-stream", adjuntos[1].GetProperty("contentType").GetString());
    }

    [Fact]
    public void CrearCuerpo_SinAdjuntos_EnviaListaVaciaComoElClr()
    {
        var cuerpo = ClienteOutlookGraph.CrearCuerpo(new MensajeOutlook("avisos@empresa.com", ["destino@cliente.com"], "A", "B", []));

        Assert.Empty(cuerpo["message"]!["attachments"]!.AsArray());
    }

    [Fact]
    public async Task EnviarAsync_GraphRechaza_DevuelveElMotivoClasificado()
    {
        var servidor = new ServidorSimulado(HttpStatusCode.NotFound, """{"error":{"code":"ErrorInvalidUser","message":"The requested user 'x' is invalid."}}""");

        var motivo = await CrearCliente(servidor).EnviarAsync("token-1", new MensajeOutlook("avisos@empresa.com", ["destino@cliente.com"], "A", "B", []), CancellationToken.None);

        Assert.Equal("No existe un buzón 'avisos@empresa.com' en el tenant. Verifique la dirección del remitente.", motivo);
    }

    [Fact]
    public async Task EnviarAsync_SolicitudCancelada_PropagaLaCancelacion()
    {
        using var cancelacion = new CancellationTokenSource();
        await cancelacion.CancelAsync();
        var cliente = CrearCliente(new ServidorSimulado(HttpStatusCode.Accepted, string.Empty));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            cliente.EnviarAsync("token-1", new MensajeOutlook("avisos@empresa.com", ["destino@cliente.com"], "A", "B", []), cancelacion.Token));
    }

    private static ClienteOutlookGraph CrearCliente(ServidorSimulado servidor) =>
        new(new HttpClient(servidor), NullLogger<ClienteOutlookGraph>.Instance);

    private sealed record SolicitudRecibida(Uri? Uri, string? Autorizacion, long? Longitud, string Cuerpo);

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
            Solicitudes.Add(new SolicitudRecibida(request.RequestUri, request.Headers.Authorization?.ToString(), request.Content?.Headers.ContentLength, cuerpo));

            return new HttpResponseMessage(_estado) { Content = new StringContent(_cuerpo, Encoding.UTF8, "application/json") };
        }
    }
}
