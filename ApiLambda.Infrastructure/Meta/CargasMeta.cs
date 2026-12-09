using System.Text.Json.Nodes;
using ApiLambda.Application.Abstracciones;

namespace ApiLambda.Infrastructure.Meta;

/// <summary>
/// Cuerpos JSON de la Graph API de Meta con los valores fijos de <c>MetaFacebookService</c>
/// (objetivo de clientes potenciales, puja con tope, botón «Más información»…).
/// </summary>
public static class CargasMeta
{
    /// <summary>Cuerpo de <c>POST /{pageId}/leadgen_forms</c> (CLR: <c>CreateInstantFormAsync</c>).</summary>
    public static JsonObject Formulario(FormularioMeta formulario)
    {
        ArgumentNullException.ThrowIfNull(formulario);

        // Los textos de agradecimiento vacíos se omiten para que Meta use los suyos; el CLR enviaba "".
        var agradecimiento = new JsonObject
        {
            ["button_type"] = "VIEW_WEBSITE",
            ["website_url"] = formulario.UrlSitio,
        };
        AgregarSiHay(agradecimiento, "title", formulario.TituloAgradecimiento);
        AgregarSiHay(agradecimiento, "body", formulario.Agradecimiento);
        AgregarSiHay(agradecimiento, "button_text", formulario.BotonAgradecimiento);

        return new JsonObject
        {
            ["name"] = formulario.Nombre,
            ["locale"] = "ES_LA",
            ["follow_up_action_url"] = formulario.UrlSitio,
            ["questions"] = new JsonArray([.. formulario.Preguntas.Select(p => new JsonObject { ["type"] = p })]),
            ["privacy_policy"] = new JsonObject { ["url"] = formulario.UrlPrivacidad, ["link_text"] = "Política de Privacidad" },
            ["thank_you_page"] = agradecimiento,
        };
    }

    /// <summary>Cuerpo de <c>POST /act_{cuenta}/campaigns</c> (CLR: <c>CreateCampaignAsync</c>).</summary>
    public static JsonObject Campana(CampanaMeta campana)
    {
        ArgumentNullException.ThrowIfNull(campana);

        var cuerpo = new JsonObject
        {
            ["name"] = campana.Nombre,
            ["objective"] = "OUTCOME_LEADS",
            ["buying_type"] = "AUCTION",
            ["status"] = "ACTIVE",
            ["special_ad_categories"] = new JsonArray(),
            ["is_adset_budget_sharing_enabled"] = false,
        };
        AgregarSiHay(cuerpo, "start_time", campana.Inicio);
        AgregarSiHay(cuerpo, "stop_time", campana.Fin);
        return cuerpo;
    }

    /// <summary>Cuerpo de <c>POST /act_{cuenta}/adsets</c> con la segmentación (CLR: <c>CreateAdSetAsync</c>).</summary>
    public static JsonObject Conjunto(ConjuntoAnunciosMeta conjunto)
    {
        ArgumentNullException.ThrowIfNull(conjunto);

        var ubicacion = new JsonObject();
        if (conjunto.Ciudades.Count > 0)
        {
            ubicacion["cities"] = Claves(conjunto.Ciudades, "key");
        }
        else if (conjunto.Regiones.Count > 0)
        {
            ubicacion["regions"] = Claves(conjunto.Regiones, "key");
        }
        else
        {
            ubicacion["countries"] = new JsonArray([.. conjunto.Paises.Select(p => JsonValue.Create(p))]);
        }

        var segmentacion = new JsonObject
        {
            ["geo_locations"] = ubicacion,
            ["targeting_automation"] = new JsonObject
            {
                ["advantage_audience"] = 0,
                ["individual_setting"] = new JsonObject { ["age"] = 0, ["geo"] = 1, ["gender"] = 1 },
            },
            ["age_min"] = conjunto.EdadMinima,
            ["age_max"] = conjunto.EdadMaxima,
            ["publisher_platforms"] = new JsonArray([.. conjunto.Plataformas.Select(p => JsonValue.Create(p))]),
        };

        if (conjunto.Generos.Count > 0)
        {
            segmentacion["genders"] = new JsonArray([.. conjunto.Generos.Select(g => JsonValue.Create(g))]);
        }

        if (conjunto.Idiomas.Count > 0)
        {
            segmentacion["locales"] = new JsonArray([.. conjunto.Idiomas.Select(i => JsonValue.Create(i))]);
        }

        var flexible = new JsonArray();
        if (conjunto.Intereses.Count > 0)
        {
            flexible.Add(new JsonObject { ["interests"] = Claves(conjunto.Intereses, "id") });
        }

        if (conjunto.Comportamientos.Count > 0)
        {
            flexible.Add(new JsonObject { ["behaviors"] = Claves(conjunto.Comportamientos, "id") });
        }

        if (flexible.Count > 0)
        {
            segmentacion["flexible_spec"] = flexible;
        }

        var cuerpo = new JsonObject
        {
            ["name"] = conjunto.Nombre,
            ["campaign_id"] = conjunto.CampanaId,
            ["daily_budget"] = conjunto.PresupuestoDiario,
            ["billing_event"] = "IMPRESSIONS",
            ["optimization_goal"] = "LEAD_GENERATION",
            ["destination_type"] = "ON_AD",
            ["bid_strategy"] = "LOWEST_COST_WITH_BID_CAP",
            ["bid_amount"] = conjunto.Puja,
            ["promoted_object"] = new JsonObject { ["page_id"] = conjunto.PaginaId },
            ["targeting"] = segmentacion,
            ["status"] = "ACTIVE",
        };
        AgregarSiHay(cuerpo, "start_time", conjunto.Inicio);
        AgregarSiHay(cuerpo, "end_time", conjunto.Fin);
        return cuerpo;
    }

    /// <summary>Cuerpo de <c>POST /act_{cuenta}/adcreatives</c> (CLR: <c>CreateAdCreativeAsync</c>).</summary>
    public static JsonObject Creativo(CreativoMeta creativo)
    {
        ArgumentNullException.ThrowIfNull(creativo);

        var historia = new JsonObject { ["page_id"] = creativo.PaginaId };
        AgregarSiHay(historia, "instagram_user_id", creativo.InstagramActorId);
        historia["link_data"] = new JsonObject
        {
            ["message"] = creativo.Mensaje,
            ["name"] = creativo.Titulo,
            ["description"] = creativo.Mensaje,
            ["link"] = creativo.UrlPagina,
            ["call_to_action"] = new JsonObject
            {
                ["type"] = "LEARN_MORE",
                ["value"] = new JsonObject { ["link"] = creativo.UrlSitio, ["lead_gen_form_id"] = creativo.FormularioId },
            },
            ["image_hash"] = creativo.ImagenHash,
        };

        return new JsonObject { ["name"] = creativo.Nombre, ["object_story_spec"] = historia };
    }

    /// <summary>Cuerpo de <c>POST /act_{cuenta}/ads</c> (CLR: <c>CreateAdAsync</c>).</summary>
    public static JsonObject Anuncio(AnuncioMeta anuncio)
    {
        ArgumentNullException.ThrowIfNull(anuncio);

        return new JsonObject
        {
            ["name"] = anuncio.Nombre,
            ["adset_id"] = anuncio.ConjuntoId,
            ["creative"] = new JsonObject { ["creative_id"] = anuncio.CreativoId },
            ["status"] = anuncio.Estatus,
        };
    }

    private static JsonArray Claves(IEnumerable<string> valores, string propiedad) =>
        new([.. valores.Select(v => new JsonObject { [propiedad] = v })]);

    private static void AgregarSiHay(JsonObject objeto, string propiedad, string? valor)
    {
        if (!string.IsNullOrWhiteSpace(valor))
        {
            objeto[propiedad] = valor;
        }
    }
}
