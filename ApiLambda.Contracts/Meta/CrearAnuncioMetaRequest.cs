namespace ApiLambda.Contracts.Meta;

/// <summary>
/// Solicitud de <c>POST /api/meta/anuncios/crear</c>. Sustituye a la función CLR
/// <c>dbo.CRMMetaCrearAnuncio</c> (<c>CLR_Meta.MetaFacebookService.CreateFullCampaign</c>): crea en
/// Meta un formulario instantáneo, una campaña de clientes potenciales, un conjunto de anuncios, la
/// imagen, el creativo y el anuncio (en pausa), en ese orden.
/// </summary>
/// <remarks>
/// Los campos de lista admiten varios valores por elemento separados por <c>;</c> o <c>,</c>, como
/// las cadenas del CLR (<c>"full_name;email;phone"</c>).
/// </remarks>
/// <param name="AccessToken">Token de acceso de Meta con permisos de anuncios y de la página.</param>
/// <param name="PageId">Id. de la página de Facebook que publica el anuncio.</param>
/// <param name="AdAccountId">Id. de la cuenta publicitaria, con o sin el prefijo <c>act_</c>.</param>
/// <param name="NombreFormulario">Nombre del formulario instantáneo (se le añade la fecha y hora).</param>
/// <param name="TituloAgradecimiento">Título de la pantalla de agradecimiento del formulario.</param>
/// <param name="Agradecimiento">Texto de la pantalla de agradecimiento.</param>
/// <param name="BotonAgradecimiento">Texto del botón de la pantalla de agradecimiento.</param>
/// <param name="UrlPrivacidad">URL de la política de privacidad, obligatoria en formularios de Meta.</param>
/// <param name="Preguntas">Tipos de pregunta del formulario (<c>full_name</c>, <c>email</c>, <c>phone</c>…). Si se omite: nombre, correo y teléfono.</param>
/// <param name="UrlSitio">Sitio web del botón del anuncio y de la pantalla de agradecimiento.</param>
/// <param name="NombreCampana">Nombre de la campaña (se le añade la fecha y hora).</param>
/// <param name="FechaInicio">Inicio en ISO 8601 con zona horaria, p. ej. <c>2025-12-23T00:00:00-0600</c>.</param>
/// <param name="FechaFin">Fin en ISO 8601 con zona horaria.</param>
/// <param name="NombreConjunto">Nombre del conjunto de anuncios (se le añade la fecha y hora).</param>
/// <param name="PresupuestoDiario">Presupuesto diario en centavos de la moneda de la cuenta (<c>10000</c> = 100.00).</param>
/// <param name="Paises">Códigos ISO de país (<c>MX</c>). Se ignoran si hay regiones o ciudades.</param>
/// <param name="Plataformas">facebook, instagram, audience_network o messenger. Si se omite: facebook.</param>
/// <param name="Generos">1 o male (hombres), 2 o female (mujeres). Vacío: ambos.</param>
/// <param name="Intereses">Id. de intereses de Meta.</param>
/// <param name="Comportamientos">Id. de comportamientos de Meta.</param>
/// <param name="Idiomas">Códigos de idioma (<c>es_MX</c>, <c>en_US</c>…).</param>
/// <param name="Regiones">Claves de región de Meta. Se ignoran si hay ciudades.</param>
/// <param name="Ciudades">Claves de ciudad de Meta.</param>
/// <param name="EdadMinima">Edad mínima, de 13 a 65.</param>
/// <param name="EdadMaxima">Edad máxima, de 13 a 65.</param>
/// <param name="Puja">Puja máxima por cliente potencial, en centavos.</param>
/// <param name="NombreAnuncio">Nombre del anuncio; también es el título que ve el usuario.</param>
/// <param name="Mensaje">Texto del anuncio.</param>
/// <param name="UrlPagina">URL de la página de Facebook (fan page) que enlaza el anuncio.</param>
/// <param name="Imagen">Imagen del anuncio (JPG, PNG, GIF, BMP o TIFF); en JSON, cadena Base64.</param>
/// <param name="InstagramActorId">Id. de la cuenta de Instagram que publica (opcional).</param>
public sealed record CrearAnuncioMetaRequest(
    string AccessToken,
    string PageId,
    string AdAccountId,
    string NombreFormulario,
    string? TituloAgradecimiento,
    string? Agradecimiento,
    string? BotonAgradecimiento,
    string UrlPrivacidad,
    IReadOnlyList<string>? Preguntas,
    string UrlSitio,
    string NombreCampana,
    string? FechaInicio,
    string? FechaFin,
    string NombreConjunto,
    string PresupuestoDiario,
    IReadOnlyList<string>? Paises,
    IReadOnlyList<string>? Plataformas,
    IReadOnlyList<string>? Generos,
    IReadOnlyList<string>? Intereses,
    IReadOnlyList<string>? Comportamientos,
    IReadOnlyList<string>? Idiomas,
    IReadOnlyList<string>? Regiones,
    IReadOnlyList<string>? Ciudades,
    int? EdadMinima,
    int? EdadMaxima,
    int? Puja,
    string NombreAnuncio,
    string? Mensaje,
    string UrlPagina,
    byte[] Imagen,
    string? InstagramActorId = null)
{
    // El ToString generado por el record incluiría el token y la imagen en cualquier log.
    public override string ToString() =>
        $"{nameof(CrearAnuncioMetaRequest)} {{ PageId = {PageId}, AdAccountId = {AdAccountId}, NombreCampana = {NombreCampana} }}";
}

/// <summary>
/// Respuesta de <c>POST /api/meta/anuncios/crear</c>: los Id. de todo lo que se creó en Meta.
/// </summary>
/// <param name="AnuncioId">Id. del anuncio, creado en pausa. Es el <c>OkRef</c> del CLR.</param>
public sealed record CrearAnuncioMetaResponse(
    string AnuncioId,
    string CampanaId,
    string ConjuntoId,
    string FormularioId,
    string CreativoId,
    string ImagenHash);
