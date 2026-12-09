namespace ApiLambda.Contracts.Meta;

/// <summary>
/// Solicitud de <c>POST /api/meta/anuncios/estatus/consultar</c>. Sustituye a <c>dbo.CRMMetaVerEstatusAnuncio</c>
/// (<c>MetaFacebookService.GetCampaignStatus</c>).
/// </summary>
/// <param name="AnuncioId">Id. del anuncio; también admite el de una campaña o un conjunto de anuncios.</param>
/// <param name="PageId">No se usa; se conserva por compatibilidad con la firma del CLR.</param>
/// <param name="AdAccountId">No se usa; se conserva por compatibilidad con la firma del CLR.</param>
public sealed record ConsultarEstatusAnuncioMetaRequest(
    string AccessToken,
    string AnuncioId,
    string? PageId = null,
    string? AdAccountId = null)
{
    // El ToString generado por el record incluiría el token en cualquier log.
    public override string ToString() => $"{nameof(ConsultarEstatusAnuncioMetaRequest)} {{ AnuncioId = {AnuncioId} }}";
}

/// <summary>
/// Solicitud de <c>POST /api/meta/anuncios/estatus/actualizar</c>. Sustituye a
/// <c>dbo.CRMMetaActualizarEstatusAnuncio</c> (<c>MetaFacebookService.ChangeStatusCampaign</c>).
/// </summary>
/// <param name="AnuncioId">Id. del anuncio; también admite el de una campaña o un conjunto de anuncios.</param>
/// <param name="Estatus">ACTIVE, PAUSED, ARCHIVED o DELETED.</param>
/// <param name="PageId">No se usa; se conserva por compatibilidad con la firma del CLR.</param>
/// <param name="AdAccountId">No se usa; se conserva por compatibilidad con la firma del CLR.</param>
public sealed record ActualizarEstatusAnuncioMetaRequest(
    string AccessToken,
    string AnuncioId,
    string Estatus,
    string? PageId = null,
    string? AdAccountId = null)
{
    // El ToString generado por el record incluiría el token en cualquier log.
    public override string ToString() => $"{nameof(ActualizarEstatusAnuncioMetaRequest)} {{ AnuncioId = {AnuncioId}, Estatus = {Estatus} }}";
}

/// <summary>
/// Estatus de un objeto de Meta.
/// </summary>
/// <param name="Estatus">Valor de Meta, p. ej. <c>PAUSED</c>.</param>
/// <param name="Descripcion">Estatus en español (<c>Pausada</c>); es el <c>OkRef</c> del CLR al consultar.</param>
public sealed record EstatusAnuncioMetaResponse(string AnuncioId, string Estatus, string Descripcion);
