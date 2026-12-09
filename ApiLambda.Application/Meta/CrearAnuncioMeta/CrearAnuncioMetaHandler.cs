using System.Globalization;
using System.Text.RegularExpressions;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Meta;

namespace ApiLambda.Application.Meta.CrearAnuncioMeta;

/// <summary>
/// Caso de uso: crea en Meta un anuncio de clientes potenciales completo (formulario instantáneo,
/// campaña, conjunto de anuncios, imagen, creativo y anuncio en pausa).
/// </summary>
/// <remarks>
/// Sustituye a <c>MetaFacebookService.CreateFullCampaign</c>. Diferencias: se valida toda la
/// solicitud antes de llamar a Meta; la imagen se sube primero para que una imagen inválida no deje
/// una campaña creada; el creativo y el anuncio usan <see cref="CrearAnuncioMetaRequest.NombreAnuncio"/>
/// como nombre (el CLR usaba el Id. de la cuenta y <c>AD</c>); y si un paso falla, el motivo indica
/// qué objetos ya se habían creado, porque Meta no los revierte.
/// </remarks>
public sealed partial class CrearAnuncioMetaHandler(IClienteMeta cliente, TimeProvider reloj)
{
    /// <summary>
    /// Límite propio: Meta admite imágenes de hasta 30 MB, pero en Base64 no cabrían en el cuerpo
    /// máximo de la solicitud (30 MB).
    /// </summary>
    public const int TamanoMaximoImagen = 20 * 1024 * 1024;

    private static readonly string[] PreguntasPredeterminadas = ["FULL_NAME", "EMAIL", "PHONE"];

    public async Task<ResultadoMeta<CrearAnuncioMetaResponse>> HandleAsync(CrearAnuncioMetaRequest solicitud, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var errores = new ErroresValidacion();

        var token = errores.Requerido("accessToken", solicitud.AccessToken, "No se indicó el access token de Meta.");
        var paginaId = IdRequerido(errores, "pageId", solicitud.PageId, "la página de Facebook");
        var cuentaId = IdRequerido(errores, "adAccountId", CatalogosMeta.SinPrefijoCuenta(solicitud.AdAccountId?.Trim() ?? string.Empty), "la cuenta publicitaria");

        var nombreFormulario = errores.Requerido("nombreFormulario", solicitud.NombreFormulario, "No se indicó el nombre del formulario.");
        var urlPrivacidad = Url(errores, "urlPrivacidad", solicitud.UrlPrivacidad, "la política de privacidad");
        var preguntas = Preguntas(errores, solicitud.Preguntas);
        var urlSitio = Url(errores, "urlSitio", solicitud.UrlSitio, "el sitio web");

        var nombreCampana = errores.Requerido("nombreCampana", solicitud.NombreCampana, "No se indicó el nombre de la campaña.");
        var inicio = Fecha(errores, "fechaInicio", solicitud.FechaInicio);
        var fin = Fecha(errores, "fechaFin", solicitud.FechaFin);
        if (inicio is { } i && fin is { } f && f.Fecha <= i.Fecha)
        {
            errores.Agregar("fechaFin", "La fecha de fin debe ser posterior a la de inicio.");
        }

        var nombreConjunto = errores.Requerido("nombreConjunto", solicitud.NombreConjunto, "No se indicó el nombre del conjunto de anuncios.");
        var presupuesto = Presupuesto(errores, solicitud.PresupuestoDiario);
        var paises = Paises(errores, solicitud.Paises);
        var regiones = Ids(errores, "regiones", solicitud.Regiones, "La región");
        var ciudades = Ids(errores, "ciudades", solicitud.Ciudades, "La ciudad");
        if (paises.Count == 0 && regiones.Count == 0 && ciudades.Count == 0)
        {
            errores.Agregar("paises", "Indique al menos un país, una región o una ciudad: Meta exige una ubicación.");
        }

        var plataformas = Plataformas(errores, solicitud.Plataformas);
        var generos = Generos(errores, solicitud.Generos);
        var intereses = Ids(errores, "intereses", solicitud.Intereses, "El interés");
        var comportamientos = Ids(errores, "comportamientos", solicitud.Comportamientos, "El comportamiento");
        var idiomas = Idiomas(errores, solicitud.Idiomas);
        var (edadMinima, edadMaxima) = Edades(errores, solicitud.EdadMinima, solicitud.EdadMaxima);

        if (solicitud.Puja is not > 0)
        {
            errores.Agregar("puja", "La puja debe ser un número entero de centavos mayor que cero.");
        }

        var nombreAnuncio = errores.Requerido("nombreAnuncio", solicitud.NombreAnuncio, "No se indicó el nombre del anuncio.");
        var urlPagina = Url(errores, "urlPagina", solicitud.UrlPagina, "la página de Facebook");
        var extensionImagen = Imagen(errores, solicitud.Imagen);

        var instagram = solicitud.InstagramActorId?.Trim();
        if (!string.IsNullOrEmpty(instagram) && !CatalogosMeta.EsIdNumerico(instagram))
        {
            errores.Agregar("instagramActorId", $"El Id. de Instagram '{instagram}' no es válido; debe ser numérico.");
        }

        if (errores.HayErrores)
        {
            return errores.ComoResultado<CrearAnuncioMetaResponse>();
        }

        // Una sola marca de tiempo para todos los nombres (CLR: AppendDateTime con la hora local).
        var marca = reloj.GetLocalNow().ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        string ConMarca(string nombre) => $"{nombre}_{marca}";

        var creados = new Dictionary<string, string>();

        var imagen = await cliente.SubirImagenAsync(token, cuentaId, $"imagen{extensionImagen}", solicitud.Imagen, cancellationToken).ConfigureAwait(false);
        if (imagen.Valor is not { } imagenHash)
        {
            return Rechazo("No se subió la imagen", imagen, creados);
        }

        var formulario = await cliente.CrearFormularioAsync(
            token,
            new FormularioMeta(
                PaginaId: paginaId,
                Nombre: ConMarca(nombreFormulario),
                Preguntas: preguntas,
                UrlPrivacidad: urlPrivacidad,
                UrlSitio: urlSitio,
                TituloAgradecimiento: Opcional(solicitud.TituloAgradecimiento),
                Agradecimiento: Opcional(solicitud.Agradecimiento),
                BotonAgradecimiento: Opcional(solicitud.BotonAgradecimiento)),
            cancellationToken).ConfigureAwait(false);
        if (formulario.Valor is not { } formularioId)
        {
            return Rechazo("No se creó el formulario instantáneo", formulario, creados);
        }

        creados["formulario"] = formularioId;

        var campana = await cliente.CrearCampanaAsync(token, new CampanaMeta(cuentaId, ConMarca(nombreCampana), inicio?.Texto, fin?.Texto), cancellationToken).ConfigureAwait(false);
        if (campana.Valor is not { } campanaId)
        {
            return Rechazo("No se creó la campaña", campana, creados);
        }

        creados["campana"] = campanaId;

        var conjunto = await cliente.CrearConjuntoAsync(
            token,
            new ConjuntoAnunciosMeta(
                CuentaPublicitariaId: cuentaId,
                PaginaId: paginaId,
                CampanaId: campanaId,
                Nombre: ConMarca(nombreConjunto),
                PresupuestoDiario: presupuesto,
                Puja: solicitud.Puja!.Value,
                Inicio: inicio?.Texto,
                Fin: fin?.Texto,
                // Prioridad del CLR: ciudades, luego regiones, luego países.
                Paises: ciudades.Count > 0 || regiones.Count > 0 ? [] : paises,
                Regiones: ciudades.Count > 0 ? [] : regiones,
                Ciudades: ciudades,
                Plataformas: plataformas,
                Generos: generos,
                Idiomas: idiomas,
                Intereses: intereses,
                Comportamientos: comportamientos,
                EdadMinima: edadMinima,
                EdadMaxima: edadMaxima),
            cancellationToken).ConfigureAwait(false);
        if (conjunto.Valor is not { } conjuntoId)
        {
            return Rechazo("No se creó el conjunto de anuncios", conjunto, creados);
        }

        creados["conjunto"] = conjuntoId;

        var creativo = await cliente.CrearCreativoAsync(
            token,
            new CreativoMeta(
                CuentaPublicitariaId: cuentaId,
                PaginaId: paginaId,
                Nombre: ConMarca(nombreAnuncio),
                Titulo: nombreAnuncio,
                Mensaje: solicitud.Mensaje?.Trim() ?? string.Empty,
                UrlPagina: urlPagina,
                UrlSitio: urlSitio,
                ImagenHash: imagenHash,
                FormularioId: formularioId,
                InstagramActorId: string.IsNullOrEmpty(instagram) ? null : instagram),
            cancellationToken).ConfigureAwait(false);
        if (creativo.Valor is not { } creativoId)
        {
            return Rechazo("No se creó el creativo del anuncio", creativo, creados);
        }

        creados["creativo"] = creativoId;

        var anuncio = await cliente.CrearAnuncioAsync(token, new AnuncioMeta(cuentaId, ConMarca(nombreAnuncio), conjuntoId, creativoId, "PAUSED"), cancellationToken).ConfigureAwait(false);
        if (anuncio.Valor is not { } anuncioId)
        {
            return Rechazo("No se creó el anuncio", anuncio, creados);
        }

        return new OperacionMetaCorrecta<CrearAnuncioMetaResponse>(
            new CrearAnuncioMetaResponse(anuncioId, campanaId, conjuntoId, formularioId, creativoId, imagenHash));
    }

    private static OperacionMetaRechazada<CrearAnuncioMetaResponse> Rechazo(string paso, RespuestaMeta respuesta, Dictionary<string, string> creados)
    {
        var motivo = $"{paso}: {respuesta.Motivo ?? "Meta no indicó el motivo."}";
        if (creados.Count == 0)
        {
            return new OperacionMetaRechazada<CrearAnuncioMetaResponse>(motivo);
        }

        var lista = string.Join(", ", creados.Select(c => $"{NombreObjeto(c.Key)} {c.Value}"));
        return new OperacionMetaRechazada<CrearAnuncioMetaResponse>(
            $"{motivo} Ya se habían creado en Meta: {lista}. Revíselos en el Administrador de anuncios.",
            creados);
    }

    private static string NombreObjeto(string clave) => clave switch
    {
        "formulario" => "formulario",
        "campana" => "campaña",
        "conjunto" => "conjunto de anuncios",
        "creativo" => "creativo",
        _ => clave,
    };

    private static string? Opcional(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    private static string IdRequerido(ErroresValidacion errores, string campo, string? valor, string descripcion)
    {
        var id = errores.Requerido(campo, valor, $"No se indicó el Id. de {descripcion}.");
        if (id.Length > 0 && !CatalogosMeta.EsIdNumerico(id))
        {
            errores.Agregar(campo, $"El Id. de {descripcion} '{id}' no es válido; debe ser numérico.");
        }

        return id;
    }

    private static string Url(ErroresValidacion errores, string campo, string? valor, string descripcion)
    {
        var url = errores.Requerido(campo, valor, $"No se indicó la URL de {descripcion}.");
        if (url.Length > 0 && !(Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"))
        {
            errores.Agregar(campo, $"La URL de {descripcion} '{url}' no es válida. Debe empezar por https://.");
        }

        return url;
    }

    private static List<string> Preguntas(ErroresValidacion errores, IReadOnlyList<string>? elementos)
    {
        var preguntas = CatalogosMeta.Valores(elementos);
        foreach (var pregunta in preguntas.Where(p => !TipoPregunta().IsMatch(p)))
        {
            errores.Agregar("preguntas", $"El tipo de pregunta '{pregunta}' no es válido. Use los tipos de Meta, por ejemplo: full_name;email;phone.");
        }

        return preguntas.Count == 0 ? [.. PreguntasPredeterminadas] : [.. preguntas.Select(p => p.ToUpperInvariant())];
    }

    private sealed record FechaMeta(string Texto, DateTimeOffset Fecha);

    private static FechaMeta? Fecha(ErroresValidacion errores, string campo, string? valor)
    {
        var texto = valor?.Trim();
        if (string.IsNullOrEmpty(texto))
        {
            return null;
        }

        // Meta usa ISO 8601 con zona horaria; admite el desfase con o sin dos puntos (-0600 o -06:00).
        var coincidencia = FechaIso().Match(texto);
        if (coincidencia.Success
            && DateTimeOffset.TryParse(
                coincidencia.Groups["zona"].Value is { Length: 5 } zona ? texto[..^5] + zona[..3] + ":" + zona[3..] : texto,
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var fecha))
        {
            return new FechaMeta(texto, fecha);
        }

        errores.Agregar(campo, $"La fecha '{texto}' no es válida. Use ISO 8601 con zona horaria, por ejemplo: 2025-12-23T00:00:00-0600.");
        return null;
    }

    private static long Presupuesto(ErroresValidacion errores, string? valor)
    {
        var texto = valor?.Trim() ?? string.Empty;
        if (long.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out var centavos) && centavos > 0)
        {
            return centavos;
        }

        errores.Agregar("presupuestoDiario", texto.Length == 0
            ? "No se indicó el presupuesto diario."
            : $"El presupuesto diario '{texto}' no es válido. Indique centavos sin decimales, por ejemplo 10000 para 100.00.");
        return 0;
    }

    private static List<string> Paises(ErroresValidacion errores, IReadOnlyList<string>? elementos)
    {
        var paises = CatalogosMeta.Valores(elementos);
        foreach (var pais in paises.Where(p => p.Length != 2 || !p.All(char.IsAsciiLetter)))
        {
            errores.Agregar("paises", $"El país '{pais}' no es válido. Use el código ISO de dos letras, por ejemplo: MX.");
        }

        return [.. paises.Select(p => p.ToUpperInvariant())];
    }

    private static List<string> Ids(ErroresValidacion errores, string campo, IReadOnlyList<string>? elementos, string descripcion)
    {
        var ids = CatalogosMeta.Valores(elementos);
        foreach (var id in ids.Where(i => !CatalogosMeta.EsIdNumerico(i)))
        {
            errores.Agregar(campo, $"{descripcion} '{id}' no es válido; Meta lo identifica con una clave numérica.");
        }

        return ids;
    }

    private static List<string> Plataformas(ErroresValidacion errores, IReadOnlyList<string>? elementos)
    {
        var plataformas = CatalogosMeta.Valores(elementos);
        foreach (var plataforma in plataformas.Where(p => !CatalogosMeta.Plataformas.Contains(p)))
        {
            errores.Agregar("plataformas", $"La plataforma '{plataforma}' no es válida. Use facebook, instagram, audience_network o messenger.");
        }

        return plataformas.Count == 0 ? ["facebook"] : [.. plataformas.Select(p => p.ToLowerInvariant())];
    }

    private static List<int> Generos(ErroresValidacion errores, IReadOnlyList<string>? elementos)
    {
        var generos = new List<int>();
        foreach (var genero in CatalogosMeta.Valores(elementos))
        {
            int? codigo = genero.ToLowerInvariant() switch
            {
                "1" or "male" or "hombre" or "hombres" => 1,
                "2" or "female" or "mujer" or "mujeres" => 2,
                _ => null,
            };

            if (codigo is null)
            {
                errores.Agregar("generos", $"El género '{genero}' no es válido. Use 1 o male para hombres y 2 o female para mujeres.");
            }
            else if (!generos.Contains(codigo.Value))
            {
                generos.Add(codigo.Value);
            }
        }

        return generos;
    }

    private static List<int> Idiomas(ErroresValidacion errores, IReadOnlyList<string>? elementos)
    {
        var idiomas = new List<int>();
        foreach (var idioma in CatalogosMeta.Valores(elementos))
        {
            if (!CatalogosMeta.Idiomas.TryGetValue(idioma, out var id))
            {
                errores.Agregar("idiomas", $"El idioma '{idioma}' no es válido. Use códigos como es_MX o en_US.");
            }
            else if (!idiomas.Contains(id))
            {
                idiomas.Add(id);
            }
        }

        return idiomas;
    }

    private static (int Minima, int Maxima) Edades(ErroresValidacion errores, int? minima, int? maxima)
    {
        if (minima is null)
        {
            errores.Agregar("edadMinima", "No se indicó la edad mínima.");
        }
        else if (minima is < 13 or > 65)
        {
            errores.Agregar("edadMinima", "La edad mínima debe estar entre 13 y 65 años.");
        }

        if (maxima is null)
        {
            errores.Agregar("edadMaxima", "No se indicó la edad máxima.");
        }
        else if (maxima is < 13 or > 65)
        {
            errores.Agregar("edadMaxima", "La edad máxima debe estar entre 13 y 65 años.");
        }
        else if (minima is not null && maxima < minima)
        {
            errores.Agregar("edadMaxima", "La edad máxima no puede ser menor que la mínima.");
        }

        return (minima ?? 0, maxima ?? 0);
    }

    private static string Imagen(ErroresValidacion errores, byte[]? imagen)
    {
        if (imagen is null || imagen.Length == 0)
        {
            errores.Agregar("imagen", "No se indicó la imagen del anuncio.");
            return string.Empty;
        }

        if (imagen.Length > TamanoMaximoImagen)
        {
            errores.Agregar("imagen", $"La imagen pesa {imagen.Length / 1024.0 / 1024.0:0.0} MB; el máximo es 20 MB.");
        }

        var extension = ExtensionImagen(imagen);
        if (extension is null)
        {
            errores.Agregar("imagen", "El archivo no es una imagen JPG, PNG, GIF, BMP o TIFF.");
        }

        return extension ?? string.Empty;
    }

    /// <summary>
    /// Extensión según la firma del archivo; <see langword="null"/> si no es un formato que Meta admita.
    /// El CLR subía siempre como <c>image.jpg</c>.
    /// </summary>
    public static string? ExtensionImagen(ReadOnlySpan<byte> contenido) => contenido switch
    {
        [0xFF, 0xD8, 0xFF, ..] => ".jpg",
        [0x89, 0x50, 0x4E, 0x47, ..] => ".png",
        [0x47, 0x49, 0x46, 0x38, ..] => ".gif",
        [0x42, 0x4D, ..] => ".bmp",
        [0x49, 0x49, 0x2A, 0x00, ..] or [0x4D, 0x4D, 0x00, 0x2A, ..] => ".tiff",
        _ => null,
    };

    [GeneratedRegex("^[A-Za-z_]+$")]
    private static partial Regex TipoPregunta();

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(:\d{2})?(?<zona>Z|[+-]\d{2}:\d{2}|[+-]\d{4})$")]
    private static partial Regex FechaIso();
}
