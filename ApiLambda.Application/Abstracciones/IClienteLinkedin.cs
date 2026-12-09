namespace ApiLambda.Application.Abstracciones;

/// <summary>
/// Acceso a la API REST versionada de LinkedIn Marketing (<c>https://api.linkedin.com/rest</c>). La
/// implementación vive en Infrastructure para que Application no dependa de HTTP.
/// </summary>
/// <remarks>
/// Cada operación devuelve <see cref="RespuestaLinkedin{T}"/>: el valor que devolvió LinkedIn (URN,
/// estado, campaña…) o el motivo del rechazo redactado para el usuario final, con el código HTTP para
/// los casos que el caso de uso trata aparte (404, 400 al pausar un creative en revisión).
/// </remarks>
public interface IClienteLinkedin
{
    /// <summary>
    /// <c>POST https://www.linkedin.com/oauth/v2/accessToken</c> con <c>grant_type=refresh_token</c>.
    /// </summary>
    /// <param name="version">Versión pedida por el llamante; vacía para usar la configurada.</param>
    Task<RespuestaLinkedin<SesionLinkedin>> IniciarSesionAsync(CredencialesLinkedin credenciales, string? version, CancellationToken cancellationToken);

    /// <summary><c>POST /images?action=initializeUpload</c> y <c>PUT</c> del archivo; el valor es el <c>urn:li:image</c>.</summary>
    Task<RespuestaLinkedin<string>> SubirImagenAsync(SesionLinkedin sesion, string organizationUrn, byte[] contenido, CancellationToken cancellationToken);

    /// <summary><c>GET /images/{urn}</c>; el valor es el estado (<c>PROCESSING</c>, <c>AVAILABLE</c>…).</summary>
    Task<RespuestaLinkedin<string>> ObtenerEstadoImagenAsync(SesionLinkedin sesion, string imageUrn, CancellationToken cancellationToken);

    /// <summary><c>POST /leadForms</c>; el valor es el <c>urn:li:adForm</c>.</summary>
    Task<RespuestaLinkedin<string>> CrearFormularioAsync(SesionLinkedin sesion, FormularioLinkedin formulario, CancellationToken cancellationToken);

    /// <summary><c>POST /adAccounts/{id}/adCampaignGroups</c>; el valor es el <c>urn:li:sponsoredCampaignGroup</c>.</summary>
    Task<RespuestaLinkedin<string>> CrearGrupoCampanasAsync(SesionLinkedin sesion, GrupoCampanasLinkedin grupo, CancellationToken cancellationToken);

    /// <summary><c>POST /adAccounts/{id}/adCampaigns</c>; el valor es el <c>urn:li:sponsoredCampaign</c>.</summary>
    Task<RespuestaLinkedin<string>> CrearCampanaAsync(SesionLinkedin sesion, CampanaLinkedin campana, CancellationToken cancellationToken);

    /// <summary><c>POST /posts</c> (Direct Sponsored Content); el valor es el <c>urn:li:share</c> o <c>urn:li:ugcPost</c>.</summary>
    Task<RespuestaLinkedin<string>> CrearPostAsync(SesionLinkedin sesion, PostLinkedin post, CancellationToken cancellationToken);

    /// <summary><c>POST /adAccounts/{id}/creatives</c>; el valor es el <c>urn:li:sponsoredCreative</c>.</summary>
    Task<RespuestaLinkedin<string>> CrearCreativeAsync(SesionLinkedin sesion, CreativeLinkedin creative, CancellationToken cancellationToken);

    /// <summary><c>GET /adAccounts/{cuenta}/adCampaigns/{id}</c>.</summary>
    Task<RespuestaLinkedin<CampanaLeidaLinkedin>> ObtenerCampanaAsync(SesionLinkedin sesion, string cuentaId, string campanaId, CancellationToken cancellationToken);

    /// <summary><c>GET /adAccounts/{cuenta}/adCampaignGroups/{id}</c>; el valor es el estado.</summary>
    Task<RespuestaLinkedin<string>> ObtenerEstadoGrupoAsync(SesionLinkedin sesion, string cuentaId, string grupoId, CancellationToken cancellationToken);

    /// <summary><c>GET /adAccounts/{cuenta}/creatives?q=criteria&amp;campaigns=List(urn)</c>, todas las páginas.</summary>
    Task<RespuestaLinkedin<IReadOnlyList<CreativeLeidoLinkedin>>> ListarCreativesAsync(SesionLinkedin sesion, string cuentaId, string campaignUrn, CancellationToken cancellationToken);

    /// <summary>PARTIAL_UPDATE de <c>status</c> de la campaña; el valor es el estado aplicado.</summary>
    Task<RespuestaLinkedin<string>> CambiarEstadoCampanaAsync(SesionLinkedin sesion, string cuentaId, string campanaId, string estado, CancellationToken cancellationToken);

    /// <summary>PARTIAL_UPDATE de <c>status</c> del grupo de campañas; el valor es el estado aplicado.</summary>
    Task<RespuestaLinkedin<string>> CambiarEstadoGrupoAsync(SesionLinkedin sesion, string cuentaId, string grupoId, string estado, CancellationToken cancellationToken);

    /// <summary>PARTIAL_UPDATE de <c>intendedStatus</c> del creative; el valor es el estado aplicado.</summary>
    Task<RespuestaLinkedin<string>> CambiarEstadoCreativeAsync(SesionLinkedin sesion, string cuentaId, string creativeUrn, string estado, CancellationToken cancellationToken);
}

/// <summary>Valor devuelto por LinkedIn o motivo del rechazo; exactamente uno de los dos no es nulo.</summary>
/// <param name="EstadoHttp">Código HTTP del rechazo; nulo si LinkedIn no respondió o si fue correcto.</param>
public sealed record RespuestaLinkedin<T>(T? Valor, string? Motivo, int? EstadoHttp = null)
    where T : class;

/// <summary>Construcción de <see cref="RespuestaLinkedin{T}"/>.</summary>
public static class RespuestaLinkedin
{
    public static RespuestaLinkedin<T> Correcta<T>(T valor)
        where T : class => new(valor, null);

    public static RespuestaLinkedin<T> Rechazada<T>(string motivo, int? estadoHttp = null)
        where T : class => new(null, motivo, estadoHttp);
}

/// <summary>Credenciales OAuth de la aplicación de LinkedIn.</summary>
public sealed record CredencialesLinkedin(string ClientId, string ClientSecret, string RefreshToken)
{
    public override string ToString() => $"{nameof(CredencialesLinkedin)} {{ ClientId = {ClientId} }}";
}

/// <summary>Access token obtenido del refresh token y versión de la API que se envía en cada llamada.</summary>
public sealed record SesionLinkedin(string TokenAcceso, string Version)
{
    public override string ToString() => $"{nameof(SesionLinkedin)} {{ Version = {Version} }}";
}

/// <summary>Formulario de lead gen (Lead Gen Form) ligado a la cuenta publicitaria.</summary>
/// <param name="Locale">Locale del formulario (<c>es_ES</c>): LinkedIn solo admite uno por idioma.</param>
/// <param name="PreguntasPredefinidas">Claves <c>predefinedField</c> con su texto visible, en orden.</param>
/// <param name="PreguntasPersonalizadas">Textos de preguntas de una línea, en orden.</param>
public sealed record FormularioLinkedin(
    string CuentaId,
    string Nombre,
    string Locale,
    string? Titular,
    string? Descripcion,
    string UrlPrivacidad,
    string? AvisoLegal,
    string? MensajeConfirmacion,
    string UrlDestino,
    IReadOnlyList<PreguntaPredefinidaLinkedin> PreguntasPredefinidas,
    IReadOnlyList<string> PreguntasPersonalizadas);

/// <summary>Pregunta predefinida del formulario.</summary>
/// <param name="Campo"><c>predefinedField</c> de LinkedIn (<c>FIRST_NAME</c>).</param>
/// <param name="Nombre">Nombre interno de la pregunta (<c>firstName</c>).</param>
/// <param name="Texto">Texto visible (<c>Nombre</c>).</param>
public sealed record PreguntaPredefinidaLinkedin(string Campo, string Nombre, string Texto);

/// <summary>Grupo de campañas («Campaña» en Campaign Manager).</summary>
public sealed record GrupoCampanasLinkedin(
    string CuentaId,
    string Nombre,
    string Estado,
    decimal PresupuestoTotal,
    string Moneda,
    DateTime InicioUtc,
    DateTime FinUtc);

/// <summary>Campaña («Conjunto de anuncios» en Campaign Manager) con su segmentación.</summary>
/// <param name="Locale">Locale de la campaña (<c>es_MX</c>).</param>
/// <param name="Ubicaciones">URN de ubicación (México).</param>
/// <param name="IdiomaInterfaz">Locale de <c>interfaceLocales</c> (<c>es_ES</c>).</param>
/// <param name="SegmentacionJson">Núcleo de <c>targetingCriteria</c> ya validado; nulo si no hay audiencia.</param>
public sealed record CampanaLinkedin(
    string CuentaId,
    string GrupoUrn,
    string Nombre,
    string Objetivo,
    string Tipo,
    string TipoCosto,
    decimal PresupuestoTotal,
    decimal PresupuestoDiario,
    decimal CostoUnitario,
    string Moneda,
    string Locale,
    DateTime InicioUtc,
    DateTime FinUtc,
    bool ExpansionAudiencia,
    string SeleccionCreative,
    string IntencionPolitica,
    IReadOnlyList<string> Ubicaciones,
    string IdiomaInterfaz,
    string? SegmentacionJson);

/// <summary>Post patrocinado: tarjeta de enlace (1 imagen) o carrusel (2–10 imágenes).</summary>
public sealed record PostLinkedin(
    string OrganizationUrn,
    string CuentaUrn,
    string? Texto,
    IReadOnlyList<string> Imagenes,
    string UrlDestino,
    string BotonLlamadaAccion,
    string? TextoAlternativo);

/// <summary>Creative que liga el post con la campaña y abre el formulario de lead gen.</summary>
public sealed record CreativeLinkedin(
    string CuentaId,
    string CampaignUrn,
    string PostUrn,
    string Estado,
    string FormularioUrn,
    string BotonLlamadaAccion);

/// <summary>Campaña tal como la devuelve LinkedIn.</summary>
/// <param name="InicioUtc">Nulo si LinkedIn no la informa.</param>
/// <param name="FinUtc">Nulo si la campaña no tiene fin.</param>
public sealed record CampanaLeidaLinkedin(
    string Id,
    string? Nombre,
    string? Estado,
    string? Tipo,
    string? TipoCosto,
    string? Objetivo,
    string? GrupoUrn,
    decimal? PresupuestoDiario,
    decimal? PresupuestoTotal,
    string? Moneda,
    DateTime? InicioUtc,
    DateTime? FinUtc,
    IReadOnlyList<string> EstadosEntrega);

/// <summary>Creative de una campaña: URN, <c>intendedStatus</c> y estado de revisión.</summary>
public sealed record CreativeLeidoLinkedin(string Urn, string? Estado, string? Revision);
