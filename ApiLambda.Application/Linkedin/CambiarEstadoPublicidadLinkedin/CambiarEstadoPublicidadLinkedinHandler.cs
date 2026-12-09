using System.Globalization;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Linkedin;

namespace ApiLambda.Application.Linkedin.CambiarEstadoPublicidadLinkedin;

/// <summary>
/// Caso de uso: activa (ACTIVE) o pausa (PAUSED) una publicidad creada con
/// <c>/api/linkedin/campanas/crear</c>, en cascada sobre el grupo de campañas, la campaña y sus creatives.
/// </summary>
/// <remarks>
/// Sustituye a <c>LinkedinAdsCoreService.CambiarEstadoCampaniaAsync</c> con sus reglas:
/// <list type="bullet">
/// <item>Leer la campaña; COMPLETED, CANCELED, ARCHIVED… ya no admiten cambios.</item>
/// <item>Activar con la fecha de fin vencida es un error (LinkedIn devolvería un error poco claro).</item>
/// <item>Idempotente por nivel: solo se envía el cambio a lo que no está en el estado pedido; DRAFT ya cuenta como inactiva.</item>
/// <item>Un creative en revisión no se puede pausar (LinkedIn responde 400): se anota un aviso y se
/// continúa, porque con el grupo y la campaña pausados el anuncio no se sirve.</item>
/// </list>
/// </remarks>
public sealed class CambiarEstadoPublicidadLinkedinHandler(IClienteLinkedin cliente, TimeProvider reloj)
{
    public async Task<ResultadoLinkedin<CambiarEstadoPublicidadLinkedinResponse>> HandleAsync(CambiarEstadoPublicidadLinkedinRequest solicitud, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var errores = new ErroresValidacionLinkedin();
        var (credenciales, version) = CatalogosLinkedin.Credenciales(errores, solicitud.ClientId, solicitud.ClientSecret, solicitud.RefreshToken, solicitud.Version);
        var cuentaId = CatalogosLinkedin.Id(errores, "cuentaPublicitariaId", solicitud.CuentaPublicitariaId, "sponsoredAccount", "la cuenta publicitaria");
        var campanaId = CatalogosLinkedin.Id(errores, "campaignUrn", solicitud.CampaignUrn, "sponsoredCampaign", "la campaña");
        if (solicitud.Activar is null)
        {
            errores.Agregar("activar", "Indique activar: true para activar, false para desactivar.");
        }

        if (errores.HayErrores)
        {
            return errores.ComoResultado<CambiarEstadoPublicidadLinkedinResponse>();
        }

        var activar = solicitud.Activar!.Value;
        var objetivo = activar ? "ACTIVE" : "PAUSED";
        var bitacora = new List<string>();

        var inicioSesion = await cliente.IniciarSesionAsync(credenciales, version, cancellationToken).ConfigureAwait(false);
        if (inicioSesion.Valor is not { } sesion)
        {
            return Rechazo(inicioSesion.Motivo);
        }

        // 1) Estado actual.
        var lectura = await cliente.ObtenerCampanaAsync(sesion, cuentaId, campanaId, cancellationToken).ConfigureAwait(false);
        if (lectura.EstadoHttp == 404 || lectura.Valor is { Estado: null or "" })
        {
            return Rechazo($"No se encontró la campaña {campanaId} en la cuenta {cuentaId}.");
        }

        if (lectura.Valor is not { } campana)
        {
            return Rechazo(lectura.Motivo);
        }

        var estadoAnterior = campana.Estado!;
        var campaignUrn = $"urn:li:sponsoredCampaign:{campanaId}";
        bitacora.Add($"Estado actual de la campaña: {estadoAnterior}");

        // 2) Transición válida.
        if (CatalogosLinkedin.EstadosFinales.Contains(estadoAnterior))
        {
            return Rechazo($"La campaña está en estado {estadoAnterior} y ya no puede {(activar ? "activarse" : "pausarse")}.");
        }

        if (activar && campana.FinUtc is { } fin && fin <= reloj.GetUtcNow().UtcDateTime)
        {
            return Rechazo($"La fecha de fin de la campaña ({fin.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC) ya pasó; no puede activarse.");
        }

        var huboCambios = false;

        // 3) Grupo de campañas: al activar debe quedar ACTIVE para que el anuncio se sirva.
        if (CatalogosLinkedin.ExtraerId(campana.GrupoUrn, "sponsoredCampaignGroup") is { } grupoId)
        {
            var lecturaGrupo = await cliente.ObtenerEstadoGrupoAsync(sesion, cuentaId, grupoId, cancellationToken).ConfigureAwait(false);
            if (lecturaGrupo.Valor is not { } estadoGrupo)
            {
                return Rechazo(lecturaGrupo.Motivo);
            }

            bitacora.Add($"Estado actual del grupo de campañas: {estadoGrupo}");
            if (CatalogosLinkedin.EstadosFinales.Contains(estadoGrupo))
            {
                if (activar)
                {
                    return Rechazo($"El grupo de campañas {campana.GrupoUrn} está en estado {estadoGrupo} y no puede reactivarse.");
                }

                bitacora.Add("   -> El grupo de campañas está en un estado final; no se modifica.");
            }
            else if (activar ? estadoGrupo != "ACTIVE" : estadoGrupo == "ACTIVE")
            {
                var cambioGrupo = await cliente.CambiarEstadoGrupoAsync(sesion, cuentaId, grupoId, objetivo, cancellationToken).ConfigureAwait(false);
                if (cambioGrupo.Valor is null)
                {
                    return Rechazo(cambioGrupo.Motivo);
                }

                huboCambios = true;
                bitacora.Add($"   -> Grupo de campañas {estadoGrupo} -> {objetivo}.");
            }
        }

        // 4) Campaña.
        var yaEnObjetivo = activar ? estadoAnterior == "ACTIVE" : estadoAnterior is "PAUSED" or "DRAFT";
        if (yaEnObjetivo)
        {
            bitacora.Add($"La campaña ya está {(activar ? "activa" : "inactiva")} ({estadoAnterior}); no se envía cambio.");
        }
        else
        {
            var cambio = await cliente.CambiarEstadoCampanaAsync(sesion, cuentaId, campanaId, objetivo, cancellationToken).ConfigureAwait(false);
            if (cambio.Valor is null)
            {
                return Rechazo(cambio.Motivo);
            }

            huboCambios = true;
            bitacora.Add($"   -> Campaña {estadoAnterior} -> {objetivo}.");
        }

        // 5) Creatives: su intendedStatus es independiente del de la campaña.
        var lecturaCreatives = await cliente.ListarCreativesAsync(sesion, cuentaId, campaignUrn, cancellationToken).ConfigureAwait(false);
        if (lecturaCreatives.Valor is not { } creatives)
        {
            return Rechazo(lecturaCreatives.Motivo);
        }

        bitacora.Add($"Creatives de la campaña: {creatives.Count}");
        foreach (var creative in creatives)
        {
            var estadoCreative = creative.Estado ?? string.Empty;
            var cambiar = activar ? estadoCreative is "PAUSED" or "DRAFT" : estadoCreative == "ACTIVE";
            if (!cambiar)
            {
                bitacora.Add($"   -> Creative {creative.Urn} ya está {estadoCreative}; no se envía cambio.");
                continue;
            }

            var cambioCreative = await cliente.CambiarEstadoCreativeAsync(sesion, cuentaId, creative.Urn, objetivo, cancellationToken).ConfigureAwait(false);
            if (cambioCreative.Valor is not null)
            {
                huboCambios = true;
                bitacora.Add($"   -> Creative {creative.Urn} {estadoCreative} -> {objetivo}.");
            }
            else if (!activar && cambioCreative.EstadoHttp == 400)
            {
                bitacora.Add($"AVISO: no se pudo pausar el creative {creative.Urn} (revisión: {creative.Revision ?? "desconocida"}): "
                    + $"{(cambioCreative.Motivo ?? string.Empty).TrimEnd('.')}. No se sirve porque la campaña no está activa.");
            }
            else
            {
                return Rechazo(cambioCreative.Motivo);
            }
        }

        // 6) Confirmar releyendo.
        var confirmada = campana;
        if (huboCambios)
        {
            var relectura = await cliente.ObtenerCampanaAsync(sesion, cuentaId, campanaId, cancellationToken).ConfigureAwait(false);
            confirmada = relectura.Valor ?? campana;
        }

        var estadoNuevo = huboCambios ? confirmada.Estado ?? objetivo : estadoAnterior;
        if (!yaEnObjetivo && estadoNuevo != objetivo)
        {
            bitacora.Add($"AVISO: LinkedIn reporta {estadoNuevo} tras el cambio (se esperaba {objetivo}). Puede tardar unos segundos en reflejarse.");
        }

        return new OperacionLinkedinCorrecta<CambiarEstadoPublicidadLinkedinResponse>(new CambiarEstadoPublicidadLinkedinResponse(
            campanaId,
            estadoAnterior,
            estadoNuevo,
            !huboCambios,
            CatalogosLinkedin.TraducirEntrega(estadoNuevo, confirmada.EstadosEntrega),
            bitacora));
    }

    private static OperacionLinkedinRechazada<CambiarEstadoPublicidadLinkedinResponse> Rechazo(string? motivo) =>
        new(motivo ?? "LinkedIn no indicó el motivo.");
}
