namespace ApiLambda.Contracts.Linkedin;

/// <summary>
/// Solicitud de <c>POST /api/linkedin/campanas/estado/cambiar</c>. Sustituye a
/// <c>dbo.CambiarEstadoPublicidad</c> (<c>LinkedinAdsCoreService.CambiarEstadoCampaniaAsync</c>):
/// activa o pausa en cascada el grupo de campañas, la campaña y sus creatives.
/// </summary>
/// <param name="CuentaPublicitariaId">Id. de la cuenta publicitaria, numérico o URN.</param>
/// <param name="CampaignUrn">IdCampania devuelto al crear (solo el número) o <c>urn:li:sponsoredCampaign:N</c>.</param>
/// <param name="Activar"><see langword="true"/>: ACTIVE; <see langword="false"/>: PAUSED. Obligatorio.</param>
public sealed record CambiarEstadoPublicidadLinkedinRequest(
    string ClientId,
    string ClientSecret,
    string RefreshToken,
    string? Version,
    string CuentaPublicitariaId,
    string CampaignUrn,
    bool? Activar)
{
    // El ToString generado por el record incluiría las credenciales en cualquier log.
    public override string ToString() =>
        $"{nameof(CambiarEstadoPublicidadLinkedinRequest)} {{ CuentaPublicitariaId = {CuentaPublicitariaId}, CampaignUrn = {CampaignUrn}, Activar = {Activar} }}";
}

/// <summary>Resultado de activar o pausar una publicidad.</summary>
/// <param name="EstadoAnterior">Estado de la campaña antes del cambio (código de LinkedIn).</param>
/// <param name="EstadoNuevo">Estado que reporta LinkedIn después del cambio.</param>
/// <param name="SinCambios">La campaña, su grupo y sus creatives ya estaban en el estado pedido.</param>
/// <param name="Entrega">Por qué LinkedIn sirve o no el anuncio, en español.</param>
/// <param name="Bitacora">Pasos realizados y avisos (por ejemplo, un creative en revisión que no se pudo pausar).</param>
public sealed record CambiarEstadoPublicidadLinkedinResponse(
    string IdCampania,
    string EstadoAnterior,
    string EstadoNuevo,
    bool SinCambios,
    string Entrega,
    IReadOnlyList<string> Bitacora);

/// <summary>
/// Solicitud de <c>POST /api/linkedin/campanas/estado/consultar</c>. Sustituye a
/// <c>dbo.GetCampaignStatus</c> (<c>LinkedinFn.GetCampaignStatus</c>).
/// </summary>
/// <param name="AccountId">Id. de la cuenta publicitaria, numérico o URN (nombre del parámetro del CLR).</param>
/// <param name="CampaignUrn">IdCampania (solo el número) o <c>urn:li:sponsoredCampaign:N</c>.</param>
public sealed record ConsultarEstadoCampanaLinkedinRequest(
    string ClientId,
    string ClientSecret,
    string RefreshToken,
    string? Version,
    string AccountId,
    string CampaignUrn)
{
    // El ToString generado por el record incluiría las credenciales en cualquier log.
    public override string ToString() =>
        $"{nameof(ConsultarEstadoCampanaLinkedinRequest)} {{ AccountId = {AccountId}, CampaignUrn = {CampaignUrn} }}";
}

/// <summary>
/// Estado de una campaña con los textos en español de <c>dbo.GetCampaignStatus</c>, más los códigos
/// originales de LinkedIn.
/// </summary>
/// <param name="Estado">Activa, Pausada, Borrador, Archivada, Finalizada, Cancelada…; un código desconocido se devuelve tal cual.</param>
/// <param name="Entrega">Motivos por los que LinkedIn no publica el anuncio, separados por <c>; </c>.</param>
/// <param name="FechaInicio">En UTC, como la guarda LinkedIn.</param>
/// <param name="FechaFin">En UTC; vacía si la campaña no tiene fin.</param>
public sealed record EstadoCampanaLinkedinResponse(
    string IdCampania,
    string Nombre,
    string Estado,
    string Entrega,
    string Objetivo,
    string TipoAnuncio,
    string TipoCosto,
    decimal? PresupuestoDiario,
    decimal? PresupuestoTotal,
    string Moneda,
    DateTime? FechaInicio,
    DateTime? FechaFin,
    string CodigoEstado,
    IReadOnlyList<string> CodigosEntrega);
