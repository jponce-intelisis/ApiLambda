using ApiLambda.Application.Linkedin;

namespace ApiLambda.Tests.Unit.Linkedin;

public sealed class CatalogosLinkedinTests
{
    [Theory]
    [InlineData("512345678", "sponsoredAccount", "512345678")]
    [InlineData(" urn:li:sponsoredAccount:512345678 ", "sponsoredAccount", "512345678")]
    [InlineData("urn:li:sponsoredCampaign:1", "sponsoredAccount", null)]
    [InlineData("123/../456", "sponsoredAccount", null)]
    [InlineData("12345678901234567890", "sponsoredAccount", null)]
    [InlineData("", "organization", null)]
    public void ExtraerId_Valor_AceptaSoloDigitosOElUrnDelTipo(string valor, string tipo, string? esperado) =>
        Assert.Equal(esperado, CatalogosLinkedin.ExtraerId(valor, tipo));

    [Theory]
    [InlineData("202610", true)]
    [InlineData("202610.01", true)]
    [InlineData("2026-10", false)]
    [InlineData("20261", false)]
    public void EsVersionValida_Version_AceptaAaaammOAaaammRr(string version, bool esperado) =>
        Assert.Equal(esperado, CatalogosLinkedin.EsVersionValida(version));

    [Theory]
    [InlineData("EMAIL", "emailAddress")]
    [InlineData("FIRST_NAME", "firstName")]
    [InlineData("LINKEDIN_PROFILE_LINK", "linkedinProfileLink")]
    public void NombrePregunta_Campo_LoConvierteACamelCase(string campo, string esperado) =>
        Assert.Equal(esperado, CatalogosLinkedin.NombrePregunta(campo));

    [Theory]
    [InlineData("""{"include":{"and":[{"or":{"urn:li:adTargetingFacet:industries":["urn:li:industry:4"]}}]}}""", null)]
    [InlineData("""{"exclude":{"or":{"urn:li:adTargetingFacet:seniorities":["urn:li:seniority:1"]}}}""", null)]
    [InlineData("""{"incluir":{}}""", "propiedad 'incluir' no admitida")]
    [InlineData("""{"include":{"or":{}}}""", "include debe tener la forma")]
    [InlineData("""{"include":{"and":[{"or":{"industries":["urn:li:industry:4"]}}]}}""", "include.and: 'industries' no es una faceta")]
    [InlineData("""{"include":{"and":[{"or":{"urn:li:adTargetingFacet:interfaceLocales":["urn:li:locale:es_ES"]}}]}}""", "la agrega el backend")]
    [InlineData("""{"include":{"and":[{"or":{"urn:li:adTargetingFacet:industries":[]}}]}}""", "debe ser un arreglo no vacío")]
    [InlineData("""{"exclude":{"or":{"urn:li:adTargetingFacet:industries":[4]}}}""", "no es un URN")]
    [InlineData("""{"include":""", "no es un objeto JSON válido")]
    public void ValidarSegmentacion_Json_ValidaLaFormaDelClr(string json, string? error)
    {
        var resultado = CatalogosLinkedin.ValidarSegmentacion(json, out var motivo);

        if (error is null)
        {
            Assert.NotNull(resultado);
            Assert.Null(motivo);
        }
        else
        {
            Assert.Null(resultado);
            Assert.Contains(error, motivo, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TraducirEntrega_SinEstadosDeEntrega_ResumeSegunElEstado()
    {
        Assert.Equal("Publicándose", CatalogosLinkedin.TraducirEntrega("ACTIVE", []));
        Assert.Equal("No se publica (Borrador)", CatalogosLinkedin.TraducirEntrega("DRAFT", null));
        Assert.Equal("NUEVO_HOLD", CatalogosLinkedin.TraducirEntrega("ACTIVE", ["NUEVO_HOLD", "NUEVO_HOLD"]));
    }
}
