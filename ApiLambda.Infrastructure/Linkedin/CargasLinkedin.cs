using System.Globalization;
using System.Text.Json.Nodes;
using ApiLambda.Application.Abstracciones;

namespace ApiLambda.Infrastructure.Linkedin;

/// <summary>
/// Cuerpos JSON de la API de LinkedIn Marketing, con la misma forma que los de
/// <c>LinkedinAdsCoreService</c> del CLR (esquema 202509 en adelante).
/// </summary>
public static class CargasLinkedin
{
    private const string PrefijoFaceta = "urn:li:adTargetingFacet:";

    /// <summary><c>POST /images?action=initializeUpload</c>.</summary>
    public static JsonObject InicializarImagen(string organizationUrn) => new()
    {
        ["initializeUploadRequest"] = new JsonObject { ["owner"] = organizationUrn },
    };

    /// <summary><c>POST /leadForms</c>: preguntas, política de privacidad y botón «Visitar sitio web». Sin casillas de consentimiento.</summary>
    public static JsonObject Formulario(FormularioLinkedin formulario)
    {
        ArgumentNullException.ThrowIfNull(formulario);

        var partes = formulario.Locale.Split('_');
        var idioma = partes[0];
        var pais = partes.Length > 1 ? partes[1] : "MX";

        var preguntas = new JsonArray();
        foreach (var pregunta in formulario.PreguntasPredefinidas)
        {
            preguntas.Add(new JsonObject
            {
                ["question"] = Localizado(formulario.Locale, pregunta.Texto),
                ["name"] = pregunta.Nombre,
                ["questionDetails"] = new JsonObject { ["textQuestionDetails"] = new JsonObject() },
                ["predefinedField"] = pregunta.Campo,
            });
        }

        var indice = 1;
        foreach (var texto in formulario.PreguntasPersonalizadas)
        {
            preguntas.Add(new JsonObject
            {
                ["question"] = Localizado(formulario.Locale, texto),
                ["name"] = $"custom{indice++}",
                ["questionDetails"] = new JsonObject { ["textQuestionDetails"] = new JsonObject() },
            });
        }

        return new JsonObject
        {
            ["owner"] = new JsonObject { ["sponsoredAccount"] = $"urn:li:sponsoredAccount:{formulario.CuentaId}" },
            ["creationLocale"] = new JsonObject { ["country"] = pais, ["language"] = idioma },
            ["name"] = formulario.Nombre,
            ["state"] = "PUBLISHED",
            ["content"] = new JsonObject
            {
                ["questions"] = preguntas,
                ["headline"] = Localizado(formulario.Locale, formulario.Titular),
                ["description"] = Localizado(formulario.Locale, formulario.Descripcion),
                ["postSubmissionInfo"] = new JsonObject
                {
                    ["message"] = Localizado(formulario.Locale, formulario.MensajeConfirmacion),
                    ["callToAction"] = new JsonObject
                    {
                        ["callToActionTarget"] = new JsonObject { ["landingPageUrl"] = formulario.UrlDestino },
                        ["callToActionLabel"] = "VISIT_COMPANY_WEBSITE",
                    },
                },
                ["legalInfo"] = new JsonObject
                {
                    ["privacyPolicyUrl"] = formulario.UrlPrivacidad,
                    ["legalDisclaimer"] = Localizado(formulario.Locale, formulario.AvisoLegal),
                },
            },
        };
    }

    /// <summary><c>POST /adAccounts/{id}/adCampaignGroups</c>.</summary>
    public static JsonObject GrupoCampanas(GrupoCampanasLinkedin grupo)
    {
        ArgumentNullException.ThrowIfNull(grupo);

        var carga = new JsonObject
        {
            ["account"] = $"urn:li:sponsoredAccount:{grupo.CuentaId}",
            ["name"] = grupo.Nombre,
            ["status"] = grupo.Estado,
            ["runSchedule"] = Calendario(grupo.InicioUtc, grupo.FinUtc),
        };
        if (grupo.PresupuestoTotal > 0)
        {
            carga["totalBudget"] = Monto(grupo.PresupuestoTotal, grupo.Moneda);
        }

        return carga;
    }

    /// <summary>
    /// <c>POST /adAccounts/{id}/adCampaigns</c>, en borrador. <c>targetingCriteria</c> = ubicaciones AND
    /// idioma de interfaz AND los grupos de la audiencia; el <c>exclude</c> de la audiencia se conserva.
    /// </summary>
    public static JsonObject Campana(CampanaLinkedin campana)
    {
        ArgumentNullException.ThrowIfNull(campana);

        var locale = campana.Locale.Split('_');
        return new JsonObject
        {
            ["account"] = $"urn:li:sponsoredAccount:{campana.CuentaId}",
            ["campaignGroup"] = campana.GrupoUrn,
            ["name"] = campana.Nombre,
            ["type"] = campana.Tipo,
            ["costType"] = campana.TipoCosto,
            ["objectiveType"] = campana.Objetivo,
            ["status"] = "DRAFT",
            ["runSchedule"] = Calendario(campana.InicioUtc, campana.FinUtc),
            // Obligatorios desde el esquema 202509.
            ["offsiteDeliveryEnabled"] = false,
            ["audienceExpansionEnabled"] = campana.ExpansionAudiencia,
            ["politicalIntent"] = campana.IntencionPolitica,
            ["creativeSelection"] = campana.SeleccionCreative,
            ["dailyBudget"] = Monto(campana.PresupuestoDiario, campana.Moneda),
            ["totalBudget"] = Monto(campana.PresupuestoTotal, campana.Moneda),
            ["unitCost"] = Monto(campana.CostoUnitario, campana.Moneda),
            ["locale"] = new JsonObject { ["country"] = locale.Length > 1 ? locale[1] : "MX", ["language"] = locale[0] },
            ["targetingCriteria"] = Segmentacion(campana),
        };
    }

    /// <summary>
    /// <c>POST /posts</c>: 1 imagen → tarjeta de enlace (<c>content.article</c>, como Campaign Manager);
    /// 2–10 → carrusel (<c>content.carousel</c>). <c>dscAdAccount</c> es obligatorio para Direct Sponsored Content.
    /// </summary>
    public static JsonObject Post(PostLinkedin post)
    {
        ArgumentNullException.ThrowIfNull(post);

        var texto = post.TextoAlternativo ?? string.Empty;
        JsonObject contenido;
        if (post.Imagenes.Count == 1)
        {
            contenido = new JsonObject
            {
                ["article"] = new JsonObject
                {
                    ["source"] = post.UrlDestino,
                    ["thumbnail"] = post.Imagenes[0],
                    ["title"] = texto,
                    ["thumbnailAltText"] = texto,
                },
            };
        }
        else
        {
            var tarjetas = new JsonArray();
            foreach (var imagen in post.Imagenes)
            {
                tarjetas.Add(new JsonObject
                {
                    ["media"] = new JsonObject { ["id"] = imagen, ["title"] = texto },
                    ["landingPage"] = post.UrlDestino,
                });
            }

            contenido = new JsonObject { ["carousel"] = new JsonObject { ["cards"] = tarjetas } };
        }

        var carga = new JsonObject
        {
            ["author"] = post.OrganizationUrn,
            ["commentary"] = post.Texto ?? string.Empty,
            ["visibility"] = "PUBLIC",
            ["lifecycleState"] = "PUBLISHED",
            ["isReshareDisabledByAuthor"] = true,
            ["distribution"] = new JsonObject
            {
                ["feedDistribution"] = "NONE",
                ["targetEntities"] = new JsonArray(),
                ["thirdPartyDistributionChannels"] = new JsonArray(),
            },
            ["content"] = contenido,
            ["adContext"] = new JsonObject { ["dscStatus"] = "ACTIVE", ["dscAdAccount"] = post.CuentaUrn },
            ["contentLandingPage"] = post.UrlDestino,
        };

        // Tarjeta de enlace: Campaign Manager también guarda el botón en el post.
        if (post.Imagenes.Count == 1)
        {
            carga["contentCallToActionLabel"] = post.BotonLlamadaAccion;
        }

        return carga;
    }

    /// <summary><c>POST /adAccounts/{id}/creatives</c> con <c>leadgenCallToAction</c> hacia el formulario.</summary>
    public static JsonObject Creative(CreativeLinkedin creative)
    {
        ArgumentNullException.ThrowIfNull(creative);

        return new JsonObject
        {
            ["campaign"] = creative.CampaignUrn,
            ["content"] = new JsonObject { ["reference"] = creative.PostUrn },
            ["intendedStatus"] = creative.Estado,
            ["leadgenCallToAction"] = new JsonObject
            {
                ["destination"] = creative.FormularioUrn,
                ["label"] = creative.BotonLlamadaAccion,
            },
        };
    }

    /// <summary>Rest.li PARTIAL_UPDATE: <c>{"patch":{"$set":{campo:valor}}}</c>.</summary>
    public static JsonObject Parche(string campo, string valor) => new()
    {
        ["patch"] = new JsonObject { ["$set"] = new JsonObject { [campo] = valor } },
    };

    private static JsonObject Segmentacion(CampanaLinkedin campana)
    {
        var ubicaciones = new JsonArray();
        foreach (var ubicacion in campana.Ubicaciones)
        {
            ubicaciones.Add(ubicacion);
        }

        // interfaceLocales es obligatorio: si falta, LinkedIn lo deriva del locale de la campaña (es_MX) y lo rechaza.
        var grupos = new JsonArray
        {
            new JsonObject { ["or"] = new JsonObject { [PrefijoFaceta + "locations"] = ubicaciones } },
            new JsonObject { ["or"] = new JsonObject { [PrefijoFaceta + "interfaceLocales"] = new JsonArray($"urn:li:locale:{campana.IdiomaInterfaz}") } },
        };

        JsonNode? exclusion = null;
        if (campana.SegmentacionJson is not null && JsonNode.Parse(campana.SegmentacionJson) is JsonObject audiencia)
        {
            if (audiencia["include"]?["and"] is JsonArray gruposAudiencia)
            {
                foreach (var grupo in gruposAudiencia)
                {
                    grupos.Add(grupo?.DeepClone());
                }
            }

            exclusion = audiencia["exclude"]?.DeepClone();
        }

        var segmentacion = new JsonObject { ["include"] = new JsonObject { ["and"] = grupos } };
        if (exclusion is not null)
        {
            segmentacion["exclude"] = exclusion;
        }

        return segmentacion;
    }

    private static JsonObject Localizado(string locale, string? texto) => new()
    {
        ["localized"] = new JsonObject { [locale] = texto ?? string.Empty },
    };

    private static JsonObject Calendario(DateTime inicioUtc, DateTime finUtc) => new()
    {
        ["start"] = new DateTimeOffset(DateTime.SpecifyKind(inicioUtc, DateTimeKind.Utc)).ToUnixTimeMilliseconds(),
        ["end"] = new DateTimeOffset(DateTime.SpecifyKind(finUtc, DateTimeKind.Utc)).ToUnixTimeMilliseconds(),
    };

    // LinkedIn recibe el monto como texto con punto decimal.
    private static JsonObject Monto(decimal monto, string moneda) => new()
    {
        ["amount"] = monto.ToString("0.##", CultureInfo.InvariantCulture),
        ["currencyCode"] = moneda,
    };
}
