using System.Text.Json.Nodes;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Infrastructure.Meta;

namespace ApiLambda.Tests.Unit.Meta;

public sealed class CargasMetaTests
{
    [Fact]
    public void Formulario_ConAgradecimiento_GeneraElCuerpoDelClr()
    {
        var cuerpo = CargasMeta.Formulario(new FormularioMeta("721", "Lead_1", ["FULL_NAME", "EMAIL"], "https://a.mx/privacidad", "https://a.mx/", "¡Gracias!", "Te llamamos", "Ver sitio"));

        AssertJson(
            """
            {"name":"Lead_1","locale":"ES_LA","follow_up_action_url":"https://a.mx/",
             "questions":[{"type":"FULL_NAME"},{"type":"EMAIL"}],
             "privacy_policy":{"url":"https://a.mx/privacidad","link_text":"Política de Privacidad"},
             "thank_you_page":{"button_type":"VIEW_WEBSITE","website_url":"https://a.mx/","title":"¡Gracias!","body":"Te llamamos","button_text":"Ver sitio"}}
            """,
            cuerpo);
    }

    [Fact]
    public void Formulario_SinTextosDeAgradecimiento_LosOmite()
    {
        var cuerpo = CargasMeta.Formulario(new FormularioMeta("721", "Lead_1", ["EMAIL"], "https://a.mx/p", "https://a.mx/", null, null, null));

        AssertJson("""{"button_type":"VIEW_WEBSITE","website_url":"https://a.mx/"}""", cuerpo["thank_you_page"]!);
    }

    [Fact]
    public void Campana_ConFechas_GeneraObjetivoDeClientesPotenciales()
    {
        AssertJson(
            """
            {"name":"C_1","objective":"OUTCOME_LEADS","buying_type":"AUCTION","status":"ACTIVE","special_ad_categories":[],
             "is_adset_budget_sharing_enabled":false,"start_time":"2025-12-23T00:00:00-0600","stop_time":"2025-12-24T23:59:00-0600"}
            """,
            CargasMeta.Campana(new CampanaMeta("131", "C_1", "2025-12-23T00:00:00-0600", "2025-12-24T23:59:00-0600")));
    }

    [Fact]
    public void Campana_SinFechas_LasOmite()
    {
        var cuerpo = CargasMeta.Campana(new CampanaMeta("131", "C_1", null, null));

        Assert.False(cuerpo.ContainsKey("start_time"));
        Assert.False(cuerpo.ContainsKey("stop_time"));
    }

    [Fact]
    public void Conjunto_SegmentacionCompleta_GeneraElCuerpoDelClr()
    {
        var cuerpo = CargasMeta.Conjunto(Conjunto() with
        {
            Generos = [1, 2],
            Idiomas = [1002],
            Intereses = ["6003"],
            Comportamientos = ["6015"],
            Inicio = "2025-12-23T00:00:00-0600",
        });

        AssertJson(
            """
            {"name":"S_1","campaign_id":"200","daily_budget":10000,"billing_event":"IMPRESSIONS","optimization_goal":"LEAD_GENERATION",
             "destination_type":"ON_AD","bid_strategy":"LOWEST_COST_WITH_BID_CAP","bid_amount":500,"promoted_object":{"page_id":"721"},
             "targeting":{"geo_locations":{"countries":["MX"]},
                          "targeting_automation":{"advantage_audience":0,"individual_setting":{"age":0,"geo":1,"gender":1}},
                          "age_min":18,"age_max":50,"publisher_platforms":["facebook","instagram"],
                          "genders":[1,2],"locales":[1002],"flexible_spec":[{"interests":[{"id":"6003"}]},{"behaviors":[{"id":"6015"}]}]},
             "status":"ACTIVE","start_time":"2025-12-23T00:00:00-0600"}
            """,
            cuerpo);
    }

    [Fact]
    public void Conjunto_SinSegmentacionOpcional_OmiteGenerosIdiomasYFlexibleSpec()
    {
        var segmentacion = CargasMeta.Conjunto(Conjunto())["targeting"]!.AsObject();

        Assert.False(segmentacion.ContainsKey("genders"));
        Assert.False(segmentacion.ContainsKey("locales"));
        Assert.False(segmentacion.ContainsKey("flexible_spec"));
    }

    [Fact]
    public void Conjunto_ConCiudades_UsaClavesDeCiudad()
    {
        var cuerpo = CargasMeta.Conjunto(Conjunto() with { Paises = [], Ciudades = ["2673660"] });

        AssertJson("""{"cities":[{"key":"2673660"}]}""", cuerpo["targeting"]!["geo_locations"]!);
    }

    [Fact]
    public void Conjunto_ConRegiones_UsaClavesDeRegion()
    {
        var cuerpo = CargasMeta.Conjunto(Conjunto() with { Paises = [], Regiones = ["3886"] });

        AssertJson("""{"regions":[{"key":"3886"}]}""", cuerpo["targeting"]!["geo_locations"]!);
    }

    [Fact]
    public void Creativo_ConInstagram_EnlazaElFormularioYLaImagen()
    {
        var cuerpo = CargasMeta.Creativo(new CreativoMeta("131", "721", "Anuncio_1", "Anuncio", "Ofertas", "https://fb.com/pagina", "https://a.mx/", "hash", "100", "178"));

        AssertJson(
            """
            {"name":"Anuncio_1","object_story_spec":{"page_id":"721","instagram_user_id":"178",
             "link_data":{"message":"Ofertas","name":"Anuncio","description":"Ofertas","link":"https://fb.com/pagina",
                          "call_to_action":{"type":"LEARN_MORE","value":{"link":"https://a.mx/","lead_gen_form_id":"100"}},
                          "image_hash":"hash"}}}
            """,
            cuerpo);
    }

    [Fact]
    public void Anuncio_EnPausa_EnlazaConjuntoYCreativo()
    {
        AssertJson(
            """{"name":"A_1","adset_id":"300","creative":{"creative_id":"400"},"status":"PAUSED"}""",
            CargasMeta.Anuncio(new AnuncioMeta("131", "A_1", "300", "400", "PAUSED")));
    }

    private static ConjuntoAnunciosMeta Conjunto() => new(
        CuentaPublicitariaId: "131",
        PaginaId: "721",
        CampanaId: "200",
        Nombre: "S_1",
        PresupuestoDiario: 10000,
        Puja: 500,
        Inicio: null,
        Fin: null,
        Paises: ["MX"],
        Regiones: [],
        Ciudades: [],
        Plataformas: ["facebook", "instagram"],
        Generos: [],
        Idiomas: [],
        Intereses: [],
        Comportamientos: [],
        EdadMinima: 18,
        EdadMaxima: 50);

    private static void AssertJson(string esperado, JsonNode actual) =>
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(esperado), actual), $"JSON distinto:{Environment.NewLine}{actual.ToJsonString()}");
}
