namespace ApiLambda.Application.Abstracciones;

/// <summary>
/// Acceso a la Graph API de Meta (Marketing API y formularios de clientes potenciales). La
/// implementación vive en Infrastructure para que Application no dependa de HTTP.
/// </summary>
/// <remarks>
/// Cada operación devuelve <see cref="RespuestaMeta"/>: el valor que Meta devolvió (Id., hash o
/// estatus) o el motivo del rechazo redactado para el usuario final.
/// </remarks>
public interface IClienteMeta
{
    /// <summary><c>POST /{pageId}/leadgen_forms</c>; el valor es el Id. del formulario.</summary>
    Task<RespuestaMeta> CrearFormularioAsync(string tokenAcceso, FormularioMeta formulario, CancellationToken cancellationToken);

    /// <summary><c>POST /act_{cuenta}/campaigns</c>; el valor es el Id. de la campaña.</summary>
    Task<RespuestaMeta> CrearCampanaAsync(string tokenAcceso, CampanaMeta campana, CancellationToken cancellationToken);

    /// <summary><c>POST /act_{cuenta}/adsets</c>; el valor es el Id. del conjunto de anuncios.</summary>
    Task<RespuestaMeta> CrearConjuntoAsync(string tokenAcceso, ConjuntoAnunciosMeta conjunto, CancellationToken cancellationToken);

    /// <summary><c>POST /act_{cuenta}/adimages</c>; el valor es el hash de la imagen.</summary>
    Task<RespuestaMeta> SubirImagenAsync(string tokenAcceso, string cuentaPublicitariaId, string nombreArchivo, byte[] contenido, CancellationToken cancellationToken);

    /// <summary><c>POST /act_{cuenta}/adcreatives</c>; el valor es el Id. del creativo.</summary>
    Task<RespuestaMeta> CrearCreativoAsync(string tokenAcceso, CreativoMeta creativo, CancellationToken cancellationToken);

    /// <summary><c>POST /act_{cuenta}/ads</c>; el valor es el Id. del anuncio.</summary>
    Task<RespuestaMeta> CrearAnuncioAsync(string tokenAcceso, AnuncioMeta anuncio, CancellationToken cancellationToken);

    /// <summary><c>GET /{id}?fields=effective_status</c>; el valor es el estatus efectivo.</summary>
    Task<RespuestaMeta> ObtenerEstatusAsync(string tokenAcceso, string objetoId, CancellationToken cancellationToken);

    /// <summary><c>POST /{id}</c> con <c>status</c>; el valor es el estatus aplicado.</summary>
    Task<RespuestaMeta> ActualizarEstatusAsync(string tokenAcceso, string objetoId, string estatus, CancellationToken cancellationToken);

    /// <summary>
    /// Resuelve el formulario del anuncio (anuncio → creativo → <c>lead_gen_form_id</c>) y lee todos sus
    /// prospectos página por página.
    /// </summary>
    Task<ProspectosLeidosMeta> ObtenerProspectosAsync(string tokenAcceso, string anuncioId, CancellationToken cancellationToken);
}

/// <summary>Valor devuelto por Meta o motivo del rechazo; exactamente uno de los dos no es nulo.</summary>
public sealed record RespuestaMeta(string? Valor, string? Motivo)
{
    public static RespuestaMeta Correcta(string valor) => new(valor, null);

    public static RespuestaMeta Rechazada(string motivo) => new(null, motivo);
}

/// <summary>Formulario instantáneo de clientes potenciales.</summary>
/// <param name="Preguntas">Tipos de pregunta de Meta en mayúsculas (<c>FULL_NAME</c>).</param>
/// <param name="TituloAgradecimiento">Nulo para que Meta use su texto predeterminado.</param>
public sealed record FormularioMeta(
    string PaginaId,
    string Nombre,
    IReadOnlyList<string> Preguntas,
    string UrlPrivacidad,
    string UrlSitio,
    string? TituloAgradecimiento,
    string? Agradecimiento,
    string? BotonAgradecimiento);

/// <summary>Campaña con objetivo de clientes potenciales (<c>OUTCOME_LEADS</c>), activa.</summary>
/// <param name="Inicio">Fecha ISO 8601 tal como la envió el llamante; nulo si no se indicó.</param>
public sealed record CampanaMeta(string CuentaPublicitariaId, string Nombre, string? Inicio, string? Fin);

/// <summary>Conjunto de anuncios con su segmentación ya normalizada.</summary>
/// <param name="Paises">Códigos ISO en mayúsculas; vacío si hay regiones o ciudades.</param>
/// <param name="Generos">1 hombres, 2 mujeres; vacío para ambos.</param>
/// <param name="Idiomas">Id. de idioma (locale) de Meta.</param>
/// <param name="PresupuestoDiario">En centavos.</param>
/// <param name="Puja">Puja máxima en centavos.</param>
public sealed record ConjuntoAnunciosMeta(
    string CuentaPublicitariaId,
    string PaginaId,
    string CampanaId,
    string Nombre,
    long PresupuestoDiario,
    int Puja,
    string? Inicio,
    string? Fin,
    IReadOnlyList<string> Paises,
    IReadOnlyList<string> Regiones,
    IReadOnlyList<string> Ciudades,
    IReadOnlyList<string> Plataformas,
    IReadOnlyList<int> Generos,
    IReadOnlyList<int> Idiomas,
    IReadOnlyList<string> Intereses,
    IReadOnlyList<string> Comportamientos,
    int EdadMinima,
    int EdadMaxima);

/// <summary>Creativo de enlace con botón «Más información» que abre el formulario.</summary>
/// <param name="Titulo">Título visible del anuncio (<c>link_data.name</c>).</param>
public sealed record CreativoMeta(
    string CuentaPublicitariaId,
    string PaginaId,
    string Nombre,
    string Titulo,
    string Mensaje,
    string UrlPagina,
    string UrlSitio,
    string ImagenHash,
    string FormularioId,
    string? InstagramActorId);

/// <summary>Anuncio que une el conjunto y el creativo.</summary>
/// <param name="Estatus">Estatus inicial; el CLR siempre usaba <c>PAUSED</c>.</param>
public sealed record AnuncioMeta(string CuentaPublicitariaId, string Nombre, string ConjuntoId, string CreativoId, string Estatus);

/// <summary>Resultado de <see cref="IClienteMeta.ObtenerProspectosAsync"/>.</summary>
public sealed record ProspectosLeidosMeta(string? FormularioId, IReadOnlyList<LeadMeta> Leads, string? Motivo);

/// <summary>Prospecto tal como lo devuelve Meta.</summary>
/// <param name="Campos">Nombre del campo y sus valores (<c>field_data</c>).</param>
public sealed record LeadMeta(
    string Id,
    string? AnuncioId,
    string? FechaCreacion,
    string? Plataforma,
    IReadOnlyList<KeyValuePair<string, IReadOnlyList<string>>> Campos);
