namespace ApiLambda.Contracts.Meta;

/// <summary>
/// Solicitud de <c>POST /api/meta/anuncios/prospectos/consultar</c>. Sustituye a
/// <c>dbo.CRMMetaObtenerProspectos</c> (<c>MetaFacebookService.CRMGetLeadsByAdId_KV</c>).
/// </summary>
/// <param name="AnuncioId">Id. del anuncio; se leen todos los prospectos de su formulario instantáneo.</param>
/// <param name="PageId">No se usa; se conserva por compatibilidad con la firma del CLR.</param>
/// <param name="AdAccountId">No se usa; se conserva por compatibilidad con la firma del CLR.</param>
public sealed record ConsultarProspectosMetaRequest(
    string AccessToken,
    string AnuncioId,
    string? PageId = null,
    string? AdAccountId = null)
{
    // El ToString generado por el record incluiría el token en cualquier log.
    public override string ToString() => $"{nameof(ConsultarProspectosMetaRequest)} {{ AnuncioId = {AnuncioId} }}";
}

/// <summary>
/// Prospectos del formulario del anuncio, un elemento por campo y valor como las filas del CLR.
/// </summary>
public sealed record ProspectosMetaResponse(string FormularioId, int TotalProspectos, IReadOnlyList<CampoProspectoMeta> Campos);

/// <summary>
/// Una respuesta de un prospecto (columnas de <c>dbo.CRMMetaObtenerProspectos</c>).
/// </summary>
/// <param name="CampId">Id. del anuncio por el que llegó el prospecto.</param>
/// <param name="ProspectoId">Id. del prospecto (lead) en Meta.</param>
/// <param name="FechaCreacion">Fecha de Meta tal cual, p. ej. <c>2025-12-23T18:04:11+0000</c>.</param>
/// <param name="Campo">Nombre del campo; algunos se abrevian como en el CLR (<c>phone_number</c> → <c>phone</c>).</param>
/// <param name="Valor">Valor; vacío si el campo no tiene respuesta.</param>
/// <param name="Plataforma">Facebook, Instagram, Whatsapp, Messenger o el valor de Meta.</param>
public sealed record CampoProspectoMeta(
    string CampId,
    string ProspectoId,
    string FechaCreacion,
    string Campo,
    string Valor,
    string Plataforma);
