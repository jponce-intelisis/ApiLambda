using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Meta;

namespace ApiLambda.Application.Meta.ActualizarEstatusAnuncioMeta;

/// <summary>
/// Caso de uso: cambia el estatus de un anuncio, conjunto o campaña (activar, pausar, archivar o eliminar).
/// </summary>
/// <remarks>
/// Sustituye a <c>MetaFacebookService.ChangeStatusCampaign</c>; a diferencia del CLR, solo admite los
/// estatus que Meta acepta y los valida antes de llamar.
/// </remarks>
public sealed class ActualizarEstatusAnuncioMetaHandler(IClienteMeta cliente)
{
    public async Task<ResultadoMeta<EstatusAnuncioMetaResponse>> HandleAsync(ActualizarEstatusAnuncioMetaRequest solicitud, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var errores = new ErroresValidacion();
        var token = errores.Requerido("accessToken", solicitud.AccessToken, "No se indicó el access token de Meta.");
        var anuncioId = errores.Requerido("anuncioId", solicitud.AnuncioId, "No se indicó el Id. del anuncio.");
        if (anuncioId.Length > 0 && !CatalogosMeta.EsIdNumerico(anuncioId))
        {
            errores.Agregar("anuncioId", $"El Id. del anuncio '{anuncioId}' no es válido; debe ser numérico.");
        }

        var estatus = errores.Requerido("estatus", solicitud.Estatus, "No se indicó el estatus.").ToUpperInvariant();
        if (estatus.Length > 0 && !CatalogosMeta.EstatusActualizables.Contains(estatus))
        {
            errores.Agregar("estatus", $"El estatus '{estatus}' no es válido. Use ACTIVE, PAUSED, ARCHIVED o DELETED.");
        }

        if (errores.HayErrores)
        {
            return errores.ComoResultado<EstatusAnuncioMetaResponse>();
        }

        var respuesta = await cliente.ActualizarEstatusAsync(token, anuncioId, estatus, cancellationToken).ConfigureAwait(false);
        return respuesta.Valor is not null
            ? new OperacionMetaCorrecta<EstatusAnuncioMetaResponse>(new EstatusAnuncioMetaResponse(anuncioId, estatus, CatalogosMeta.TraducirEstatus(estatus)))
            : new OperacionMetaRechazada<EstatusAnuncioMetaResponse>(respuesta.Motivo ?? "Meta no actualizó el estatus.");
    }
}
