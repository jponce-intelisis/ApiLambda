namespace ApiLambda.Contracts.Linkedin;

/// <summary>
/// Solicitud de <c>POST /api/linkedin/campanas/crear</c>. Sustituye a la función CLR
/// <c>dbo.CrearPublicidadCompleta</c> (<c>LinkedinFn.CrearPublicidadCompleta</c> →
/// <c>LinkedinAdsCoreService.CrearPublicidadCompletaAsync</c>) con los mismos parámetros: crea en
/// LinkedIn una publicidad de generación de contactos (leads) para México.
/// </summary>
/// <remarks>
/// Valores fijos, como en el CLR: objetivo <c>LEAD_GENERATION</c>, botón <c>LEARN_MORE</c>, selección de
/// creative <c>OPTIMIZED</c>, moneda MXN, locale es_MX, ubicación México y formulario de lead gen
/// siempre nuevo. El presupuesto diario no se recibe: se calcula como
/// <c>PresupuestoTotal / días de campaña</c> (mínimo 1 día).
/// </remarks>
/// <param name="ClientId">Client ID de la aplicación de LinkedIn.</param>
/// <param name="ClientSecret">Client Secret de la aplicación de LinkedIn.</param>
/// <param name="RefreshToken">Refresh token con los scopes <c>rw_ads</c> y <c>r_ads</c>.</param>
/// <param name="Version">Versión de la API (<c>LinkedIn-Version</c>, AAAAMM). Vacía: la configurada en <c>LinkedIn:Version</c>.</param>
/// <param name="CuentaPublicitariaId">Id. de la cuenta publicitaria, numérico o <c>urn:li:sponsoredAccount:N</c>.</param>
/// <param name="PaginaEmpresaId">Id. numérico de la página de empresa (o <c>urn:li:organization:N</c>).</param>
/// <param name="PresupuestoTotal">Presupuesto total en MXN, mayor que cero.</param>
/// <param name="PresupuestoDiarioMinimo">Mínimo diario que exige LinkedIn; vacío: 225 MXN.</param>
/// <param name="TextoAnuncio">Texto del post patrocinado.</param>
/// <param name="TextoAlternativoImagen">Titular de la tarjeta y texto alternativo de las imágenes.</param>
/// <param name="Imagen1">Imagen JPG, PNG o GIF en Base64. 1 imagen: anuncio de imagen; 2–10: carrusel.</param>
/// <param name="UrlDestino">URL de destino del anuncio y del botón «Visitar sitio web» del formulario.</param>
/// <param name="FechaInicio">Inicio de la campaña; sin zona horaria se toma como UTC (como el CLR). Vacía: ahora.</param>
/// <param name="FechaFin">Fin de la campaña, obligatoria y posterior al inicio.</param>
/// <param name="ActivarAlFinal">Activa la campaña al terminar; vacío: sí.</param>
/// <param name="ExpansionAudienciaHabilitada">Expansión de audiencia de LinkedIn; vacío: no.</param>
/// <param name="FormHeadline">Titular del formulario de lead gen.</param>
/// <param name="FormDetalles">Descripción del formulario.</param>
/// <param name="FormMensajeConfirmacion">Mensaje tras enviar el formulario.</param>
/// <param name="PrivacyPolicyUrl">URL de la política de privacidad, obligatoria.</param>
/// <param name="PrivacyPolicyTexto">Aviso legal del formulario.</param>
/// <param name="PreguntasPredefinidas">Claves de LinkedIn separadas por <c>;</c> (<c>FIRST_NAME;LAST_NAME;EMAIL</c>).</param>
/// <param name="PreguntasPersonalizadas">Preguntas de texto libre separadas por <c>;</c>; se agregan al final.</param>
/// <param name="SegmentacionJson">Audiencia (<c>li_audiencia_criterio.valor</c>): núcleo de <c>targetingCriteria</c> sin ubicaciones ni idioma. Vacío: sin audiencia.</param>
public sealed record CrearPublicidadLinkedinRequest(
    string ClientId,
    string ClientSecret,
    string RefreshToken,
    string? Version,
    string CuentaPublicitariaId,
    string PaginaEmpresaId,
    decimal? PresupuestoTotal,
    decimal? PresupuestoDiarioMinimo,
    string? TextoAnuncio,
    string? TextoAlternativoImagen,
    byte[]? Imagen1,
    byte[]? Imagen2,
    byte[]? Imagen3,
    byte[]? Imagen4,
    byte[]? Imagen5,
    byte[]? Imagen6,
    byte[]? Imagen7,
    byte[]? Imagen8,
    byte[]? Imagen9,
    byte[]? Imagen10,
    string? UrlDestino,
    DateTime? FechaInicio,
    DateTime? FechaFin,
    bool? ActivarAlFinal,
    bool? ExpansionAudienciaHabilitada,
    string? FormHeadline,
    string? FormDetalles,
    string? FormMensajeConfirmacion,
    string? PrivacyPolicyUrl,
    string? PrivacyPolicyTexto,
    string? PreguntasPredefinidas,
    string? PreguntasPersonalizadas,
    string? SegmentacionJson)
{
    /// <summary>Imagen1..Imagen10 en orden, sin las vacías.</summary>
    public IReadOnlyList<byte[]> Imagenes() =>
        [.. new[] { Imagen1, Imagen2, Imagen3, Imagen4, Imagen5, Imagen6, Imagen7, Imagen8, Imagen9, Imagen10 }
            .Where(i => i is { Length: > 0 })
            .Select(i => i!)];

    // El ToString generado por el record incluiría las credenciales y las imágenes en cualquier log.
    public override string ToString() =>
        $"{nameof(CrearPublicidadLinkedinRequest)} {{ CuentaPublicitariaId = {CuentaPublicitariaId}, PaginaEmpresaId = {PaginaEmpresaId}, PresupuestoTotal = {PresupuestoTotal} }}";
}

/// <summary>
/// Respuesta de <c>POST /api/linkedin/campanas/crear</c>: lo que se creó en LinkedIn.
/// </summary>
/// <param name="IdCampania">Id. numérico de la campaña: el <c>IdCampania</c> del CLR.</param>
/// <param name="Estado">ACTIVE si se activó al final; DRAFT si no.</param>
/// <param name="PresupuestoDiario">Presupuesto diario calculado y enviado a LinkedIn (MXN).</param>
/// <param name="Dias">Días de campaña usados en el cálculo.</param>
/// <param name="Imagenes">URN de las imágenes subidas, en el orden recibido.</param>
public sealed record CrearPublicidadLinkedinResponse(
    string IdCampania,
    string CampaignUrn,
    string CampaignGroupUrn,
    string FormularioUrn,
    string PostUrn,
    string CreativeUrn,
    IReadOnlyList<string> Imagenes,
    string Estado,
    decimal PresupuestoDiario,
    int Dias);
