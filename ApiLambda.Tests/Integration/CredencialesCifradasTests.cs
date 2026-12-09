using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Infrastructure.Seguridad;
using ApiLambda.Tests.Unit.Seguridad;
using ApiLambda.Tests.Unit.Twilio;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ApiLambda.Tests.Integration;

/// <summary>
/// Middleware de credenciales cifradas (ADR-022) con un cliente HTTP que envía el cuerpo tal cual, como lo
/// construyen las funciones PostgreSQL.
/// </summary>
public sealed class CredencialesCifradasTests(WebApplicationFactory<Program> factory)
    : IClassFixture<WebApplicationFactory<Program>>
{
    private static readonly Uri RutaSms = new("/api/twilio/sms/enviar", UriKind.Relative);
    private static readonly Uri RutaOutlook = new("/api/correo/outlook/enviar", UriKind.Relative);
    private static readonly Uri RutaMailchimp = new("/api/mailchimp/campanas/enviar", UriKind.Relative);

    [Fact]
    public async Task PostSms_CredencialesCifradasPorPostgreSql_LlegaAlClienteConLasCredencialesOriginales()
    {
        var twilio = new ClienteTwilioFalso();
        using var http = CrearCliente(twilio);
        var vector = VectoresPostgreSql.Todos.Valido("twilio");

        // Cuerpo como lo arma crmtwilioenviarsms: sin accountSid ni authToken en claro.
        using var respuesta = await http.PostAsJsonAsync(RutaSms, new
        {
            credentials = vector.GetProperty("cifrado").GetString(),
            fromNumber = "+14155238886",
            to = "+5215512345678",
            message = "Su cita es mañana \"10:00\"\nGracias 😀",
        });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var (credenciales, mensaje) = Assert.Single(twilio.Enviados);
        using var original = JsonDocument.Parse(vector.GetProperty("credenciales").GetString()!);
        Assert.Equal(original.RootElement.GetProperty("accountSid").GetString(), credenciales.AccountSid);
        Assert.Equal(original.RootElement.GetProperty("authToken").GetString(), credenciales.AuthToken);
        // Los datos que no son credenciales llegan sin cambios.
        Assert.Equal("Su cita es mañana \"10:00\"\nGracias 😀", mensaje.Texto);
        Assert.Equal("+5215512345678", mensaje.Para);
    }

    [Fact]
    public async Task PostOutlook_ConAdjuntos_ConservaDatosYAdjuntosBinarios()
    {
        var outlook = new ClienteOutlookFalso();
        using var http = CrearCliente(outlook);
        var binario = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();

        using var respuesta = await PostJsonAsync(http, RutaOutlook, new
        {
            credentials = CredencialesDePrueba.Cifrar("""{"clientId": "00000000-0000-0000-0000-000000000001", "tenantId": "contoso.onmicrosoft.com", "clientSecret": "s3cr3t~\"ñ"}"""),
            remitente = "avisos@empresa.com",
            para = new List<string> { "uno@cliente.com" },
            asunto = "Prueba con acentos: ñ á",
            cuerpo = "<p>Hola</p>",
            adjuntos = new[] { new { nombre = "datos.bin", contenido = Convert.ToBase64String(binario) } },
        });

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        var (credenciales, mensaje) = Assert.Single(outlook.Enviados);
        Assert.Equal("contoso.onmicrosoft.com", credenciales.TenantId);
        Assert.Equal("s3cr3t~\"ñ", credenciales.ClientSecret);
        Assert.Equal("Prueba con acentos: ñ á", mensaje.Asunto);
        Assert.Equal(binario, Assert.Single(mensaje.Adjuntos).Contenido);
    }

    [Fact]
    public async Task PostSms_CredencialesEnTextoPlano_Responde400SinLlamarATwilio()
    {
        var twilio = new ClienteTwilioFalso();
        using var http = CrearCliente(twilio);

        using var respuesta = await http.PostAsJsonAsync(RutaSms, new
        {
            accountSid = TwilioHandlersTests.AccountSid,
            authToken = TwilioHandlersTests.AuthToken,
            fromNumber = "+14155238886",
            to = "+5215512345678",
            message = "Hola",
        });

        var errores = await LeerErroresAsync(respuesta);
        Assert.Equal(
            "Las credenciales (accountSid, authToken) deben enviarse cifradas en el campo credentials, no en texto plano.",
            Assert.Single(errores["credentials"]));
        Assert.Empty(twilio.Enviados);
    }

    [Fact]
    public async Task PostSms_CredencialesCifradasYUnCampoEnClaro_Responde400()
    {
        var twilio = new ClienteTwilioFalso();
        using var http = CrearCliente(twilio);

        using var respuesta = await http.PostAsJsonAsync(RutaSms, new
        {
            credentials = CredencialesDePrueba.Cifrar($$"""{"accountSid":"{{TwilioHandlersTests.AccountSid}}"}"""),
            authToken = "en-claro",
            fromNumber = "+14155238886",
            to = "+5215512345678",
            message = "Hola",
        });

        Assert.Contains("authToken", Assert.Single((await LeerErroresAsync(respuesta))["credentials"]), StringComparison.Ordinal);
        Assert.Empty(twilio.Enviados);
    }

    [Fact]
    public async Task PostSms_SinCredentials_Responde400()
    {
        var twilio = new ClienteTwilioFalso();
        using var http = CrearCliente(twilio);

        using var respuesta = await http.PostAsJsonAsync(RutaSms, new { fromNumber = "+14155238886", to = "+5215512345678", message = "Hola" });

        Assert.Equal(CredencialesCifradasMiddlewareMensajes.Faltan, Assert.Single((await LeerErroresAsync(respuesta))["credentials"]));
        Assert.Empty(twilio.Enviados);
    }

    public static TheoryData<string, string> CredencialesInvalidas()
    {
        var vectores = VectoresPostgreSql.Todos;
        var alterado = Convert.FromBase64String(vectores.Valido("twilio").GetProperty("cifrado").GetString()!);
        alterado[^5] ^= 0x01;

        return new TheoryData<string, string>
        {
            { "clave incorrecta", vectores.Invalido("otraClave") },
            { "AES-128", vectores.Invalido("aes128") },
            { "sin MDC", vectores.Invalido("sinMdc") },
            { "mensaje alterado", Convert.ToBase64String(alterado) },
            { "Base64 inválido", "ww0ECQMC*no-base64*" },
            { "Base64 sin cifrar", Convert.ToBase64String("""{"accountSid":"AC1","authToken":"x"}"""u8) },
        };
    }

    [Theory]
    [MemberData(nameof(CredencialesInvalidas))]
    public async Task PostSms_CredencialesQueNoSeDescifran_Responde400GenericoSinLlamarATwilio(string caso, string credenciales)
    {
        var twilio = new ClienteTwilioFalso();
        var registros = new RegistrosCapturados();
        using var http = CrearCliente(twilio, registros);

        using var respuesta = await http.PostAsJsonAsync(RutaSms, new { credentials = credenciales, fromNumber = "+14155238886", to = "+5215512345678", message = "Hola" });

        Assert.True(respuesta.StatusCode == HttpStatusCode.BadRequest, caso);
        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        using var json = JsonDocument.Parse(cuerpo);
        Assert.Equal(CredencialesCifradasMiddlewareMensajes.NoValidas, json.RootElement.GetProperty("errors").GetProperty("credentials")[0].GetString());
        // Sin detalles criptográficos en la respuesta pública; el motivo queda en el log.
        Assert.DoesNotContain("MDC", cuerpo, StringComparison.Ordinal);
        Assert.Contains(registros.Mensajes, m => m.StartsWith("Se rechazaron las credenciales de /api/twilio/sms/enviar", StringComparison.Ordinal));
        Assert.Empty(twilio.Enviados);
    }

    [Theory]
    [InlineData("""{"accountSid":"AC0123456789abcdef0123456789abcdef","authToken":"t","fromNumber":"+1"}""")]
    [InlineData("""["accountSid"]""")]
    [InlineData("""esto no es JSON""")]
    public async Task PostSms_ContenidoDescifradoNoEsperado_Responde400(string contenido)
    {
        var twilio = new ClienteTwilioFalso();
        using var http = CrearCliente(twilio);

        using var respuesta = await http.PostAsJsonAsync(RutaSms, new { credentials = CredencialesDePrueba.Cifrar(contenido), fromNumber = "+14155238886", to = "+5215512345678", message = "Hola" });

        Assert.Equal(CredencialesCifradasMiddlewareMensajes.Contenido, Assert.Single((await LeerErroresAsync(respuesta))["credentials"]));
        Assert.Empty(twilio.Enviados);
    }

    [Fact]
    public async Task PostSms_ContenidoNoJsonCifradoPorPostgreSql_Responde400()
    {
        using var http = CrearCliente(new ClienteTwilioFalso());

        using var respuesta = await http.PostAsJsonAsync(RutaSms, new { credentials = VectoresPostgreSql.Todos.Invalido("noJson"), to = "+5215512345678" });

        Assert.Equal(CredencialesCifradasMiddlewareMensajes.Contenido, Assert.Single((await LeerErroresAsync(respuesta))["credentials"]));
    }

    [Theory]
    [InlineData("""{"credentials":1,"to":"+52"}""")]
    [InlineData("""{"credentials":"a","CREDENTIALS":"b"}""")]
    public async Task PostSms_CredentialsNoEsTextoORepetido_Responde400(string cuerpo)
    {
        using var http = CrearCliente(new ClienteTwilioFalso());

        using var respuesta = await http.PostAsync(RutaSms, new StringContent(cuerpo, Encoding.UTF8, "application/json"));

        Assert.Equal(CredencialesCifradasMiddlewareMensajes.NoValidas, Assert.Single((await LeerErroresAsync(respuesta))["credentials"]));
    }

    [Theory]
    [InlineData("{no es json")]
    [InlineData("[1,2]")]
    public async Task PostSms_CuerpoQueNoEsObjetoJson_ConservaLaRespuestaDelBinding(string cuerpo)
    {
        // En Development el binding lanza la excepción (ThrowOnBadRequest) y responde 500; en Production, 400.
        using var http = CrearCliente(new ClienteTwilioFalso(), entorno: "Production");

        using var respuesta = await http.PostAsync(RutaSms, new StringContent(cuerpo, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.DoesNotContain("credentials", await respuesta.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostMailchimp_ErroresDeValidacionDeLaApi_SeConservanTrasDescifrar()
    {
        var mailchimp = new ClienteMailchimpSinUso();
        using var http = CrearCliente(mailchimp);

        // apiKey sin centro de datos: la validación de la API lo informa como antes del cifrado.
        using var respuesta = await http.PostAsJsonAsync(RutaMailchimp, new
        {
            subject = "Asunto",
            fromName = "Empresa",
            replyTo = "avisos@empresa.com",
            email = "uno@cliente.com",
            name = "Uno",
            html = "<p>Hola</p>",
            credentials = CredencialesDePrueba.Cifrar("""{"apiKey":"sin-centro-de-datos"}"""),
        });

        Assert.True((await LeerErroresAsync(respuesta)).ContainsKey("apiKey"));
    }

    [Fact]
    public async Task Logs_NoContienenCredencialesNiClave()
    {
        var registros = new RegistrosCapturados();
        using var http = CrearCliente(new ClienteTwilioFalso { MotivoRechazo = "Rechazado." }, registros);
        const string token = "token-que-no-debe-aparecer-en-logs";

        using var correcta = await http.PostAsJsonAsync(RutaSms, new
        {
            credentials = CredencialesDePrueba.Cifrar($$"""{"accountSid":"{{TwilioHandlersTests.AccountSid}}","authToken":"{{token}}"}"""),
            fromNumber = "+14155238886",
            to = "+5215512345678",
            message = "Hola",
        });
        using var enClaro = await http.PostAsJsonAsync(RutaSms, new { accountSid = TwilioHandlersTests.AccountSid, authToken = token, to = "+52" });
        using var incorrecta = await http.PostAsJsonAsync(RutaSms, new { credentials = CredencialesDePrueba.Cifrar($$"""{"authToken":"{{token}}"}""", clave: "otra-clave-0123456789-0123456789-abc") });

        Assert.Equal(HttpStatusCode.BadGateway, correcta.StatusCode);
        foreach (var respuesta in new[] { correcta, enClaro, incorrecta })
        {
            Assert.DoesNotContain(token, await respuesta.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        Assert.NotEmpty(registros.Mensajes);
        Assert.DoesNotContain(registros.Mensajes, m => m.Contains(token, StringComparison.Ordinal) || m.Contains(CredencialesDePrueba.Clave, StringComparison.Ordinal));
    }

    private HttpClient CrearCliente(object cliente, RegistrosCapturados? registros = null, string? entorno = null) =>
        factory.WithWebHostBuilder(host =>
            {
                if (entorno is not null)
                {
                    host.UseEnvironment(entorno);
                }

                host.ConfigureTestServices(services =>
                {
                    switch (cliente)
                    {
                        case IClienteTwilio twilio:
                            services.AddSingleton(twilio);
                            break;
                        case IClienteOutlook outlook:
                            services.AddSingleton(outlook);
                            break;
                        case IClienteMailchimp mailchimp:
                            services.AddSingleton(mailchimp);
                            break;
                    }
                });

                if (registros is not null)
                {
                    host.ConfigureLogging(logging => logging.AddProvider(registros));
                }
            })
            .CreateClient();

    // PostAsJsonAsync usa Transfer-Encoding chunked; aquí se prueba también con Content-Length.
    private static Task<HttpResponseMessage> PostJsonAsync(HttpClient http, Uri ruta, object cuerpo) =>
        http.PostAsync(ruta, new StringContent(JsonSerializer.Serialize(cuerpo), Encoding.UTF8, "application/json"));

    private static async Task<Dictionary<string, string[]>> LeerErroresAsync(HttpResponseMessage respuesta)
    {
        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("errors").Deserialize<Dictionary<string, string[]>>()!;
    }

    private static class CredencialesCifradasMiddlewareMensajes
    {
        public const string Faltan = "Falta el campo credentials con las credenciales cifradas (fn_encrypt_credentials).";
        public const string NoValidas = "Las credenciales cifradas no son válidas o no se pudieron descifrar con la clave configurada.";
        public const string Contenido = "Las credenciales descifradas no tienen el formato esperado.";
    }

    private sealed class ClienteOutlookFalso : IClienteOutlook
    {
        public ConcurrentBag<(CredencialesOutlook Credenciales, MensajeOutlook Mensaje)> Enviados { get; } = [];

        private CredencialesOutlook? ultimas;

        public Task<AccesoOutlook> ObtenerAccesoAsync(CredencialesOutlook credenciales, CancellationToken cancellationToken)
        {
            ultimas = credenciales;
            return Task.FromResult(new AccesoOutlook("token-de-prueba", null));
        }

        public Task<string?> EnviarAsync(string tokenAcceso, MensajeOutlook mensaje, CancellationToken cancellationToken)
        {
            Enviados.Add((ultimas!, mensaje));
            return Task.FromResult<string?>(null);
        }
    }

    /// <summary>La validación falla antes de contactar a Mailchimp.</summary>
    private sealed class ClienteMailchimpSinUso : IClienteMailchimp
    {
        public Task<RespuestaMailchimp> ObtenerPrimeraAudienciaAsync(CuentaMailchimp cuenta, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RegistroContactoMailchimp> RegistrarContactoAsync(CuentaMailchimp cuenta, string audienciaId, ContactoMailchimp contacto, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RespuestaMailchimp> CrearSegmentoAsync(CuentaMailchimp cuenta, string audienciaId, string nombre, IReadOnlyList<string> correos, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RespuestaMailchimp> CrearCampanaAsync(CuentaMailchimp cuenta, CampanaMailchimp campana, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RespuestaMailchimp> AsignarContenidoAsync(CuentaMailchimp cuenta, string campanaId, string html, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<RespuestaMailchimp> EnviarCampanaAsync(CuentaMailchimp cuenta, string campanaId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    /// <summary>Captura todos los mensajes de log (ya formateados) de la API.</summary>
    private sealed class RegistrosCapturados : ILoggerProvider
    {
        public ConcurrentQueue<string> Mensajes { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Registrador(Mensajes);

        public void Dispose()
        {
        }

        private sealed class Registrador(ConcurrentQueue<string> mensajes) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                mensajes.Enqueue(formatter(state, exception) + exception);
        }
    }
}
