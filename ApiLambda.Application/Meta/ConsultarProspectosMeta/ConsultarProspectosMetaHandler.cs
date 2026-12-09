using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Meta;

namespace ApiLambda.Application.Meta.ConsultarProspectosMeta;

/// <summary>
/// Caso de uso: obtiene los prospectos (leads) del formulario instantáneo de un anuncio, una fila por
/// campo y valor.
/// </summary>
/// <remarks>
/// Sustituye a <c>MetaFacebookService.CRMGetLeadsByAdId_KV</c>. Como en el CLR, se leen todos los
/// prospectos del formulario (aunque otro anuncio lo comparta), un campo sin respuesta produce una
/// fila con valor vacío y un prospecto sin campos no produce filas. A diferencia del CLR, un error se
/// informa en lugar de devolver una fila vacía.
/// </remarks>
public sealed class ConsultarProspectosMetaHandler(IClienteMeta cliente)
{
    public async Task<ResultadoMeta<ProspectosMetaResponse>> HandleAsync(ConsultarProspectosMetaRequest solicitud, CancellationToken cancellationToken)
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
            return errores.ComoResultado<ProspectosMetaResponse>();
        }

        var leidos = await cliente.ObtenerProspectosAsync(token, anuncioId, cancellationToken).ConfigureAwait(false);
        if (leidos.Motivo is not null || leidos.FormularioId is null)
        {
            return new OperacionMetaRechazada<ProspectosMetaResponse>(leidos.Motivo ?? "Meta no devolvió el formulario del anuncio.");
        }

        var campos = new List<CampoProspectoMeta>();
        foreach (var lead in leidos.Leads)
        {
            var plataforma = CatalogosMeta.TraducirPlataforma(lead.Plataforma);
            foreach (var (nombre, valores) in lead.Campos)
            {
                var campo = CatalogosMeta.TraducirCampo(nombre);
                foreach (var valor in valores.Count == 0 ? [string.Empty] : valores)
                {
                    campos.Add(new CampoProspectoMeta(lead.AnuncioId ?? string.Empty, lead.Id, lead.FechaCreacion ?? string.Empty, campo, valor, plataforma));
                }
            }
        }

        return new OperacionMetaCorrecta<ProspectosMetaResponse>(new ProspectosMetaResponse(leidos.FormularioId, leidos.Leads.Count, campos));
    }
}
