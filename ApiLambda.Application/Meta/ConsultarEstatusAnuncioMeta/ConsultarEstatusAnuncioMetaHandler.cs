using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Meta;

namespace ApiLambda.Application.Meta.ConsultarEstatusAnuncioMeta;

/// <summary>
/// Caso de uso: consulta el estatus efectivo (<c>effective_status</c>) de un anuncio, conjunto o campaña.
/// </summary>
/// <remarks>Sustituye a <c>MetaFacebookService.GetCampaignStatus</c>.</remarks>
public sealed class ConsultarEstatusAnuncioMetaHandler(IClienteMeta cliente)
{
    public async Task<ResultadoMeta<EstatusAnuncioMetaResponse>> HandleAsync(ConsultarEstatusAnuncioMetaRequest solicitud, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var errores = new ErroresValidacion();
        var token = errores.Requerido("accessToken", solicitud.AccessToken, "No se indicó el access token de Meta.");
        var anuncioId = errores.Requerido("anuncioId", solicitud.AnuncioId, "No se indicó el Id. del anuncio.");
        if (anuncioId.Length > 0 && !CatalogosMeta.EsIdNumerico(anuncioId))
        {
            errores.Agregar("anuncioId", $"El Id. del anuncio '{anuncioId}' no es válido; debe ser numérico.");
        }

        if (errores.HayErrores)
        {
            return errores.ComoResultado<EstatusAnuncioMetaResponse>();
        }

        var respuesta = await cliente.ObtenerEstatusAsync(token, anuncioId, cancellationToken).ConfigureAwait(false);
        return respuesta.Valor is { } estatus
            ? new OperacionMetaCorrecta<EstatusAnuncioMetaResponse>(new EstatusAnuncioMetaResponse(anuncioId, estatus, CatalogosMeta.TraducirEstatus(estatus)))
            : new OperacionMetaRechazada<EstatusAnuncioMetaResponse>(respuesta.Motivo ?? "Meta no devolvió el estatus.");
    }
}
