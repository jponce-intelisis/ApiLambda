using System.Globalization;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Linkedin;

namespace ApiLambda.Application.Linkedin.CrearPublicidadLinkedin;

/// <summary>
/// Caso de uso: crea en LinkedIn una publicidad de generación de contactos completa (imágenes,
/// formulario de lead gen, grupo de campañas, campaña, post patrocinado, creative y activación).
/// </summary>
/// <remarks>
/// Sustituye a <c>LinkedinAdsCoreService.CrearPublicidadCompletaAsync</c> con sus valores fijos (México,
/// MXN, LEAD_GENERATION, LEARN_MORE, OPTIMIZED). Diferencias con el CLR:
/// <list type="bullet">
/// <item>Se valida toda la solicitud antes de llamar a LinkedIn (Id., URL, imágenes, preguntas, segmentación, fechas).</item>
/// <item>Las imágenes se suben primero y en paralelo, y el formulario se crea antes que el grupo y la
/// campaña: si LinkedIn rechaza una imagen o el formulario no queda un grupo activo con presupuesto.</item>
/// <item>El presupuesto diario y el costo por clic estimado se redondean a 2 decimales hacia abajo (el
/// CLR enviaba hasta 28 decimales).</item>
/// <item>Si un paso falla, el motivo indica qué objetos ya se habían creado, porque LinkedIn no los revierte.</item>
/// </list>
/// </remarks>
public sealed class CrearPublicidadLinkedinHandler(IClienteLinkedin cliente, TimeProvider reloj)
{
    /// <summary>Tamaño máximo de cada imagen; LinkedIn aplica además sus propios límites.</summary>
    public const int TamanoMaximoImagen = 10 * 1024 * 1024;

    /// <summary>Consultas del estado de una imagen recién subida antes de darla por fallida (CLR: 12).</summary>
    public const int IntentosEsperaImagen = 12;

    /// <summary>Pausa entre consultas del estado de una imagen (CLR: 1.5 s).</summary>
    public static readonly TimeSpan PausaEsperaImagen = TimeSpan.FromMilliseconds(1500);

    public async Task<ResultadoLinkedin<CrearPublicidadLinkedinResponse>> HandleAsync(CrearPublicidadLinkedinRequest solicitud, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var errores = new ErroresValidacionLinkedin();
        var (credenciales, version) = CatalogosLinkedin.Credenciales(errores, solicitud.ClientId, solicitud.ClientSecret, solicitud.RefreshToken, solicitud.Version);
        var cuentaId = CatalogosLinkedin.Id(errores, "cuentaPublicitariaId", solicitud.CuentaPublicitariaId, "sponsoredAccount", "la cuenta publicitaria");
        var paginaId = CatalogosLinkedin.Id(errores, "paginaEmpresaId", solicitud.PaginaEmpresaId, "organization", "la página de empresa");

        var imagenes = Imagenes(errores, solicitud);
        var urlDestino = Url(errores, "urlDestino", solicitud.UrlDestino, "destino del anuncio");
        var urlPrivacidad = Url(errores, "privacyPolicyUrl", solicitud.PrivacyPolicyUrl, "la política de privacidad");
        var (predefinidas, personalizadas) = Preguntas(errores, solicitud.PreguntasPredefinidas, solicitud.PreguntasPersonalizadas);

        var ahora = reloj.GetUtcNow().UtcDateTime;
        var inicio = solicitud.FechaInicio is { } fi ? EnUtc(fi) : ahora;
        var fin = solicitud.FechaFin is { } ff ? EnUtc(ff) : (DateTime?)null;
        var dias = 0;
        decimal diario = 0;
        if (fin is null)
        {
            errores.Agregar("fechaFin", "No se indicó la fecha de fin: es obligatoria para calcular el presupuesto diario.");
        }
        else if (fin <= inicio)
        {
            errores.Agregar("fechaFin", "La fecha de fin debe ser posterior a la de inicio.");
        }
        else if (fin <= ahora)
        {
            errores.Agregar("fechaFin", "La fecha de fin ya pasó.");
        }
        else
        {
            dias = Math.Max(1, (fin.Value - inicio).Days);
        }

        var minimo = solicitud.PresupuestoDiarioMinimo ?? CatalogosLinkedin.PresupuestoDiarioMinimoMx;
        if (minimo <= 0)
        {
            errores.Agregar("presupuestoDiarioMinimo", "El presupuesto diario mínimo debe ser mayor que cero.");
        }

        if (solicitud.PresupuestoTotal is not > 0)
        {
            errores.Agregar("presupuestoTotal", "El presupuesto total debe ser mayor que cero.");
        }
        else if (dias > 0 && minimo > 0)
        {
            var total = solicitud.PresupuestoTotal.Value;
            diario = PresupuestoDiario(total, dias);
            if (diario < minimo)
            {
                errores.Agregar("presupuestoTotal", MotivoPresupuestoInsuficiente(total, dias, diario, minimo));
            }
        }

        string? segmentacion = null;
        if (!string.IsNullOrWhiteSpace(solicitud.SegmentacionJson))
        {
            segmentacion = CatalogosLinkedin.ValidarSegmentacion(solicitud.SegmentacionJson, out var error);
            if (error is not null)
            {
                errores.Agregar("segmentacionJson", $"La segmentación no es válida: {error}");
            }
        }

        if (errores.HayErrores)
        {
            return errores.ComoResultado<CrearPublicidadLinkedinResponse>();
        }

        var totalPresupuesto = solicitud.PresupuestoTotal!.Value;
        var organizationUrn = $"urn:li:organization:{paginaId}";
        var cuentaUrn = $"urn:li:sponsoredAccount:{cuentaId}";
        var creados = new Dictionary<string, string>();

        var inicioSesion = await cliente.IniciarSesionAsync(credenciales, version, cancellationToken).ConfigureAwait(false);
        if (inicioSesion.Valor is not { } sesion)
        {
            return Rechazo("No se obtuvo el acceso a LinkedIn", inicioSesion.Motivo, creados);
        }

        // 1) Imágenes: no son visibles por sí solas, así que un rechazo aquí no deja nada a medias.
        var subidas = await Task.WhenAll(imagenes.Select(i => SubirImagenAsync(sesion, organizationUrn, i, cancellationToken))).ConfigureAwait(false);
        for (var i = 0; i < subidas.Length; i++)
        {
            if (subidas[i].Urn is null)
            {
                return Rechazo(subidas.Length == 1 ? "No se subió la imagen" : $"No se subió la imagen {i + 1}", subidas[i].Motivo, creados);
            }
        }

        var imageUrns = subidas.Select(s => s.Urn!).ToList();

        // Nombre autogenerado, como el CLR (camp_ddMMyyyy_HHmmss en UTC).
        var nombre = "camp_" + ahora.ToString("ddMMyyyy_HHmmss", CultureInfo.InvariantCulture);

        // 2) Formulario de lead gen (siempre nuevo).
        var formulario = await cliente.CrearFormularioAsync(
            sesion,
            new FormularioLinkedin(
                CuentaId: cuentaId,
                Nombre: $"{nombre} - Formulario",
                Locale: CatalogosLinkedin.LocaleTargeting,
                Titular: solicitud.FormHeadline,
                Descripcion: solicitud.FormDetalles,
                UrlPrivacidad: urlPrivacidad,
                AvisoLegal: solicitud.PrivacyPolicyTexto,
                MensajeConfirmacion: solicitud.FormMensajeConfirmacion,
                UrlDestino: urlDestino,
                PreguntasPredefinidas: predefinidas,
                PreguntasPersonalizadas: personalizadas),
            cancellationToken).ConfigureAwait(false);
        if (formulario.Valor is not { } formularioUrn)
        {
            return Rechazo("No se creó el formulario de lead gen", formulario.Motivo, creados);
        }

        creados["formulario"] = formularioUrn;

        // 3) Grupo de campañas, activo y con el presupuesto total.
        var grupo = await cliente.CrearGrupoCampanasAsync(
            sesion,
            new GrupoCampanasLinkedin(cuentaId, $"{nombre} - Grupo", "ACTIVE", totalPresupuesto, CatalogosLinkedin.Moneda, inicio, fin!.Value),
            cancellationToken).ConfigureAwait(false);
        if (grupo.Valor is not { } grupoUrn)
        {
            return Rechazo("No se creó el grupo de campañas", grupo.Motivo, creados);
        }

        creados["grupoCampanas"] = grupoUrn;

        // 4) Campaña en borrador; se activa al final.
        var campana = await cliente.CrearCampanaAsync(
            sesion,
            new CampanaLinkedin(
                CuentaId: cuentaId,
                GrupoUrn: grupoUrn,
                Nombre: nombre,
                Objetivo: CatalogosLinkedin.Objetivo,
                Tipo: CatalogosLinkedin.TipoCampana,
                TipoCosto: CatalogosLinkedin.TipoCosto,
                PresupuestoTotal: totalPresupuesto,
                PresupuestoDiario: diario,
                // Estimación del CLR: un doceavo del presupuesto diario.
                CostoUnitario: Math.Round(diario / 12, 2, MidpointRounding.ToZero),
                Moneda: CatalogosLinkedin.Moneda,
                Locale: CatalogosLinkedin.LocaleCampana,
                InicioUtc: inicio,
                FinUtc: fin.Value,
                ExpansionAudiencia: solicitud.ExpansionAudienciaHabilitada ?? false,
                SeleccionCreative: CatalogosLinkedin.SeleccionCreative,
                IntencionPolitica: CatalogosLinkedin.IntencionPolitica,
                Ubicaciones: [CatalogosLinkedin.GeoMexico],
                IdiomaInterfaz: CatalogosLinkedin.LocaleTargeting,
                SegmentacionJson: segmentacion),
            cancellationToken).ConfigureAwait(false);
        if (campana.Valor is not { } campaignUrn)
        {
            return Rechazo("No se creó la campaña", campana.Motivo, creados);
        }

        creados["campana"] = campaignUrn;
        var campanaId = campaignUrn[(campaignUrn.LastIndexOf(':') + 1)..];

        // 5) Post patrocinado con las imágenes.
        var post = await cliente.CrearPostAsync(
            sesion,
            new PostLinkedin(organizationUrn, cuentaUrn, solicitud.TextoAnuncio, imageUrns, urlDestino, CatalogosLinkedin.BotonLlamadaAccion, solicitud.TextoAlternativoImagen),
            cancellationToken).ConfigureAwait(false);
        if (post.Valor is not { } postUrn)
        {
            return Rechazo("No se creó el post patrocinado", post.Motivo, creados);
        }

        creados["post"] = postUrn;

        // 6) Creative que liga el post con la campaña y abre el formulario.
        var creative = await cliente.CrearCreativeAsync(
            sesion,
            new CreativeLinkedin(cuentaId, campaignUrn, postUrn, "ACTIVE", formularioUrn, CatalogosLinkedin.BotonLlamadaAccion),
            cancellationToken).ConfigureAwait(false);
        if (creative.Valor is not { } creativeUrn)
        {
            return Rechazo("No se creó el creative", creative.Motivo, creados);
        }

        creados["creative"] = creativeUrn;

        // 7) Activación (opcional).
        var estado = "DRAFT";
        if (solicitud.ActivarAlFinal ?? true)
        {
            var activacion = await cliente.CambiarEstadoCampanaAsync(sesion, cuentaId, campanaId, "ACTIVE", cancellationToken).ConfigureAwait(false);
            if (activacion.Valor is null)
            {
                return Rechazo("No se activó la campaña (quedó en borrador)", activacion.Motivo, creados);
            }

            estado = "ACTIVE";
        }

        return new OperacionLinkedinCorrecta<CrearPublicidadLinkedinResponse>(new CrearPublicidadLinkedinResponse(
            campanaId, campaignUrn, grupoUrn, formularioUrn, postUrn, creativeUrn, imageUrns, estado, diario, dias));
    }

    /// <summary>
    /// <c>PresupuestoTotal / días</c> redondeado a 2 decimales hacia abajo, para que el diario por los
    /// días nunca supere el total.
    /// </summary>
    public static decimal PresupuestoDiario(decimal total, int dias) => Math.Round(total / Math.Max(1, dias), 2, MidpointRounding.ToZero);

    private static string MotivoPresupuestoInsuficiente(decimal total, int dias, decimal diario, decimal minimo)
    {
        var ci = CultureInfo.InvariantCulture;
        var diasMaximos = (int)Math.Floor(total / minimo);
        var sugerencia = diasMaximos >= 1
            ? $"aumente el presupuesto total a {(minimo * dias).ToString("0.##", ci)} MXN o más, o reduzca la duración a {diasMaximos} día(s)"
            : $"aumente el presupuesto total a {minimo.ToString("0.##", ci)} MXN o más";
        return $"El presupuesto diario resultante ({diario.ToString("0.00", ci)} MXN durante {dias} día(s)) es menor que el mínimo de LinkedIn ({minimo.ToString("0.##", ci)} MXN): {sugerencia}.";
    }

    private sealed record ImagenSubida(string? Urn, string? Motivo);

    /// <summary>Sube la imagen y espera a que LinkedIn la procese (AVAILABLE) antes de usarla en el post.</summary>
    private async Task<ImagenSubida> SubirImagenAsync(SesionLinkedin sesion, string organizationUrn, byte[] contenido, CancellationToken cancellationToken)
    {
        var subida = await cliente.SubirImagenAsync(sesion, organizationUrn, contenido, cancellationToken).ConfigureAwait(false);
        if (subida.Valor is not { } urn)
        {
            return new ImagenSubida(null, subida.Motivo);
        }

        for (var intento = 1; intento <= IntentosEsperaImagen; intento++)
        {
            var estado = await cliente.ObtenerEstadoImagenAsync(sesion, urn, cancellationToken).ConfigureAwait(false);
            switch (estado.Valor)
            {
                case null:
                    return new ImagenSubida(null, estado.Motivo);
                case "AVAILABLE":
                    return new ImagenSubida(urn, null);
                case "PROCESSING_FAILED":
                    return new ImagenSubida(null, "LinkedIn no pudo procesar la imagen (PROCESSING_FAILED). Revise que sea un JPG, PNG o GIF válido.");
            }

            if (intento < IntentosEsperaImagen)
            {
                await Task.Delay(PausaEsperaImagen, reloj, cancellationToken).ConfigureAwait(false);
            }
        }

        var espera = (IntentosEsperaImagen - 1) * PausaEsperaImagen.TotalSeconds;
        return new ImagenSubida(null, $"LinkedIn no terminó de procesar la imagen en {espera:0} segundos. Intente de nuevo.");
    }

    private static OperacionLinkedinRechazada<CrearPublicidadLinkedinResponse> Rechazo(string paso, string? motivo, Dictionary<string, string> creados)
    {
        var mensaje = $"{paso}: {motivo ?? "LinkedIn no indicó el motivo."}";
        if (creados.Count == 0)
        {
            return new OperacionLinkedinRechazada<CrearPublicidadLinkedinResponse>(mensaje);
        }

        var lista = string.Join(", ", creados.Select(c => $"{NombreObjeto(c.Key)} {c.Value}"));
        return new OperacionLinkedinRechazada<CrearPublicidadLinkedinResponse>(
            $"{mensaje} Ya se habían creado en LinkedIn: {lista}. Revíselos en Campaign Manager.",
            new Dictionary<string, string>(creados));
    }

    private static string NombreObjeto(string clave) => clave switch
    {
        "formulario" => "formulario",
        "grupoCampanas" => "grupo de campañas",
        "campana" => "campaña",
        "post" => "post",
        "creative" => "creative",
        _ => clave,
    };

    /// <summary>
    /// Sin zona horaria la fecha se toma como UTC, igual que el CLR (<c>DateTimeKind.Utc</c> sobre el
    /// DATETIME de SQL Server); con zona horaria se convierte.
    /// </summary>
    private static DateTime EnUtc(DateTime fecha) => fecha.Kind switch
    {
        DateTimeKind.Local => fecha.ToUniversalTime(),
        DateTimeKind.Unspecified => DateTime.SpecifyKind(fecha, DateTimeKind.Utc),
        _ => fecha,
    };

    private static string Url(ErroresValidacionLinkedin errores, string campo, string? valor, string descripcion)
    {
        var url = errores.Requerido(campo, valor, $"No se indicó la URL de {descripcion}.");
        if (url.Length > 0 && !(Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"))
        {
            errores.Agregar(campo, $"La URL de {descripcion} '{url}' no es válida. Debe empezar por https://.");
        }

        return url;
    }

    private static List<byte[]> Imagenes(ErroresValidacionLinkedin errores, CrearPublicidadLinkedinRequest solicitud)
    {
        var imagenes = solicitud.Imagenes().ToList();
        if (imagenes.Count == 0)
        {
            errores.Agregar("imagen1", "Se requiere al menos una imagen (imagen1..imagen10): 1 para un anuncio de imagen, 2 a 10 para un carrusel.");
        }

        // El número de la imagen es el del campo (imagen3), aunque haya campos vacíos antes.
        var campos = new[] { solicitud.Imagen1, solicitud.Imagen2, solicitud.Imagen3, solicitud.Imagen4, solicitud.Imagen5, solicitud.Imagen6, solicitud.Imagen7, solicitud.Imagen8, solicitud.Imagen9, solicitud.Imagen10 };
        for (var i = 0; i < campos.Length; i++)
        {
            if (campos[i] is not { Length: > 0 } imagen)
            {
                continue;
            }

            var campo = $"imagen{i + 1}";
            if (imagen.Length > TamanoMaximoImagen)
            {
                errores.Agregar(campo, $"La imagen pesa {imagen.Length / 1024.0 / 1024.0:0.0} MB; el máximo es {TamanoMaximoImagen / 1024 / 1024} MB.");
            }

            if (!EsImagenAdmitida(imagen))
            {
                errores.Agregar(campo, "El archivo no es una imagen JPG, PNG o GIF.");
            }
        }

        return imagenes;
    }

    /// <summary>JPG, PNG o GIF según la firma del archivo: los formatos de los anuncios de imagen de LinkedIn.</summary>
    public static bool EsImagenAdmitida(ReadOnlySpan<byte> contenido) => contenido switch
    {
        [0xFF, 0xD8, 0xFF, ..] => true,
        [0x89, 0x50, 0x4E, 0x47, ..] => true,
        [0x47, 0x49, 0x46, 0x38, ..] => true,
        _ => false,
    };

    private static (List<PreguntaPredefinidaLinkedin> Predefinidas, List<string> Personalizadas) Preguntas(
        ErroresValidacionLinkedin errores, string? predefinidas, string? personalizadas)
    {
        var listaPredefinidas = new List<PreguntaPredefinidaLinkedin>();
        foreach (var campo in Separar(predefinidas).Select(c => c.ToUpperInvariant()).Distinct(StringComparer.Ordinal))
        {
            if (CatalogosLinkedin.PreguntasPredefinidas.TryGetValue(campo, out var texto))
            {
                listaPredefinidas.Add(new PreguntaPredefinidaLinkedin(campo, CatalogosLinkedin.NombrePregunta(campo), texto));
            }
            else
            {
                errores.Agregar("preguntasPredefinidas", $"La pregunta predefinida '{campo}' no existe en LinkedIn. Use claves como FIRST_NAME;LAST_NAME;EMAIL;PHONE_NUMBER.");
            }
        }

        var listaPersonalizadas = Separar(personalizadas).Distinct(StringComparer.Ordinal).ToList();

        var total = listaPredefinidas.Count + listaPersonalizadas.Count;
        if (total == 0 && !errores.HayErroresEn("preguntasPredefinidas"))
        {
            errores.Agregar("preguntasPredefinidas", "El formulario necesita al menos una pregunta (por ejemplo FIRST_NAME;LAST_NAME;EMAIL).");
        }
        else if (total > CatalogosLinkedin.MaximoPreguntas)
        {
            errores.Agregar("preguntasPredefinidas", $"El formulario tiene {total} preguntas; LinkedIn admite como máximo {CatalogosLinkedin.MaximoPreguntas} (predefinidas y personalizadas).");
        }

        return (listaPredefinidas, listaPersonalizadas);
    }

    private static string[] Separar(string? valores) =>
        (valores ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
