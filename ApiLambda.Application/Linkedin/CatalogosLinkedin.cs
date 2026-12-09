using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ApiLambda.Application.Abstracciones;

namespace ApiLambda.Application.Linkedin;

/// <summary>
/// Valores fijos, catálogos y validaciones compartidas del módulo LinkedIn, tomados de
/// <c>LinkedinAdsCoreService</c> y <c>LinkedinFn</c> del CLR.
/// </summary>
public static partial class CatalogosLinkedin
{
    // ── Valores fijos del flujo México (LinkedinAdsCoreService, región 6) ──

    public const string Moneda = "MXN";
    public const string LocaleCampana = "es_MX";

    /// <summary>
    /// <c>interfaceLocales</c> y el formulario solo admiten un locale por idioma: es_MX se envía como
    /// es_ES (<c>MapearLocaleTargeting</c> del CLR).
    /// </summary>
    public const string LocaleTargeting = "es_ES";

    /// <summary>URN de México en la geo de LinkedIn.</summary>
    public const string GeoMexico = "urn:li:geo:103323778";

    public const string Objetivo = "LEAD_GENERATION";
    public const string TipoCampana = "SPONSORED_UPDATES";
    public const string TipoCosto = "CPC";
    public const string BotonLlamadaAccion = "LEARN_MORE";
    public const string SeleccionCreative = "OPTIMIZED";
    public const string IntencionPolitica = "NOT_POLITICAL";

    /// <summary>Presupuesto diario mínimo de LinkedIn Ads en MXN; se puede cambiar por solicitud.</summary>
    public const decimal PresupuestoDiarioMinimoMx = 225m;

    /// <summary>Máximo de tarjetas de un carrusel.</summary>
    public const int MaximoImagenes = 10;

    /// <summary>Máximo de preguntas de un formulario de lead gen (predefinidas + personalizadas).</summary>
    public const int MaximoPreguntas = 12;

    /// <summary>Estados en los que LinkedIn ya no permite activar ni pausar.</summary>
    public static readonly IReadOnlySet<string> EstadosFinales =
        new HashSet<string>(StringComparer.Ordinal) { "COMPLETED", "CANCELED", "ARCHIVED", "PENDING_DELETION", "REMOVED" };

    // ── Identificadores ──

    /// <summary>
    /// Id. numérico de un valor que puede ser el número o el URN del tipo indicado
    /// (<c>urn:li:sponsoredAccount:123</c> → <c>123</c>); <see langword="null"/> si no es válido.
    /// </summary>
    /// <remarks>El Id. forma la ruta de la URL: por eso, a diferencia del CLR, solo se aceptan dígitos.</remarks>
    public static string? ExtraerId(string? valor, string tipoUrn)
    {
        var texto = valor?.Trim() ?? string.Empty;
        var prefijo = $"urn:li:{tipoUrn}:";
        if (texto.StartsWith(prefijo, StringComparison.Ordinal))
        {
            texto = texto[prefijo.Length..];
        }

        return texto.Length is > 0 and <= 19 && texto.All(char.IsAsciiDigit) ? texto : null;
    }

    /// <summary>Versión de la API: AAAAMM o AAAAMM.RR.</summary>
    public static bool EsVersionValida(string version) => Version().IsMatch(version);

    // ── Validaciones comunes ──

    /// <summary>Valida las credenciales OAuth y la versión; devuelve las credenciales sin espacios.</summary>
    internal static (CredencialesLinkedin Credenciales, string? Version) Credenciales(
        ErroresValidacionLinkedin errores, string? clientId, string? clientSecret, string? refreshToken, string? version)
    {
        var id = errores.Requerido("clientId", clientId, "No se indicó el Client ID de la aplicación de LinkedIn.");
        var secreto = errores.Requerido("clientSecret", clientSecret, "No se indicó el Client Secret de la aplicación de LinkedIn.");
        var refresh = errores.Requerido("refreshToken", refreshToken, "No se indicó el refresh token de LinkedIn.");

        var v = version?.Trim();
        if (string.IsNullOrEmpty(v))
        {
            v = null;
        }
        else if (!EsVersionValida(v))
        {
            errores.Agregar("version", $"La versión '{v}' no es válida. Use el formato AAAAMM de LinkedIn-Version, por ejemplo 202610.");
        }

        return (new CredencialesLinkedin(id, secreto, refresh), v);
    }

    /// <summary>Exige un Id. numérico o el URN del tipo indicado.</summary>
    internal static string Id(ErroresValidacionLinkedin errores, string campo, string? valor, string tipoUrn, string descripcion)
    {
        var texto = errores.Requerido(campo, valor, $"No se indicó el Id. de {descripcion}.");
        if (texto.Length == 0)
        {
            return string.Empty;
        }

        if (ExtraerId(texto, tipoUrn) is { } id)
        {
            return id;
        }

        errores.Agregar(campo, $"El Id. de {descripcion} '{texto}' no es válido; indique el número (o urn:li:{tipoUrn}:número).");
        return string.Empty;
    }

    // ── Preguntas predefinidas del formulario (TextoPredefinido / li_formulario_pregunta) ──

    /// <summary><c>predefinedField</c> admitidos por LinkedIn y su texto en español.</summary>
    public static readonly IReadOnlyDictionary<string, string> PreguntasPredefinidas = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["FIRST_NAME"] = "Nombre",
        ["LAST_NAME"] = "Apellido",
        ["EMAIL"] = "Correo electrónico",
        ["PHONE_NUMBER"] = "Número de teléfono",
        ["WORK_EMAIL"] = "Correo electrónico de trabajo",
        ["WORK_PHONE_NUMBER"] = "Teléfono de trabajo",
        ["JOB_TITLE"] = "Cargo",
        ["JOB_FUNCTION"] = "Función laboral",
        ["SENIORITY"] = "Nivel de responsabilidad",
        ["COMPANY_NAME"] = "Nombre de la empresa",
        ["COMPANY_SIZE"] = "Tamaño de la empresa",
        ["INDUSTRY"] = "Sector",
        ["CITY"] = "Ciudad",
        ["STATE"] = "Estado/Provincia",
        ["COUNTRY"] = "País",
        ["ZIP_CODE"] = "Código postal",
        ["DEGREE"] = "Titulación",
        ["FIELD_OF_STUDY"] = "Disciplina académica",
        ["SCHOOL"] = "Institución educativa",
        ["START_DATE"] = "Fecha de inicio",
        ["GRADUATION_DATE"] = "Fecha de graduación",
        ["GENDER"] = "Género",
        ["LINKEDIN_PROFILE_LINK"] = "Perfil de LinkedIn",
    };

    /// <summary>
    /// Nombre interno de la pregunta: SNAKE_CASE → camelCase; EMAIL conserva <c>emailAddress</c>
    /// (<c>NombrePredefinido</c> del CLR).
    /// </summary>
    public static string NombrePregunta(string campo)
    {
        if (campo == "EMAIL")
        {
            return "emailAddress";
        }

        var nombre = new StringBuilder();
        foreach (var parte in campo.Split('_', StringSplitOptions.RemoveEmptyEntries))
        {
            var minusculas = parte.ToLowerInvariant();
            nombre.Append(nombre.Length == 0 ? minusculas : char.ToUpperInvariant(minusculas[0]) + minusculas[1..]);
        }

        return nombre.ToString();
    }

    // ── Segmentación de audiencia (ParsearSegmentacion / ValidarGrupoOr del CLR) ──

    private const string PrefijoFaceta = "urn:li:adTargetingFacet:";

    // El backend agrega México y el idioma; si vinieran también en la audiencia habría dos grupos AND.
    private static readonly string[] FacetasFijas = [PrefijoFaceta + "locations", PrefijoFaceta + "interfaceLocales"];

    /// <summary>
    /// Valida el núcleo de segmentación
    /// <c>{"include":{"and":[{"or":{faceta:[urns]}}]},"exclude":{"or":{faceta:[urns]}}}</c> (ambas secciones
    /// opcionales). Devuelve el JSON compacto o <see langword="null"/> con el motivo en <paramref name="error"/>.
    /// </summary>
    public static string? ValidarSegmentacion(string segmentacionJson, out string? error)
    {
        JsonNode? raiz;
        try
        {
            raiz = JsonNode.Parse(segmentacionJson);
        }
        catch (JsonException ex)
        {
            error = $"no es un objeto JSON válido: {ex.Message}";
            return null;
        }

        if (raiz is not JsonObject objeto)
        {
            error = "no es un objeto JSON válido.";
            return null;
        }

        try
        {
            error = objeto.Select(p => p.Key).FirstOrDefault(k => k is not ("include" or "exclude")) is { } ajena
                ? $"propiedad '{ajena}' no admitida (solo include / exclude)."
                : null;

            if (error is null && objeto.TryGetPropertyValue("include", out var include))
            {
                error = include is JsonObject inc && inc["and"] is JsonArray grupos
                    ? grupos.Select(g => ValidarGrupoOr(g, "include.and")).FirstOrDefault(e => e is not null)
                    : "include debe tener la forma {\"and\":[{\"or\":{...}}]}.";
            }

            if (error is null && objeto.TryGetPropertyValue("exclude", out var exclude))
            {
                error = ValidarGrupoOr(exclude, "exclude");
            }
        }
        catch (InvalidOperationException ex)
        {
            // JsonObject lanza al enumerar propiedades duplicadas.
            error = $"no es un objeto JSON válido: {ex.Message}";
        }

        return error is null ? objeto.ToJsonString() : null;
    }

    private static string? ValidarGrupoOr(JsonNode? grupo, string ruta)
    {
        if (grupo is not JsonObject g || g["or"] is not JsonObject facetas || facetas.Count == 0)
        {
            return $"{ruta}: cada grupo debe tener la forma {{\"or\":{{\"{PrefijoFaceta}...\":[urns]}}}}.";
        }

        foreach (var (nombre, valor) in facetas)
        {
            if (!nombre.StartsWith(PrefijoFaceta, StringComparison.Ordinal))
            {
                return $"{ruta}: '{nombre}' no es una faceta de LinkedIn ({PrefijoFaceta}...).";
            }

            if (FacetasFijas.Contains(nombre, StringComparer.Ordinal))
            {
                return $"{ruta}: la faceta '{nombre}' la agrega el backend (México / idioma de la campaña); quítala de la segmentación.";
            }

            if (valor is not JsonArray urns || urns.Count == 0)
            {
                return $"{ruta}: la faceta '{nombre}' debe ser un arreglo no vacío de URNs.";
            }

            foreach (var urn in urns)
            {
                if (urn is not JsonValue v || !v.TryGetValue<string>(out var texto) || !texto.StartsWith("urn:", StringComparison.Ordinal))
                {
                    return $"{ruta}: valor '{urn?.ToJsonString()}' de la faceta '{nombre}' no es un URN.";
                }
            }
        }

        return null;
    }

    // ── Traducciones para el usuario (LinkedinFn, catálogos de GetCampaignStatus) ──

    public static readonly IReadOnlyDictionary<string, string> Estados = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["ACTIVE"] = "Activa",
        ["PAUSED"] = "Pausada",
        ["DRAFT"] = "Borrador",
        ["ARCHIVED"] = "Archivada",
        ["COMPLETED"] = "Finalizada",
        ["CANCELED"] = "Cancelada",
        ["PENDING_DELETION"] = "Pendiente de eliminación",
        ["REMOVED"] = "Eliminada",
    };

    public static readonly IReadOnlyDictionary<string, string> Objetivos = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["LEAD_GENERATION"] = "Generación de contactos (leads)",
        ["WEBSITE_VISIT"] = "Visitas al sitio web",
        ["WEBSITE_CONVERSION"] = "Conversiones en el sitio web",
        ["BRAND_AWARENESS"] = "Reconocimiento de marca",
        ["ENGAGEMENT"] = "Interacción",
        ["VIDEO_VIEW"] = "Reproducciones de video",
        ["JOB_APPLICANT"] = "Solicitudes de empleo",
        ["TALENT_LEAD"] = "Candidatos de talento",
        ["CREATIVE_ENGAGEMENT"] = "Interacción con el anuncio",
    };

    public static readonly IReadOnlyDictionary<string, string> TiposAnuncio = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["SPONSORED_UPDATES"] = "Contenido patrocinado",
        ["TEXT_AD"] = "Anuncio de texto",
        ["SPONSORED_INMAILS"] = "Mensaje patrocinado",
        ["DYNAMIC"] = "Anuncio dinámico",
    };

    public static readonly IReadOnlyDictionary<string, string> TiposCosto = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["CPC"] = "Costo por clic (CPC)",
        ["CPM"] = "Costo por mil impresiones (CPM)",
        ["CPV"] = "Costo por reproducción de video (CPV)",
        ["CPS"] = "Costo por envío (CPS)",
    };

    /// <summary><c>servingStatuses</c>: por qué la campaña se sirve o no.</summary>
    public static readonly IReadOnlyDictionary<string, string> Entrega = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["RUNNABLE"] = "Publicándose",
        ["STOPPED"] = "Detenida",
        ["BILLING_HOLD"] = "Falta método de pago o hay un problema de facturación",
        ["ACCOUNT_SERVING_HOLD"] = "La cuenta publicitaria tiene una retención (revisar facturación o estado de la cuenta)",
        ["ACCOUNT_TOTAL_BUDGET_HOLD"] = "Se alcanzó el presupuesto total de la cuenta",
        ["ACCOUNT_END_DATE_HOLD"] = "La cuenta publicitaria llegó a su fecha de fin",
        ["RESTRICTED_HOLD"] = "Cuenta restringida por LinkedIn",
        ["INTERNAL_HOLD"] = "Retención interna de LinkedIn",
        ["CAMPAIGN_GROUP_STATUS_HOLD"] = "El grupo de campañas no está activo",
        ["CAMPAIGN_GROUP_START_DATE_HOLD"] = "El grupo de campañas aún no inicia",
        ["CAMPAIGN_GROUP_END_DATE_HOLD"] = "El grupo de campañas ya llegó a su fecha de fin",
        ["CAMPAIGN_GROUP_TOTAL_BUDGET_HOLD"] = "Se alcanzó el presupuesto total del grupo de campañas",
        ["CAMPAIGN_START_DATE_HOLD"] = "La campaña aún no inicia (fecha de inicio futura)",
        ["CAMPAIGN_END_DATE_HOLD"] = "La campaña ya llegó a su fecha de fin",
        ["CAMPAIGN_TOTAL_BUDGET_HOLD"] = "Se alcanzó el presupuesto total de la campaña",
        ["CAMPAIGN_STOPPED"] = "La campaña está pausada o detenida",
        ["CAMPAIGN_AUDIENCE_COUNT_HOLD"] = "La audiencia es demasiado pequeña",
    };

    /// <summary>Traduce un código; si no está en el catálogo devuelve el código original.</summary>
    public static string Traducir(IReadOnlyDictionary<string, string> catalogo, string? codigo)
    {
        ArgumentNullException.ThrowIfNull(catalogo);
        return string.IsNullOrWhiteSpace(codigo) ? string.Empty : catalogo.TryGetValue(codigo, out var texto) ? texto : codigo;
    }

    /// <summary>Une los <c>servingStatuses</c> traducidos; si no hay, resume según el estado.</summary>
    public static string TraducirEntrega(string? estado, IEnumerable<string>? estadosEntrega)
    {
        var motivos = (estadosEntrega ?? [])
            .Select(s => Traducir(Entrega, s))
            .Where(t => t.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (motivos.Count > 0)
        {
            return string.Join("; ", motivos);
        }

        return estado == "ACTIVE" ? "Publicándose" : $"No se publica ({Traducir(Estados, estado)})";
    }

    [GeneratedRegex(@"^\d{6}(\.\d{2})?$")]
    private static partial Regex Version();
}
