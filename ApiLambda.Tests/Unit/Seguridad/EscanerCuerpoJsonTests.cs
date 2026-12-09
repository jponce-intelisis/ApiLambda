using System.Text;
using ApiLambda.Api.Seguridad;

namespace ApiLambda.Tests.Unit.Seguridad;

public sealed class EscanerCuerpoJsonTests
{
    private static readonly CredencialesCifradasMetadata Metadata = new(["accountSid", "authToken"]);

    [Fact]
    public async Task LeerAsync_ObjetoConCredentials_DevuelveElTextoYLaPosicionDeLaLlave()
    {
        var propiedades = await LeerAsync("""  {"to":"+52","credentials":"AbC=","media":[1,{"a":[2]}],"n":null}""");

        Assert.True(propiedades.EsObjeto);
        Assert.Equal(2, propiedades.InicioObjeto);
        Assert.Equal(1, propiedades.AparicionesCredenciales);
        Assert.Equal("AbC=", propiedades.Credenciales);
        Assert.Empty(propiedades.CamposEnClaro);
    }

    [Fact]
    public async Task LeerAsync_CamposDeCredencialesEnClaro_LosDetectaSinDistinguirMayusculas()
    {
        var propiedades = await LeerAsync("""{"AuthToken":"x","to":"1","accountsid":{"anidado":true}}""");

        Assert.Equal(["AuthToken", "accountsid"], propiedades.CamposEnClaro);
        Assert.Equal(0, propiedades.AparicionesCredenciales);
    }

    [Fact]
    public async Task LeerAsync_CamposAnidados_NoSeConfundenConLosDePrimerNivel()
    {
        var propiedades = await LeerAsync("""{"datos":{"authToken":"x","credentials":"y"},"credentials":"z"}""");

        Assert.Empty(propiedades.CamposEnClaro);
        Assert.Equal(1, propiedades.AparicionesCredenciales);
        Assert.Equal("z", propiedades.Credenciales);
    }

    [Fact]
    public async Task LeerAsync_NombreConEscapes_SeComparaYaDecodificado()
    {
        var propiedades = await LeerAsync("""{"credentials":"a\/b","authToken":"x"}""");

        Assert.Equal("a/b", propiedades.Credenciales);
        Assert.Equal(["authToken"], propiedades.CamposEnClaro);
    }

    [Theory]
    [InlineData("""{"credentials":1}""", 1)]
    [InlineData("""{"credentials":{"a":"b"}}""", 1)]
    [InlineData("""{"credentials":"a","Credentials":"b"}""", 2)]
    public async Task LeerAsync_CredentialsNoEsTextoORepetido_LoInforma(string json, int apariciones)
    {
        var propiedades = await LeerAsync(json);

        Assert.Equal(apariciones, propiedades.AparicionesCredenciales);
        if (apariciones == 1)
        {
            Assert.Null(propiedades.Credenciales);
        }
    }

    [Theory]
    [InlineData("""[{"credentials":"x"}]""")]
    [InlineData("""{"credentials":"x" """)]
    [InlineData("""{"credentials":"x",}""")]
    [InlineData("no es json")]
    [InlineData("")]
    public async Task LeerAsync_NoEsUnObjetoJsonValido_NoEsObjeto(string json)
    {
        Assert.False((await LeerAsync(json)).EsObjeto);
    }

    [Fact]
    public async Task LeerAsync_ConBom_DevuelveLaPosicionAbsoluta()
    {
        var bytes = "﻿{\"credentials\":\"x\"}"u8.ToArray();
        using var flujo = new FlujoPorTrozos(bytes, 2);

        var propiedades = await EscanerCuerpoJson.LeerAsync(flujo, Metadata, CancellationToken.None);

        Assert.True(propiedades.EsObjeto);
        Assert.Equal(3, propiedades.InicioObjeto);
        Assert.Equal("x", propiedades.Credenciales);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(4096)]
    public async Task LeerAsync_ValoresGrandesLeidosEnTrozos_SaltaLosValoresYEncuentraCredentials(int trozo)
    {
        // Un valor de 3 MB (como una imagen en Base64) antes y después de credentials obliga a ampliar el búfer.
        var grande = new string('A', 3 * 1024 * 1024);
        var json = $$"""{"imagen1":"{{grande}}","lista":[{"x":"{{grande[..1000]}}"}],"credentials":"ww0E","imagen2":"{{grande}}","authToken":"t"}""";

        var propiedades = await LeerAsync(json, trozo == 4096 ? trozo : trozo * 1024);

        Assert.True(propiedades.EsObjeto);
        Assert.Equal(0, propiedades.InicioObjeto);
        Assert.Equal("ww0E", propiedades.Credenciales);
        Assert.Equal(["authToken"], propiedades.CamposEnClaro);
    }

    [Fact]
    public async Task FlujoCuerpoConCredenciales_UneElPrefijoYElResto()
    {
        var original = "  {\"credentials\":\"x\",\"to\":\"1\"}"u8.ToArray();
        using var resto = new MemoryStream(original) { Position = 3 };
        var prefijo = "{\"authToken\":\"t\","u8.ToArray();

        await using var flujo = new FlujoCuerpoConCredenciales(prefijo, resto);
        using var lector = new StreamReader(flujo, Encoding.UTF8);

        Assert.Equal("{\"authToken\":\"t\",\"credentials\":\"x\",\"to\":\"1\"}", await lector.ReadToEndAsync());
        await flujo.DisposeAsync();
        Assert.All(prefijo, b => Assert.Equal(0, b));
    }

    [Fact]
    public void ConstruirPrefijo_SoloCamposPermitidos_DevuelveElObjetoAbierto()
    {
        var prefijo = CredencialesCifradasMiddleware.ConstruirPrefijo("""{"accountSid":"AC1","authToken":"é\"\n"}""", Metadata, out var motivo);

        Assert.Null(motivo);
        // Utf8JsonWriter escapa los caracteres no ASCII y las comillas: el JSON es equivalente.
        Assert.Equal("{\"accountSid\":\"AC1\",\"authToken\":\"\\u00E9\\u0022\\n\",", Encoding.UTF8.GetString(prefijo!));
    }

    [Fact]
    public void ConstruirPrefijo_ObjetoVacio_SoloLaLlave()
    {
        Assert.Equal("{", Encoding.UTF8.GetString(CredencialesCifradasMiddleware.ConstruirPrefijo("{}", Metadata, out _)!));
    }

    [Theory]
    [InlineData("""{"accountSid":"AC1","to":"+52"}""")]
    [InlineData("""{"accountSid":"AC1","AccountSid":"AC2"}""")]
    [InlineData("""["accountSid"]""")]
    [InlineData("\"texto\"")]
    [InlineData("no es json")]
    public void ConstruirPrefijo_ContenidoNoEsperado_DevuelveNullConMotivo(string json)
    {
        Assert.Null(CredencialesCifradasMiddleware.ConstruirPrefijo(json, Metadata, out var motivo));
        Assert.NotNull(motivo);
        Assert.DoesNotContain("AC1", motivo, StringComparison.Ordinal);
    }

    private static async Task<PropiedadesCuerpo> LeerAsync(string json, int trozo = 3)
    {
        using var flujo = new FlujoPorTrozos(Encoding.UTF8.GetBytes(json), trozo);
        return await EscanerCuerpoJson.LeerAsync(flujo, Metadata, CancellationToken.None);
    }

    /// <summary>Entrega el cuerpo en trozos pequeños, como una conexión de red lenta.</summary>
    private sealed class FlujoPorTrozos(byte[] datos, int trozo) : MemoryStream(datos)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            base.ReadAsync(buffer[..Math.Min(buffer.Length, trozo)], cancellationToken);
    }
}
