using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ApiLambda.Application.Abstracciones;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace ApiLambda.Infrastructure.Linkedin;

/// <summary>
/// Implementa <see cref="IClienteLinkedin"/> con la API REST versionada de LinkedIn Marketing, como
/// <c>LinkedinServiceBase</c> y <c>LinkedinAdsCoreService</c> del CLR, sin las bibliotecas propias de JSON
/// y HTTP que el CLR necesitaba en SQL Server.
/// </summary>
/// <remarks>
/// Registrado con <c>AddResilientHttpClient</c>: los POST y PUT no se reintentan (el CLR reintentaba
/// también las creaciones ante un 429 o un 5xx y podía duplicar grupos o campañas); los GET sí, con
/// respeto de <c>Retry-After</c>. Ni las credenciales ni el access token se registran en los logs.
/// </remarks>
public sealed partial class ClienteLinkedinApi(HttpClient http, IConfiguration configuracion, ILogger<ClienteLinkedinApi> logger) : IClienteLinkedin
{
    public static readonly Uri BaseApi = new("https://api.linkedin.com/rest/");

    public static readonly Uri UrlToken = new("https://www.linkedin.com/oauth/v2/accessToken");

    /// <summary>
    /// Versión que se usa si el llamante no envía una ni existe <c>LinkedIn:Version</c>. El CLR usaba 202509;
    /// LinkedIn mantiene cada versión alrededor de un año.
    /// </summary>
    public const string VersionPredeterminada = "202610";

    /// <summary>Páginas de creatives que se leen como máximo.</summary>
    public const int MaximoPaginasCreatives = 50;

    private const string ProtocoloRestli = "2.0.0";

    public async Task<RespuestaLinkedin<SesionLinkedin>> IniciarSesionAsync(CredencialesLinkedin credenciales, string? version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(credenciales);

        var versionApi = string.IsNullOrWhiteSpace(version)
            ? configuracion["LinkedIn:Version"] is { Length: > 0 } configurada ? configurada.Trim() : VersionPredeterminada
            : version.Trim();

        try
        {
            using var formulario = new FormUrlEncodedContent(
            [
                new("grant_type", "refresh_token"),
                new("refresh_token", credenciales.RefreshToken),
                new("client_id", credenciales.ClientId),
                new("client_secret", credenciales.ClientSecret),
            ]);
            using var respuesta = await http.PostAsync(UrlToken, formulario, cancellationToken).ConfigureAwait(false);
            var cuerpo = await respuesta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (!respuesta.IsSuccessStatusCode)
            {
                RegistrarRechazo(logger, "iniciar sesión", (int)respuesta.StatusCode, cuerpo);
                return RespuestaLinkedin.Rechazada<SesionLinkedin>(ClasificadorErroresLinkedin.ClasificarInicioSesion(respuesta.StatusCode, cuerpo), (int)respuesta.StatusCode);
            }

            // El cuerpo correcto contiene el token: no se registra.
            return LeerJson(cuerpo) is { } raiz && Texto(raiz, "access_token") is { Length: > 0 } token
                ? RespuestaLinkedin.Correcta<SesionLinkedin>(new SesionLinkedin(token, versionApi))
                : RespuestaLinkedin.Rechazada<SesionLinkedin>("La respuesta de LinkedIn no contiene el access token.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            var motivo = ClasificadorErroresLinkedin.ClasificarExcepcion(ex);
            RegistrarFallo(logger, ex, "iniciar sesión", motivo);
            return RespuestaLinkedin.Rechazada<SesionLinkedin>(motivo);
        }
    }

    public async Task<RespuestaLinkedin<string>> SubirImagenAsync(SesionLinkedin sesion, string organizationUrn, byte[] contenido, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(contenido);

        var inicio = await EnviarAsync(HttpMethod.Post, "images?action=initializeUpload", Json(CargasLinkedin.InicializarImagen(organizationUrn)), sesion, null, "preparar la subida de la imagen", cancellationToken).ConfigureAwait(false);
        if (inicio.Motivo is { } motivo)
        {
            return RespuestaLinkedin.Rechazada<string>(motivo, inicio.Estado);
        }

        var valor = inicio.Raiz is { } r && r.TryGetProperty("value", out var v) ? v : default;
        var urlSubida = Texto(valor, "uploadUrl");
        var imageUrn = Texto(valor, "image");
        if (urlSubida is null || imageUrn is null)
        {
            return RespuestaLinkedin.Rechazada<string>("LinkedIn no devolvió la URL de subida de la imagen.");
        }

        // El access token se envía a la URL firmada: solo si es de LinkedIn y por HTTPS.
        if (!Uri.TryCreate(urlSubida, UriKind.Absolute, out var destino) || destino.Scheme != Uri.UriSchemeHttps
            || !(destino.Host.Equals("linkedin.com", StringComparison.OrdinalIgnoreCase) || destino.Host.EndsWith(".linkedin.com", StringComparison.OrdinalIgnoreCase)))
        {
            return RespuestaLinkedin.Rechazada<string>("LinkedIn devolvió una URL de subida de la imagen que no es de linkedin.com; no se envió la imagen.");
        }

        var binario = new ByteArrayContent(contenido);
        binario.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        var subida = await EnviarAsync(HttpMethod.Put, destino, binario, sesion, null, "subir la imagen", cancellationToken).ConfigureAwait(false);
        return subida.Motivo is { } motivoSubida
            ? RespuestaLinkedin.Rechazada<string>(motivoSubida, subida.Estado)
            : Correcta(imageUrn, "subir la imagen");
    }

    public async Task<RespuestaLinkedin<string>> ObtenerEstadoImagenAsync(SesionLinkedin sesion, string imageUrn, CancellationToken cancellationToken)
    {
        var llamada = await EnviarAsync(HttpMethod.Get, $"images/{Uri.EscapeDataString(imageUrn)}", null, sesion, null, "consultar la imagen", cancellationToken).ConfigureAwait(false);
        return llamada.Motivo is { } motivo
            ? RespuestaLinkedin.Rechazada<string>(motivo, llamada.Estado)
            : Texto(llamada.Raiz!.Value, "status") is { } estado
                ? RespuestaLinkedin.Correcta<string>(estado)
                : RespuestaLinkedin.Rechazada<string>("LinkedIn no devolvió el estado de la imagen.");
    }

    public Task<RespuestaLinkedin<string>> CrearFormularioAsync(SesionLinkedin sesion, FormularioLinkedin formulario, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(formulario);
        return CrearAsync(sesion, "leadForms", CargasLinkedin.Formulario(formulario), "urn:li:adForm:", "crear el formulario de lead gen", cancellationToken);
    }

    public Task<RespuestaLinkedin<string>> CrearGrupoCampanasAsync(SesionLinkedin sesion, GrupoCampanasLinkedin grupo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(grupo);
        return CrearAsync(sesion, $"adAccounts/{grupo.CuentaId}/adCampaignGroups", CargasLinkedin.GrupoCampanas(grupo), "urn:li:sponsoredCampaignGroup:", "crear el grupo de campañas", cancellationToken);
    }

    public Task<RespuestaLinkedin<string>> CrearCampanaAsync(SesionLinkedin sesion, CampanaLinkedin campana, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(campana);
        return CrearAsync(sesion, $"adAccounts/{campana.CuentaId}/adCampaigns", CargasLinkedin.Campana(campana), "urn:li:sponsoredCampaign:", "crear la campaña", cancellationToken);
    }

    public Task<RespuestaLinkedin<string>> CrearPostAsync(SesionLinkedin sesion, PostLinkedin post, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(post);

        // x-restli-id ya es el URN (urn:li:share:... o urn:li:ugcPost:...).
        return CrearAsync(sesion, "posts", CargasLinkedin.Post(post), null, "crear el post patrocinado", cancellationToken);
    }

    public Task<RespuestaLinkedin<string>> CrearCreativeAsync(SesionLinkedin sesion, CreativeLinkedin creative, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(creative);
        return CrearAsync(sesion, $"adAccounts/{creative.CuentaId}/creatives", CargasLinkedin.Creative(creative), "urn:li:sponsoredCreative:", "crear el creative", cancellationToken);
    }

    public async Task<RespuestaLinkedin<CampanaLeidaLinkedin>> ObtenerCampanaAsync(SesionLinkedin sesion, string cuentaId, string campanaId, CancellationToken cancellationToken)
    {
        var llamada = await EnviarAsync(HttpMethod.Get, $"adAccounts/{cuentaId}/adCampaigns/{campanaId}", null, sesion, null, "consultar la campaña", cancellationToken).ConfigureAwait(false);
        return llamada.Motivo is { } motivo
            ? RespuestaLinkedin.Rechazada<CampanaLeidaLinkedin>(motivo, llamada.Estado)
            : RespuestaLinkedin.Correcta<CampanaLeidaLinkedin>(LeerCampana(llamada.Raiz!.Value));
    }

    public async Task<RespuestaLinkedin<string>> ObtenerEstadoGrupoAsync(SesionLinkedin sesion, string cuentaId, string grupoId, CancellationToken cancellationToken)
    {
        var llamada = await EnviarAsync(HttpMethod.Get, $"adAccounts/{cuentaId}/adCampaignGroups/{grupoId}", null, sesion, null, "consultar el grupo de campañas", cancellationToken).ConfigureAwait(false);
        return llamada.Motivo is { } motivo
            ? RespuestaLinkedin.Rechazada<string>(motivo, llamada.Estado)
            : RespuestaLinkedin.Correcta<string>(Texto(llamada.Raiz!.Value, "status") ?? string.Empty);
    }

    public async Task<RespuestaLinkedin<IReadOnlyList<CreativeLeidoLinkedin>>> ListarCreativesAsync(SesionLinkedin sesion, string cuentaId, string campaignUrn, CancellationToken cancellationToken)
    {
        var creatives = new List<CreativeLeidoLinkedin>();
        var rutaBase = $"adAccounts/{cuentaId}/creatives?q=criteria&campaigns=List({Uri.EscapeDataString(campaignUrn)})";
        string? pagina = null;
        for (var i = 0; i < MaximoPaginasCreatives; i++)
        {
            var ruta = pagina is null ? rutaBase : $"{rutaBase}&pageToken={Uri.EscapeDataString(pagina)}";
            var llamada = await EnviarAsync(HttpMethod.Get, ruta, null, sesion, null, "consultar los creatives", cancellationToken).ConfigureAwait(false);
            if (llamada.Motivo is { } motivo)
            {
                return RespuestaLinkedin.Rechazada<IReadOnlyList<CreativeLeidoLinkedin>>(motivo, llamada.Estado);
            }

            var raiz = llamada.Raiz!.Value;
            if (raiz.TryGetProperty("elements", out var elementos) && elementos.ValueKind == JsonValueKind.Array)
            {
                foreach (var e in elementos.EnumerateArray())
                {
                    if (TextoONumero(e, "id") is { } urn)
                    {
                        var revision = e.TryGetProperty("review", out var r) ? Texto(r, "status") : null;
                        creatives.Add(new CreativeLeidoLinkedin(urn, Texto(e, "intendedStatus"), revision));
                    }
                }
            }

            pagina = raiz.TryGetProperty("metadata", out var metadatos) ? Texto(metadatos, "nextPageToken") : null;
            if (pagina is null)
            {
                break;
            }
        }

        return RespuestaLinkedin.Correcta<IReadOnlyList<CreativeLeidoLinkedin>>(creatives);
    }

    public Task<RespuestaLinkedin<string>> CambiarEstadoCampanaAsync(SesionLinkedin sesion, string cuentaId, string campanaId, string estado, CancellationToken cancellationToken) =>
        ParcharAsync(sesion, $"adAccounts/{cuentaId}/adCampaigns/{campanaId}", "status", estado, "cambiar el estado de la campaña", cancellationToken);

    public Task<RespuestaLinkedin<string>> CambiarEstadoGrupoAsync(SesionLinkedin sesion, string cuentaId, string grupoId, string estado, CancellationToken cancellationToken) =>
        ParcharAsync(sesion, $"adAccounts/{cuentaId}/adCampaignGroups/{grupoId}", "status", estado, "cambiar el estado del grupo de campañas", cancellationToken);

    public Task<RespuestaLinkedin<string>> CambiarEstadoCreativeAsync(SesionLinkedin sesion, string cuentaId, string creativeUrn, string estado, CancellationToken cancellationToken) =>
        ParcharAsync(sesion, $"adAccounts/{cuentaId}/creatives/{Uri.EscapeDataString(creativeUrn)}", "intendedStatus", estado, "cambiar el estado del creative", cancellationToken);

    /// <summary>
    /// Campaña de <c>GET .../adCampaigns/{id}</c>: <c>id</c> numérico, <c>runSchedule</c> en milisegundos
    /// Unix y montos como texto (<c>{"amount":"161.29","currencyCode":"MXN"}</c>).
    /// </summary>
    public static CampanaLeidaLinkedin LeerCampana(JsonElement campana)
    {
        var calendario = campana.TryGetProperty("runSchedule", out var c) ? c : default;
        var diario = campana.TryGetProperty("dailyBudget", out var d) ? d : default;
        var total = campana.TryGetProperty("totalBudget", out var t) ? t : default;
        var entrega = campana.TryGetProperty("servingStatuses", out var s) && s.ValueKind == JsonValueKind.Array
            ? s.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String).Select(x => x.GetString()!).ToList()
            : [];

        return new CampanaLeidaLinkedin(
            Id: TextoONumero(campana, "id") ?? string.Empty,
            Nombre: Texto(campana, "name"),
            Estado: Texto(campana, "status"),
            Tipo: Texto(campana, "type"),
            TipoCosto: Texto(campana, "costType"),
            Objetivo: Texto(campana, "objectiveType"),
            GrupoUrn: Texto(campana, "campaignGroup"),
            PresupuestoDiario: Monto(diario),
            PresupuestoTotal: Monto(total),
            Moneda: Texto(diario, "currencyCode") ?? Texto(total, "currencyCode"),
            InicioUtc: Fecha(calendario, "start"),
            FinUtc: Fecha(calendario, "end"),
            EstadosEntrega: entrega);
    }

    private async Task<RespuestaLinkedin<string>> CrearAsync(SesionLinkedin sesion, string ruta, JsonObject cuerpo, string? prefijoUrn, string operacion, CancellationToken cancellationToken)
    {
        var llamada = await EnviarAsync(HttpMethod.Post, ruta, Json(cuerpo), sesion, null, operacion, cancellationToken).ConfigureAwait(false);
        if (llamada.Motivo is { } motivo)
        {
            return RespuestaLinkedin.Rechazada<string>(motivo, llamada.Estado);
        }

        // LinkedIn puede devolver el Id. numérico o el URN, y a veces codificado (urn%3Ali%3A...).
        if (llamada.IdRecurso is not { Length: > 0 } id)
        {
            return RespuestaLinkedin.Rechazada<string>($"LinkedIn no devolvió el identificador al {operacion}.");
        }

        id = Uri.UnescapeDataString(id);
        return Correcta(prefijoUrn is null || id.StartsWith("urn:", StringComparison.Ordinal) ? id : prefijoUrn + id, operacion);
    }

    private async Task<RespuestaLinkedin<string>> ParcharAsync(SesionLinkedin sesion, string ruta, string campo, string valor, string operacion, CancellationToken cancellationToken)
    {
        var llamada = await EnviarAsync(HttpMethod.Post, ruta, Json(CargasLinkedin.Parche(campo, valor)), sesion, "PARTIAL_UPDATE", operacion, cancellationToken).ConfigureAwait(false);
        return llamada.Motivo is { } motivo
            ? RespuestaLinkedin.Rechazada<string>(motivo, llamada.Estado)
            : Correcta(valor, operacion);
    }

    private RespuestaLinkedin<string> Correcta(string valor, string operacion)
    {
        RegistrarCorrecta(logger, operacion, valor);
        return RespuestaLinkedin.Correcta<string>(valor);
    }

    private sealed record Llamada(JsonElement? Raiz, string? IdRecurso, string? Motivo, int? Estado);

    private Task<Llamada> EnviarAsync(HttpMethod metodo, string ruta, HttpContent? contenido, SesionLinkedin sesion, string? metodoRestli, string operacion, CancellationToken cancellationToken) =>
        EnviarAsync(metodo, new Uri(BaseApi, ruta), contenido, sesion, metodoRestli, operacion, cancellationToken);

    /// <summary>
    /// Envía la solicitud con las cabeceras versionadas y devuelve el JSON (si lo hay) y la cabecera
    /// <c>x-restli-id</c>, o el motivo del rechazo. La cancelación de la solicitud entrante se propaga.
    /// </summary>
    private async Task<Llamada> EnviarAsync(HttpMethod metodo, Uri uri, HttpContent? contenido, SesionLinkedin sesion, string? metodoRestli, string operacion, CancellationToken cancellationToken)
    {
        try
        {
            using var solicitud = new HttpRequestMessage(metodo, uri) { Content = contenido };
            solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", sesion.TokenAcceso);
            solicitud.Headers.TryAddWithoutValidation("LinkedIn-Version", sesion.Version);
            solicitud.Headers.TryAddWithoutValidation("X-Restli-Protocol-Version", ProtocoloRestli);
            if (metodoRestli is not null)
            {
                solicitud.Headers.TryAddWithoutValidation("X-RestLi-Method", metodoRestli);
            }

            using var respuesta = await http.SendAsync(solicitud, cancellationToken).ConfigureAwait(false);
            var cuerpo = await respuesta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (!respuesta.IsSuccessStatusCode)
            {
                RegistrarRechazo(logger, operacion, (int)respuesta.StatusCode, cuerpo);
                return new Llamada(null, null, ClasificadorErroresLinkedin.Clasificar(respuesta.StatusCode, cuerpo), (int)respuesta.StatusCode);
            }

            var id = respuesta.Headers.TryGetValues("x-restli-id", out var ids) || respuesta.Headers.TryGetValues("x-linkedin-id", out ids)
                ? ids.FirstOrDefault()
                : null;

            // Las creaciones y los PARTIAL_UPDATE responden sin cuerpo; las consultas, con un objeto JSON.
            var raiz = LeerJson(cuerpo);
            if (metodo == HttpMethod.Get && raiz is null)
            {
                return new Llamada(null, null, "LinkedIn respondió con un formato inesperado.", (int)respuesta.StatusCode);
            }

            return new Llamada(raiz ?? ObjetoVacio(), id, null, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            var motivo = ClasificadorErroresLinkedin.ClasificarExcepcion(ex);
            RegistrarFallo(logger, ex, operacion, motivo);
            return new Llamada(null, null, motivo, null);
        }
    }

    private static JsonElement ObjetoVacio()
    {
        using var documento = JsonDocument.Parse("{}");
        return documento.RootElement.Clone();
    }

    // StringContent fija Content-Length; JsonContent enviaría el cuerpo por chunks.
    private static StringContent Json(JsonObject cuerpo) => new(cuerpo.ToJsonString(), Encoding.UTF8, "application/json");

    private static JsonElement? LeerJson(string cuerpo)
    {
        if (string.IsNullOrWhiteSpace(cuerpo))
        {
            return null;
        }

        try
        {
            using var documento = JsonDocument.Parse(cuerpo);
            return documento.RootElement.ValueKind == JsonValueKind.Object ? documento.RootElement.Clone() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static decimal? Monto(JsonElement monto) =>
        decimal.TryParse(Texto(monto, "amount"), NumberStyles.Number, CultureInfo.InvariantCulture, out var valor) ? valor : null;

    private static DateTime? Fecha(JsonElement elemento, string propiedad) =>
        elemento.ValueKind == JsonValueKind.Object && elemento.TryGetProperty(propiedad, out var valor)
        && valor.ValueKind == JsonValueKind.Number && valor.TryGetInt64(out var milisegundos) && milisegundos > 0
            ? DateTimeOffset.FromUnixTimeMilliseconds(milisegundos).UtcDateTime
            : null;

    private static string? Texto(JsonElement elemento, string propiedad) =>
        elemento.ValueKind == JsonValueKind.Object && elemento.TryGetProperty(propiedad, out var valor) && valor.ValueKind == JsonValueKind.String
            ? valor.GetString()
            : null;

    private static string? TextoONumero(JsonElement elemento, string propiedad) =>
        elemento.ValueKind == JsonValueKind.Object && elemento.TryGetProperty(propiedad, out var valor)
            ? valor.ValueKind switch
            {
                JsonValueKind.String => valor.GetString(),
                JsonValueKind.Number => valor.GetRawText(),
                _ => null,
            }
            : null;

    [LoggerMessage(Level = LogLevel.Information, Message = "LinkedIn: {Operacion} correcto ({Valor})")]
    private static partial void RegistrarCorrecta(ILogger logger, string operacion, string valor);

    [LoggerMessage(Level = LogLevel.Warning, Message = "LinkedIn rechazó {Operacion} con HTTP {Estado}: {Respuesta}")]
    private static partial void RegistrarRechazo(ILogger logger, string operacion, int estado, string respuesta);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo {Operacion} en LinkedIn: {Motivo}")]
    private static partial void RegistrarFallo(ILogger logger, Exception excepcion, string operacion, string motivo);
}
