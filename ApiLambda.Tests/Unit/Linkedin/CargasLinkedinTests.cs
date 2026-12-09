using ApiLambda.Application.Abstracciones;
using ApiLambda.Infrastructure.Linkedin;

namespace ApiLambda.Tests.Unit.Linkedin;

public sealed class CargasLinkedinTests
{
    [Fact]
    public void Campana_ConAudiencia_AgregaMexicoEIdiomaComoGruposAndYConservaLaExclusion()
    {
        var campana = Campana() with
        {
            SegmentacionJson = """{"include":{"and":[{"or":{"urn:li:adTargetingFacet:industries":["urn:li:industry:4"]}}]},"exclude":{"or":{"urn:li:adTargetingFacet:seniorities":["urn:li:seniority:1"]}}}""",
        };

        var carga = CargasLinkedin.Campana(campana).ToJsonString();

        Assert.Equal(
            """
            {"account":"urn:li:sponsoredAccount:512345678","campaignGroup":"urn:li:sponsoredCampaignGroup:700","name":"camp_1","type":"SPONSORED_UPDATES","costType":"CPC","objectiveType":"LEAD_GENERATION","status":"DRAFT","runSchedule":{"start":1764547200000,"end":1767139200000},"offsiteDeliveryEnabled":false,"audienceExpansionEnabled":false,"politicalIntent":"NOT_POLITICAL","creativeSelection":"OPTIMIZED","dailyBudget":{"amount":"250","currencyCode":"MXN"},"totalBudget":{"amount":"7500","currencyCode":"MXN"},"unitCost":{"amount":"20.83","currencyCode":"MXN"},"locale":{"country":"MX","language":"es"},"targetingCriteria":{"include":{"and":[{"or":{"urn:li:adTargetingFacet:locations":["urn:li:geo:103323778"]}},{"or":{"urn:li:adTargetingFacet:interfaceLocales":["urn:li:locale:es_ES"]}},{"or":{"urn:li:adTargetingFacet:industries":["urn:li:industry:4"]}}]},"exclude":{"or":{"urn:li:adTargetingFacet:seniorities":["urn:li:seniority:1"]}}}}
            """,
            carga);
    }

    [Fact]
    public void Campana_SinAudiencia_SoloSegmentaMexicoEIdioma()
    {
        var segmentacion = CargasLinkedin.Campana(Campana())["targetingCriteria"]!.ToJsonString();

        Assert.Equal(
            """{"include":{"and":[{"or":{"urn:li:adTargetingFacet:locations":["urn:li:geo:103323778"]}},{"or":{"urn:li:adTargetingFacet:interfaceLocales":["urn:li:locale:es_ES"]}}]}}""",
            segmentacion);
    }

    [Fact]
    public void Formulario_PreguntasPredefinidasYPersonalizadas_LasNumeraEnOrden()
    {
        var formulario = new FormularioLinkedin(
            "512345678", "F", "es_ES", "Titular", null, "https://a.mx/privacidad", "Aviso", "Gracias", "https://a.mx",
            [new PreguntaPredefinidaLinkedin("EMAIL", "emailAddress", "Correo electrónico")],
            ["¿Producto?", "¿Ciudad?"]);

        var carga = CargasLinkedin.Formulario(formulario);

        Assert.Equal("""{"sponsoredAccount":"urn:li:sponsoredAccount:512345678"}""", carga["owner"]!.ToJsonString());
        Assert.Equal("""{"country":"ES","language":"es"}""", carga["creationLocale"]!.ToJsonString());
        var preguntas = carga["content"]!["questions"]!.AsArray();
        Assert.Equal(["emailAddress", "custom1", "custom2"], preguntas.Select(p => p!["name"]!.GetValue<string>()));
        Assert.Equal("EMAIL", preguntas[0]!["predefinedField"]!.GetValue<string>());
        Assert.Null(preguntas[1]!["predefinedField"]);
        Assert.Equal("¿Producto?", preguntas[1]!["question"]!["localized"]!["es_ES"]!.GetValue<string>());
        Assert.Equal(string.Empty, carga["content"]!["description"]!["localized"]!["es_ES"]!.GetValue<string>());
        Assert.Equal("https://a.mx/privacidad", carga["content"]!["legalInfo"]!["privacyPolicyUrl"]!.GetValue<string>());
        Assert.Equal("https://a.mx", carga["content"]!["postSubmissionInfo"]!["callToAction"]!["callToActionTarget"]!["landingPageUrl"]!.GetValue<string>());
    }

    [Fact]
    public void Post_UnaImagen_EsTarjetaDeEnlaceConBoton()
    {
        var carga = CargasLinkedin.Post(Post(["urn:li:image:I1"]));

        Assert.Equal(
            """{"article":{"source":"https://a.mx","thumbnail":"urn:li:image:I1","title":"Alt","thumbnailAltText":"Alt"}}""",
            carga["content"]!.ToJsonString());
        Assert.Equal("LEARN_MORE", carga["contentCallToActionLabel"]!.GetValue<string>());
        Assert.Equal("""{"dscStatus":"ACTIVE","dscAdAccount":"urn:li:sponsoredAccount:2"}""", carga["adContext"]!.ToJsonString());
    }

    [Fact]
    public void Post_VariasImagenes_EsCarruselSinBoton()
    {
        var carga = CargasLinkedin.Post(Post(["urn:li:image:I1", "urn:li:image:I2"]));

        Assert.Equal(
            """{"carousel":{"cards":[{"media":{"id":"urn:li:image:I1","title":"Alt"},"landingPage":"https://a.mx"},{"media":{"id":"urn:li:image:I2","title":"Alt"},"landingPage":"https://a.mx"}]}}""",
            carga["content"]!.ToJsonString());
        Assert.Null(carga["contentCallToActionLabel"]);
    }

    [Fact]
    public void Creative_LigaElPostConElFormulario()
    {
        var carga = CargasLinkedin.Creative(new CreativeLinkedin("1", "urn:li:sponsoredCampaign:9", "urn:li:share:5", "ACTIVE", "urn:li:adForm:1", "LEARN_MORE"));

        Assert.Equal(
            """{"campaign":"urn:li:sponsoredCampaign:9","content":{"reference":"urn:li:share:5"},"intendedStatus":"ACTIVE","leadgenCallToAction":{"destination":"urn:li:adForm:1","label":"LEARN_MORE"}}""",
            carga.ToJsonString());
    }

    [Fact]
    public void GrupoCampanas_PresupuestoConDecimales_LoEnviaComoTextoConPunto()
    {
        var grupo = new GrupoCampanasLinkedin("1", "G", "ACTIVE", 1234.5m, "MXN", new DateTime(2025, 12, 1, 0, 0, 0, DateTimeKind.Utc), new DateTime(2025, 12, 31, 0, 0, 0, DateTimeKind.Utc));

        var carga = CargasLinkedin.GrupoCampanas(grupo);

        Assert.Equal("""{"amount":"1234.5","currencyCode":"MXN"}""", carga["totalBudget"]!.ToJsonString());
    }

    public static CampanaLinkedin Campana() => new(
        CuentaId: "512345678",
        GrupoUrn: "urn:li:sponsoredCampaignGroup:700",
        Nombre: "camp_1",
        Objetivo: "LEAD_GENERATION",
        Tipo: "SPONSORED_UPDATES",
        TipoCosto: "CPC",
        PresupuestoTotal: 7500m,
        PresupuestoDiario: 250m,
        CostoUnitario: 20.83m,
        Moneda: "MXN",
        Locale: "es_MX",
        InicioUtc: new DateTime(2025, 12, 1, 0, 0, 0, DateTimeKind.Utc),
        FinUtc: new DateTime(2025, 12, 31, 0, 0, 0, DateTimeKind.Utc),
        ExpansionAudiencia: false,
        SeleccionCreative: "OPTIMIZED",
        IntencionPolitica: "NOT_POLITICAL",
        Ubicaciones: ["urn:li:geo:103323778"],
        IdiomaInterfaz: "es_ES",
        SegmentacionJson: null);

    private static PostLinkedin Post(IReadOnlyList<string> imagenes) =>
        new("urn:li:organization:1", "urn:li:sponsoredAccount:2", "Texto", imagenes, "https://a.mx", "LEARN_MORE", "Alt");
}
