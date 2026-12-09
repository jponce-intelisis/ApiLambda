using System.ComponentModel.DataAnnotations;

namespace ApiLambda.Api.Configuracion;

/// <summary>
/// Límites aplicados a las solicitudes entrantes. Sección <c>Resiliencia</c> de appsettings
/// o variables de entorno <c>Resiliencia__*</c>.
/// </summary>
public sealed class ResilienciaOptions
{
    public const string Seccion = "Resiliencia";

    /// <summary>Tiempo máximo por solicitud antes de cancelarla y responder 504.</summary>
    [Range(1, 600)]
    public int TimeoutSolicitudSegundos { get; set; } = 30;

    /// <summary>
    /// Tiempo máximo de los Endpoints con la política <see cref="PoliticaOperacionLarga"/>, que encadenan
    /// varias llamadas externas (crear un anuncio de Meta hace seis).
    /// </summary>
    [Range(1, 600)]
    public int TimeoutOperacionLargaSegundos { get; set; } = 120;

    /// <summary>Nombre de la política de timeout para operaciones largas.</summary>
    public const string PoliticaOperacionLarga = "OperacionLarga";

    /// <summary>Solicitudes procesadas en paralelo; el exceso se encola.</summary>
    [Range(1, 10_000)]
    public int LimiteConcurrencia { get; set; } = 100;

    /// <summary>Solicitudes en espera; si se supera, se responde 503.</summary>
    [Range(0, 10_000)]
    public int LimiteCola { get; set; } = 100;
}
