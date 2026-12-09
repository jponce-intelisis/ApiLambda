using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Linkedin;

namespace ApiLambda.Application.Linkedin.ConsultarEstadoCampanaLinkedin;

/// <summary>
/// Caso de uso: consulta el estado de una campaña con los textos en español de <c>dbo.GetCampaignStatus</c>.
/// </summary>
/// <remarks>
/// Sustituye a <c>LinkedinFn.GetCampaignStatus</c>: traduce estado, entrega (<c>servingStatuses</c>),
/// objetivo, tipo de anuncio y tipo de costo; un código que no está en el catálogo se devuelve tal cual.
/// </remarks>
public sealed class ConsultarEstadoCampanaLinkedinHandler(IClienteLinkedin cliente)
{
    public async Task<ResultadoLinkedin<EstadoCampanaLinkedinResponse>> HandleAsync(ConsultarEstadoCampanaLinkedinRequest solicitud, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var errores = new ErroresValidacionLinkedin();
        var (credenciales, version) = CatalogosLinkedin.Credenciales(errores, solicitud.ClientId, solicitud.ClientSecret, solicitud.RefreshToken, solicitud.Version);
        var cuentaId = CatalogosLinkedin.Id(errores, "accountId", solicitud.AccountId, "sponsoredAccount", "la cuenta publicitaria");
        var campanaId = CatalogosLinkedin.Id(errores, "campaignUrn", solicitud.CampaignUrn, "sponsoredCampaign", "la campaña");
        if (errores.HayErrores)
        {
            return errores.ComoResultado<EstadoCampanaLinkedinResponse>();
        }

        var inicioSesion = await cliente.IniciarSesionAsync(credenciales, version, cancellationToken).ConfigureAwait(false);
        if (inicioSesion.Valor is not { } sesion)
        {
            return new OperacionLinkedinRechazada<EstadoCampanaLinkedinResponse>(inicioSesion.Motivo ?? "LinkedIn no indicó el motivo.");
        }

        var lectura = await cliente.ObtenerCampanaAsync(sesion, cuentaId, campanaId, cancellationToken).ConfigureAwait(false);
        if (lectura.EstadoHttp == 404 || lectura.Valor is { Id: null or "" })
        {
            return new OperacionLinkedinRechazada<EstadoCampanaLinkedinResponse>($"No se encontró la campaña {campanaId} en la cuenta {cuentaId}.");
        }

        if (lectura.Valor is not { } c)
        {
            return new OperacionLinkedinRechazada<EstadoCampanaLinkedinResponse>(lectura.Motivo ?? "LinkedIn no devolvió la campaña.");
        }

        return new OperacionLinkedinCorrecta<EstadoCampanaLinkedinResponse>(new EstadoCampanaLinkedinResponse(
            IdCampania: c.Id,
            Nombre: c.Nombre ?? string.Empty,
            Estado: CatalogosLinkedin.Traducir(CatalogosLinkedin.Estados, c.Estado),
            Entrega: CatalogosLinkedin.TraducirEntrega(c.Estado, c.EstadosEntrega),
            Objetivo: CatalogosLinkedin.Traducir(CatalogosLinkedin.Objetivos, c.Objetivo),
            TipoAnuncio: CatalogosLinkedin.Traducir(CatalogosLinkedin.TiposAnuncio, c.Tipo),
            TipoCosto: CatalogosLinkedin.Traducir(CatalogosLinkedin.TiposCosto, c.TipoCosto),
            PresupuestoDiario: c.PresupuestoDiario,
            PresupuestoTotal: c.PresupuestoTotal,
            Moneda: c.Moneda ?? string.Empty,
            FechaInicio: c.InicioUtc,
            FechaFin: c.FinUtc,
            CodigoEstado: c.Estado ?? string.Empty,
            CodigosEntrega: c.EstadosEntrega));
    }
}
