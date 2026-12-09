using System.Collections.Frozen;

namespace ApiLambda.Application.Meta;

/// <summary>
/// Tablas portadas de <c>MetaFacebookService</c> y reglas comunes de los Id. de Meta.
/// </summary>
public static class CatalogosMeta
{
    private static readonly char[] Separadores = [';', ','];

    // StatusDictionary del CLR.
    private static readonly FrozenDictionary<string, string> Estatus = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["ACTIVE"] = "Activa",
        ["PAUSED"] = "Pausada",
        ["ARCHIVED"] = "Archivada",
        ["PENDING_REVIEW"] = "Pendiente de revisión",
        ["DISAPPROVED"] = "Rechazada",
        ["PREAPPROVED"] = "Pre-aprobada",
        ["PENDING_BILLING_INFO"] = "Pendiente de información de facturación",
        ["CAMPAIGN_PAUSED"] = "Campaña pausada",
        ["ADSET_PAUSED"] = "Conjunto de anuncios pausado",
        ["IN_PROCESS"] = "En proceso",
        ["WITH_ISSUES"] = "Con problemas",
        ["DELETED"] = "Eliminada",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    // PlatformDictionary del CLR.
    private static readonly FrozenDictionary<string, string> PlataformasProspecto = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["fb"] = "Facebook",
        ["ig"] = "Instagram",
        ["wa"] = "Whatsapp",
        ["messenger"] = "Messenger",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    // QuestionDictionary del CLR.
    private static readonly FrozenDictionary<string, string> CamposProspecto = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["date_of_birth"] = "dob",
        ["phone_number"] = "phone",
        ["phone_number_otp"] = "phone_otp",
        ["zip_code"] = "zip",
        ["rfc"] = "id_mx_rfc",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Código de idioma → Id. de locale de Meta (tabla <c>langMap</c> del CLR, sin cambios).</summary>
    public static readonly FrozenDictionary<string, int> Idiomas = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
    {
        ["af_ZA"] = 36, ["ar_AR"] = 28, ["az_AZ"] = 53, ["be_BY"] = 54, ["bg_BG"] = 37, ["bs_BA"] = 55, ["ca_ES"] = 1,
        ["cs_CZ"] = 2, ["cy_GB"] = 3, ["da_DK"] = 4, ["de_DE"] = 1002, ["el_GR"] = 39, ["en_GB"] = 24, ["en_PI"] = 1001,
        ["en_UD"] = 1001, ["en_US"] = 6, ["eo_EO"] = 57, ["es_ES"] = 7, ["es_LA"] = 1002, ["es_MX"] = 1002, ["et_EE"] = 58,
        ["eu_ES"] = 59, ["fa_IR"] = 60, ["fb_LT"] = 1001, ["fi_FI"] = 8, ["fo_FO"] = 62, ["fr_CA"] = 44, ["fr_FR"] = 1003,
        ["fy_NL"] = 63, ["ga_IE"] = 64, ["gl_ES"] = 65, ["he_IL"] = 29, ["hr_HR"] = 38, ["hu_HU"] = 30, ["hy_AM"] = 68,
        ["is_IS"] = 69, ["it_IT"] = 10, ["ka_GE"] = 72, ["ku_TR"] = 76, ["la_VA"] = 78, ["lt_LT"] = 40, ["lv_LV"] = 78,
        ["mk_MK"] = 79, ["nb_NO"] = 13, ["nl_NL"] = 14, ["nn_NO"] = 84, ["pl_PL"] = 15, ["ps_AF"] = 85, ["pt_BR"] = 16,
        ["pt_PT"] = 31, ["ro_RO"] = 32, ["ru_RU"] = 17, ["sk_SK"] = 33, ["sl_SI"] = 34, ["sq_AL"] = 87, ["sr_RS"] = 42,
        ["sv_SE"] = 18, ["sw_KE"] = 88, ["tr_TR"] = 19, ["uk_UA"] = 52,
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Estatus que Meta admite al actualizar un anuncio, conjunto o campaña.</summary>
    public static readonly FrozenSet<string> EstatusActualizables = FrozenSet.ToFrozenSet(["ACTIVE", "PAUSED", "ARCHIVED", "DELETED"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Valores de <c>publisher_platforms</c>.</summary>
    public static readonly FrozenSet<string> Plataformas = FrozenSet.ToFrozenSet(["facebook", "instagram", "audience_network", "messenger"], StringComparer.OrdinalIgnoreCase);

    /// <summary>Estatus en español; un valor desconocido se devuelve igual (CLR: <c>TraducirEstado</c>).</summary>
    public static string TraducirEstatus(string estatus) =>
        Estatus.TryGetValue(estatus.Trim(), out var traduccion) ? traduccion : estatus;

    /// <summary>Plataforma de origen del prospecto (CLR: <c>TraducirPlataforma</c>).</summary>
    public static string TraducirPlataforma(string? plataforma) =>
        string.IsNullOrEmpty(plataforma) ? string.Empty
        : PlataformasProspecto.TryGetValue(plataforma.Trim(), out var traduccion) ? traduccion : plataforma;

    /// <summary>Nombre corto de algunos campos del formulario (CLR: <c>TraducirPregunta</c>).</summary>
    public static string TraducirCampo(string? campo) =>
        string.IsNullOrEmpty(campo) ? string.Empty
        : CamposProspecto.TryGetValue(campo.Trim(), out var traduccion) ? traduccion : campo;

    /// <summary>Separa los elementos de una lista que a su vez pueden traer valores separados por <c>;</c> o <c>,</c>.</summary>
    public static List<string> Valores(IReadOnlyList<string>? elementos) =>
    [
        .. (elementos ?? [])
            .Where(e => e is not null)
            .SelectMany(e => e.Split(Separadores, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase),
    ];

    /// <summary>Los Id. de Meta (páginas, cuentas, anuncios, intereses…) son numéricos.</summary>
    public static bool EsIdNumerico(string valor) => valor.Length is > 0 and <= 30 && valor.All(char.IsAsciiDigit);

    /// <summary>Quita el prefijo <c>act_</c>, que el CLR añadía siempre.</summary>
    public static string SinPrefijoCuenta(string cuenta) =>
        cuenta.StartsWith("act_", StringComparison.OrdinalIgnoreCase) ? cuenta[4..] : cuenta;
}
