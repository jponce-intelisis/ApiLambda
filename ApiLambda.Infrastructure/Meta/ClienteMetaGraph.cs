using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ApiLambda.Application.Abstracciones;
using Microsoft.Extensions.Logging;

namespace ApiLambda.Infrastructure.Meta;

/// <summary>
/// Implementa <see cref="IClienteMeta"/> con la Graph API v23.0 de Meta, igual que
/// <c>MetaFacebookService</c> del CLR.
/// </summary>
/// <remarks>
/// Diferencia de seguridad con el CLR: el token va en la cabecera <c>Authorization</c> y no en la URL
/// (<c>?access_token=</c>), que quedaría en los logs de <c>HttpClient</c> y de los proxies.
/// <para>
/// Registrado con <c>AddResilientHttpClient</c>: los POST no se reintentan; las consultas GET sí.
/// </para>
/// </remarks>
public sealed partial class ClienteMetaGraph(HttpClient http, ILogger<ClienteMetaGraph> logger) : IClienteMeta
{
    public static readonly Uri BaseGraph = new("https://graph.facebook.com/v23.0/");

    /// <summary>Páginas de prospectos que se leen como máximo, como el CLR (50).</summary>
    public const int MaximoPaginasProspectos = 50;

    private const string CamposProspecto = "id,created_time,ad_id,form_id,field_data,platform";

    public Task<RespuestaMeta> CrearFormularioAsync(string tokenAcceso, FormularioMeta formulario, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(formulario);
        return CrearAsync(tokenAcceso, $"{formulario.PaginaId}/leadgen_forms", CargasMeta.Formulario(formulario), "crear formulario", cancellationToken);
    }

    public Task<RespuestaMeta> CrearCampanaAsync(string tokenAcceso, CampanaMeta campana, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(campana);
        return CrearAsync(tokenAcceso, $"act_{campana.CuentaPublicitariaId}/campaigns", CargasMeta.Campana(campana), "crear campaña", cancellationToken);
    }

    public Task<RespuestaMeta> CrearConjuntoAsync(string tokenAcceso, ConjuntoAnunciosMeta conjunto, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conjunto);
        return CrearAsync(tokenAcceso, $"act_{conjunto.CuentaPublicitariaId}/adsets", CargasMeta.Conjunto(conjunto), "crear conjunto de anuncios", cancellationToken);
    }

    public Task<RespuestaMeta> CrearCreativoAsync(string tokenAcceso, CreativoMeta creativo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(creativo);
        return CrearAsync(tokenAcceso, $"act_{creativo.CuentaPublicitariaId}/adcreatives", CargasMeta.Creativo(creativo), "crear creativo", cancellationToken);
    }

    public Task<RespuestaMeta> CrearAnuncioAsync(string tokenAcceso, AnuncioMeta anuncio, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(anuncio);
        return CrearAsync(tokenAcceso, $"act_{anuncio.CuentaPublicitariaId}/ads", CargasMeta.Anuncio(anuncio), "crear anuncio", cancellationToken);
    }

    public async Task<RespuestaMeta> SubirImagenAsync(string tokenAcceso, string cuentaPublicitariaId, string nombreArchivo, byte[] contenido, CancellationToken cancellationToken)
    {
        // Campo "filename" como en el CLR y en la documentación de adimages.
        var formulario = new MultipartFormDataContent { { new ByteArrayContent(contenido), "filename", nombreArchivo } };

        var (raiz, motivo) = await SolicitarAsync(HttpMethod.Post, $"act_{cuentaPublicitariaId}/adimages", formulario, tokenAcceso, "subir imagen", cancellationToken).ConfigureAwait(false);
        if (raiz is not { } r)
        {
            return RespuestaMeta.Rechazada(motivo!);
        }

        // {"images":{"imagen.jpg":{"hash":"...","url":"..."}}}: se toma la primera imagen.
        var hash = r.TryGetProperty("images", out var imagenes) && imagenes.ValueKind == JsonValueKind.Object
            ? imagenes.EnumerateObject().Select(i => Texto(i.Value, "hash")).FirstOrDefault(h => h is not null)
            : null;
        return Valor(hash, "subir imagen");
    }

    public async Task<RespuestaMeta> ObtenerEstatusAsync(string tokenAcceso, string objetoId, CancellationToken cancellationToken)
    {
        var (raiz, motivo) = await SolicitarAsync(HttpMethod.Get, $"{Uri.EscapeDataString(objetoId)}?fields=effective_status", null, tokenAcceso, "consultar estatus", cancellationToken).ConfigureAwait(false);
        return raiz is { } r ? Valor(Texto(r, "effective_status"), "consultar estatus") : RespuestaMeta.Rechazada(motivo!);
    }

    public async Task<RespuestaMeta> ActualizarEstatusAsync(string tokenAcceso, string objetoId, string estatus, CancellationToken cancellationToken)
    {
        var cuerpo = Json(new JsonObject { ["status"] = estatus });
        var (raiz, motivo) = await SolicitarAsync(HttpMethod.Post, Uri.EscapeDataString(objetoId), cuerpo, tokenAcceso, "actualizar estatus", cancellationToken).ConfigureAwait(false);
        if (raiz is not { } r)
        {
            return RespuestaMeta.Rechazada(motivo!);
        }

        return r.TryGetProperty("success", out var correcto) && correcto.ValueKind == JsonValueKind.True
            ? RespuestaMeta.Correcta(estatus)
            : RespuestaMeta.Rechazada("Meta no confirmó el cambio de estatus.");
    }

    public async Task<ProspectosLeidosMeta> ObtenerProspectosAsync(string tokenAcceso, string anuncioId, CancellationToken cancellationToken)
    {
        // 1) anuncio → creativo
        var (anuncio, motivo) = await SolicitarAsync(HttpMethod.Get, $"{Uri.EscapeDataString(anuncioId)}?fields=creative", null, tokenAcceso, "consultar anuncio", cancellationToken).ConfigureAwait(false);
        if (anuncio is not { } a)
        {
            return new ProspectosLeidosMeta(null, [], motivo);
        }

        if ((a.TryGetProperty("creative", out var c) ? Texto(c, "id") : null) is not { } creativoId)
        {
            return new ProspectosLeidosMeta(null, [], $"El anuncio {anuncioId} no tiene creativo; no se puede saber su formulario.");
        }

        // 2) creativo → lead_gen_form_id
        var (creativo, motivoCreativo) = await SolicitarAsync(HttpMethod.Get, $"{Uri.EscapeDataString(creativoId)}?fields=object_story_spec", null, tokenAcceso, "consultar creativo", cancellationToken).ConfigureAwait(false);
        if (creativo is not { } cr)
        {
            return new ProspectosLeidosMeta(null, [], motivoCreativo);
        }

        if ((cr.TryGetProperty("object_story_spec", out var historia) ? BuscarFormularioId(historia) : null) is not { } formularioId)
        {
            return new ProspectosLeidosMeta(null, [], $"El anuncio {anuncioId} no usa un formulario instantáneo; no tiene prospectos.");
        }

        // 3) prospectos del formulario, página por página
        var leads = new List<LeadMeta>();
        string? siguiente = null;
        for (var pagina = 0; pagina < MaximoPaginasProspectos; pagina++)
        {
            var ruta = $"{Uri.EscapeDataString(formularioId)}/leads?fields={Uri.EscapeDataString(CamposProspecto)}&limit=100"
                + (siguiente is null ? string.Empty : $"&after={Uri.EscapeDataString(siguiente)}");
            var (respuesta, motivoLeads) = await SolicitarAsync(HttpMethod.Get, ruta, null, tokenAcceso, "consultar prospectos", cancellationToken).ConfigureAwait(false);
            if (respuesta is not { } r)
            {
                return new ProspectosLeidosMeta(formularioId, [], motivoLeads);
            }

            if (r.TryGetProperty("data", out var datos) && datos.ValueKind == JsonValueKind.Array)
            {
                leads.AddRange(datos.EnumerateArray().Where(d => d.ValueKind == JsonValueKind.Object).Select(LeerLead));
            }

            // Meta devuelve el cursor "after" también en la última página; "next" solo si hay más.
            var paginacion = r.TryGetProperty("paging", out var p) ? p : default;
            siguiente = paginacion.ValueKind == JsonValueKind.Object && paginacion.TryGetProperty("next", out _)
                && paginacion.TryGetProperty("cursors", out var cursores)
                    ? Texto(cursores, "after")
                    : null;
            if (siguiente is null)
            {
                break;
            }

            if (pagina == MaximoPaginasProspectos - 1)
            {
                RegistrarProspectosTruncados(logger, formularioId, leads.Count);
            }
        }

        return new ProspectosLeidosMeta(formularioId, leads, null);
    }

    /// <summary>
    /// <c>lead_gen_form_id</c> en las variantes de <c>object_story_spec</c> que revisaba el CLR
    /// (<c>FindLeadGenFormId</c>): link_data, video_data, template_data y carruseles.
    /// </summary>
    public static string? BuscarFormularioId(JsonElement historia)
    {
        if (historia.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var tipo in (string[])["link_data", "video_data", "template_data"])
        {
            if (Ruta(historia, tipo, "call_to_action", "value", "lead_gen_form_id") is { } id)
            {
                return id;
            }
        }

        foreach (var tipo in (string[])["link_data", "template_data"])
        {
            if (historia.TryGetProperty(tipo, out var datos) && datos.ValueKind == JsonValueKind.Object
                && datos.TryGetProperty("child_attachments", out var tarjetas) && tarjetas.ValueKind == JsonValueKind.Array)
            {
                var id = tarjetas.EnumerateArray().Select(t => Ruta(t, "call_to_action", "value", "lead_gen_form_id")).FirstOrDefault(i => i is not null);
                if (id is not null)
                {
                    return id;
                }
            }
        }

        return null;
    }

    private static LeadMeta LeerLead(JsonElement lead)
    {
        var campos = new List<KeyValuePair<string, IReadOnlyList<string>>>();
        if (lead.TryGetProperty("field_data", out var datos) && datos.ValueKind == JsonValueKind.Array)
        {
            foreach (var campo in datos.EnumerateArray().Where(d => d.ValueKind == JsonValueKind.Object))
            {
                IReadOnlyList<string> valores = campo.TryGetProperty("values", out var v) && v.ValueKind == JsonValueKind.Array
                    ? [.. v.EnumerateArray().Select(x => x.ValueKind == JsonValueKind.String ? x.GetString()! : x.GetRawText())]
                    : [];
                campos.Add(new(Texto(campo, "name") ?? string.Empty, valores));
            }
        }

        return new LeadMeta(Texto(lead, "id") ?? string.Empty, Texto(lead, "ad_id"), Texto(lead, "created_time"), Texto(lead, "platform"), campos);
    }

    private async Task<RespuestaMeta> CrearAsync(string tokenAcceso, string ruta, JsonObject cuerpo, string operacion, CancellationToken cancellationToken)
    {
        var (raiz, motivo) = await SolicitarAsync(HttpMethod.Post, ruta, Json(cuerpo), tokenAcceso, operacion, cancellationToken).ConfigureAwait(false);
        return raiz is { } r ? Valor(Texto(r, "id"), operacion) : RespuestaMeta.Rechazada(motivo!);
    }

    /// <summary>
    /// Envía la solicitud y devuelve el JSON de una respuesta correcta o el motivo del rechazo.
    /// La cancelación de la solicitud entrante se propaga.
    /// </summary>
    private async Task<(JsonElement? Raiz, string? Motivo)> SolicitarAsync(
        HttpMethod metodo, string ruta, HttpContent? contenido, string tokenAcceso, string operacion, CancellationToken cancellationToken)
    {
        try
        {
            using var solicitud = new HttpRequestMessage(metodo, new Uri(BaseGraph, ruta)) { Content = contenido };
            solicitud.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenAcceso);

            using var respuesta = await http.SendAsync(solicitud, cancellationToken).ConfigureAwait(false);
            var cuerpo = await respuesta.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

            if (respuesta.IsSuccessStatusCode && LeerJson(cuerpo) is { } raiz)
            {
                return (raiz, null);
            }

            var motivo = respuesta.IsSuccessStatusCode
                ? "Meta respondió con un formato inesperado."
                : ClasificadorErroresMeta.Clasificar(respuesta.StatusCode, cuerpo);
            RegistrarRechazo(logger, operacion, (int)respuesta.StatusCode, cuerpo);
            return (null, motivo);
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            var motivo = ClasificadorErroresMeta.ClasificarExcepcion(ex);
            RegistrarFallo(logger, ex, operacion, motivo);
            return (null, motivo);
        }
    }

    private RespuestaMeta Valor(string? valor, string operacion)
    {
        if (valor is null)
        {
            return RespuestaMeta.Rechazada($"Meta no devolvió el resultado al {operacion}.");
        }

        RegistrarCorrecta(logger, operacion, valor);
        return RespuestaMeta.Correcta(valor);
    }

    // StringContent fija Content-Length; JsonContent enviaría el cuerpo por chunks.
    private static StringContent Json(JsonObject cuerpo) => new(cuerpo.ToJsonString(), Encoding.UTF8, "application/json");

    private static JsonElement? LeerJson(string cuerpo)
    {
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

    private static string? Ruta(JsonElement elemento, params string[] propiedades)
    {
        var actual = elemento;
        foreach (var propiedad in propiedades)
        {
            if (actual.ValueKind != JsonValueKind.Object || !actual.TryGetProperty(propiedad, out actual))
            {
                return null;
            }
        }

        return actual.ValueKind == JsonValueKind.String ? actual.GetString() : null;
    }

    private static string? Texto(JsonElement elemento, string propiedad) =>
        elemento.ValueKind == JsonValueKind.Object && elemento.TryGetProperty(propiedad, out var valor) && valor.ValueKind == JsonValueKind.String
            ? valor.GetString()
            : null;

    [LoggerMessage(Level = LogLevel.Information, Message = "Meta: {Operacion} correcto ({Valor})")]
    private static partial void RegistrarCorrecta(ILogger logger, string operacion, string valor);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Meta rechazó {Operacion} con HTTP {Estado}: {Respuesta}")]
    private static partial void RegistrarRechazo(ILogger logger, string operacion, int estado, string respuesta);

    [LoggerMessage(Level = LogLevel.Warning, Message = "No se pudo {Operacion} en Meta: {Motivo}")]
    private static partial void RegistrarFallo(ILogger logger, Exception excepcion, string operacion, string motivo);

    [LoggerMessage(Level = LogLevel.Warning, Message = "El formulario {FormularioId} tiene más prospectos de los que se leen; se devuelven los primeros {Total}")]
    private static partial void RegistrarProspectosTruncados(ILogger logger, string formularioId, int total);
}
