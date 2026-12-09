using System.Text.Json;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Infrastructure.Seguridad;
using Org.BouncyCastle.Bcpg;

namespace ApiLambda.Tests.Unit.Seguridad;

public sealed class DescifradorCredencialesOpenPgpTests
{
    private static readonly DescifradorCredencialesOpenPgp Descifrador = Crear(CredencialesDePrueba.Clave);

    [Fact]
    public void ClaveCredenciales_Valor_AsciiImprimibleSinEspaciosDe32a1024()
    {
        // PostgreSQL, PHP y .NET derivan la clave AES-256 de los mismos bytes ASCII.
        Assert.InRange(ClaveCredenciales.Valor.Length, 32, 1024);
        Assert.All(ClaveCredenciales.Valor, c => Assert.InRange(c, '!', '~'));
    }

    [Theory]
    [MemberData(nameof(VectoresPostgreSql.NombresValidos), MemberType = typeof(VectoresPostgreSql))]
    public void Descifrar_MensajeDePostgreSql_RecuperaElJsonOriginalSinPerdidas(string nombre)
    {
        var vector = VectoresPostgreSql.Todos.Valido(nombre);
        var original = vector.GetProperty("credenciales").GetString()!;

        var resultado = Descifrador.Descifrar(vector.GetProperty("cifrado").GetString()!);

        Assert.Null(resultado.Motivo);
        // Mismo texto exacto (jsonb::text) que cifró PostgreSQL, byte a byte.
        Assert.Equal(original, resultado.Json);
    }

    [Theory]
    [MemberData(nameof(VectoresPostgreSql.NombresValidos), MemberType = typeof(VectoresPostgreSql))]
    public void Descifrar_MismoJsonCifradoDosVecesPorPostgreSql_MensajesDistintosYMismoContenido(string nombre)
    {
        var vector = VectoresPostgreSql.Todos.Valido(nombre);
        var primero = vector.GetProperty("cifrado").GetString()!;
        var segundo = vector.GetProperty("cifradoOtraVez").GetString()!;

        Assert.NotEqual(primero, segundo);
        Assert.Equal(Descifrador.Descifrar(primero).Json, Descifrador.Descifrar(segundo).Json);
    }

    [Fact]
    public void Descifrar_CaracteresEspeciales_ConservaAcentosComillasSaltosYUnicode()
    {
        var resultado = Descifrador.Descifrar(VectoresPostgreSql.Todos.Valido("caracteres_especiales").GetProperty("cifrado").GetString()!);

        using var json = JsonDocument.Parse(resultado.Json!);
        Assert.Equal("José Ñúñez <jose@empresa.mx>", json.RootElement.GetProperty("usuario").GetString());
        Assert.Equal(
            "á é í ó ú ü ñ Ñ ¿? ¡! \"comillas\" 'simples' \\ barra / \n salto \r\n crlf \t tab € 中文 😀 é ​",
            json.RootElement.GetProperty("contrasena").GetString());
    }

    [Fact]
    public void Descifrar_MensajeComprimidoDePostgreSql_RecuperaElJson()
    {
        var comprimido = VectoresPostgreSql.Todos.Raiz.GetProperty("comprimido");

        var resultado = Descifrador.Descifrar(comprimido.GetProperty("cifrado").GetString()!);

        Assert.Equal(comprimido.GetProperty("credenciales").GetString(), resultado.Json);
    }

    [Theory]
    [InlineData("otraClave", MotivoRechazoCredenciales.ClaveIncorrecta)]
    [InlineData("aes128", MotivoRechazoCredenciales.AlgoritmoNoPermitido)]
    [InlineData("sinMdc", MotivoRechazoCredenciales.SinProteccionIntegridad)]
    public void Descifrar_MensajeDePostgreSqlNoAdmitido_SeRechazaConElMotivo(string nombre, MotivoRechazoCredenciales motivo)
    {
        var resultado = Descifrador.Descifrar(VectoresPostgreSql.Todos.Invalido(nombre));

        Assert.Null(resultado.Json);
        Assert.Equal(motivo, resultado.Motivo);
    }

    [Fact]
    public void Descifrar_ClaveDelServidorIncorrecta_SeRechazaComoClaveIncorrecta()
    {
        var otra = Crear("otra-clave-de-prueba-que-no-es-la-de-postgresql-0123");

        var resultado = otra.Descifrar(VectoresPostgreSql.Todos.Valido("twilio").GetProperty("cifrado").GetString()!);

        Assert.Equal(MotivoRechazoCredenciales.ClaveIncorrecta, resultado.Motivo);
    }

    [Theory]
    [InlineData("no es base64 *")]
    [InlineData("ww0ECQMC%%%")]
    [InlineData("ww0ECQMCnyLjBBbDFBxk0sAi=Adw")]
    public void Descifrar_Base64Invalido_SeRechaza(string texto)
    {
        Assert.Equal(MotivoRechazoCredenciales.Base64Invalido, Descifrador.Descifrar(texto).Motivo);
    }

    [Fact]
    public void Descifrar_Base64AlteradoQueSigueSiendoValido_NoSeAcepta()
    {
        var cifrado = VectoresPostgreSql.Todos.Valido("twilio").GetProperty("cifrado").GetString()!;
        // Se cambia un carácter del Base64 en la zona de datos cifrados.
        var posicion = cifrado.Length - 10;
        var alterado = string.Concat(cifrado.AsSpan(0, posicion), cifrado[posicion] == 'A' ? "B" : "A", cifrado.AsSpan(posicion + 1));

        var resultado = Descifrador.Descifrar(alterado);

        Assert.Null(resultado.Json);
        Assert.NotNull(resultado.Motivo);
    }

    [Theory]
    [InlineData(0x01)]
    [InlineData(0x80)]
    [InlineData(0xFF)]
    public void Descifrar_CualquierByteDelMensajeAlterado_NuncaSeAceptaNiLanza(byte mascara)
    {
        var mensaje = Convert.FromBase64String(VectoresPostgreSql.Todos.Valido("twilio").GetProperty("cifrado").GetString()!);

        for (var i = 0; i < mensaje.Length; i++)
        {
            var alterado = (byte[])mensaje.Clone();
            alterado[i] ^= mascara;

            var resultado = Descifrador.Descifrar(Convert.ToBase64String(alterado));

            Assert.True(resultado.Json is null, $"Se aceptó el mensaje con el byte {i} alterado.");
        }
    }

    [Fact]
    public void Descifrar_S2kConDemasiadasIteraciones_SeRechazaSinDerivarLaClave()
    {
        var mensaje = Convert.FromBase64String(VectoresPostgreSql.Todos.Valido("twilio").GetProperty("cifrado").GetString()!);
        // SKESK: cabecera (2) + versión + algoritmo + tipo S2K + hash + sal (8) = byte 14, el contador codificado.
        Assert.Equal(0xC3, mensaje[0]);
        mensaje[14] = 0xFF; // 65011712 bytes.

        var resultado = Descifrador.Descifrar(Convert.ToBase64String(mensaje));

        Assert.Equal(MotivoRechazoCredenciales.AlgoritmoNoPermitido, resultado.Motivo);
    }

    [Fact]
    public void Descifrar_BytesAgregadosAlFinal_NoSeAcepta()
    {
        var mensaje = Convert.FromBase64String(VectoresPostgreSql.Todos.Valido("twilio").GetProperty("cifrado").GetString()!);

        var resultado = Descifrador.Descifrar(Convert.ToBase64String([.. mensaje, 0xC3, 0x00]));

        Assert.Equal(MotivoRechazoCredenciales.FormatoOpenPgpInvalido, resultado.Motivo);
    }

    [Fact]
    public void Descifrar_MensajeTruncado_NoSeAcepta()
    {
        var mensaje = Convert.FromBase64String(VectoresPostgreSql.Todos.Valido("twilio").GetProperty("cifrado").GetString()!);

        foreach (var longitud in new[] { 1, 5, 15, mensaje.Length / 2, mensaje.Length - 22, mensaje.Length - 1 })
        {
            var resultado = Descifrador.Descifrar(Convert.ToBase64String(mensaje.AsSpan(0, longitud)));
            Assert.True(resultado.Json is null, $"Se aceptó el mensaje truncado a {longitud} bytes.");
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("AAAA")]
    [InlineData("eyJhY2NvdW50U2lkIjoiQUMxIn0=")] // {"accountSid":"AC1"} en Base64, sin cifrar.
    public void Descifrar_NoEsUnMensajeOpenPgp_SeRechazaPorFormato(string texto)
    {
        Assert.Equal(MotivoRechazoCredenciales.FormatoOpenPgpInvalido, Descifrador.Descifrar(texto).Motivo);
    }

    [Fact]
    public void Descifrar_Base64DemasiadoLargo_SeRechazaSinDecodificar()
    {
        var resultado = Descifrador.Descifrar(new string('A', DescifradorCredencialesOpenPgp.LongitudMaximaBase64 + 4));

        Assert.Equal(MotivoRechazoCredenciales.DemasiadoGrande, resultado.Motivo);
    }

    [Fact]
    public void Descifrar_ContenidoDemasiadoGrande_SeRechaza()
    {
        var cifrado = CredencialesDePrueba.Cifrar($$"""{"apiKey":"{{new string('x', DescifradorCredencialesOpenPgp.LongitudMaximaContenido)}}"}""");

        Assert.Equal(MotivoRechazoCredenciales.DemasiadoGrande, Descifrador.Descifrar(cifrado).Motivo);
    }

    [Fact]
    public void Descifrar_MensajeCifradoPorBouncyCastle_RecuperaElJson()
    {
        const string json = """{"authToken":"á \"q\" \n 😀","accountSid":"AC1"}""";

        var primero = CredencialesDePrueba.Cifrar(json);
        var segundo = CredencialesDePrueba.Cifrar(json);

        Assert.NotEqual(primero, segundo);
        Assert.Equal(json, Descifrador.Descifrar(primero).Json);
        Assert.Equal(json, Descifrador.Descifrar(segundo).Json);
    }

    [Theory]
    [InlineData(SymmetricKeyAlgorithmTag.Aes128)]
    [InlineData(SymmetricKeyAlgorithmTag.Aes192)]
    [InlineData(SymmetricKeyAlgorithmTag.Camellia256)]
    [InlineData(SymmetricKeyAlgorithmTag.TripleDes)]
    public void Descifrar_OtroAlgoritmo_SeRechaza(SymmetricKeyAlgorithmTag algoritmo)
    {
        var cifrado = CredencialesDePrueba.Cifrar("""{"apiKey":"x"}""", algoritmo: algoritmo);

        Assert.Equal(MotivoRechazoCredenciales.AlgoritmoNoPermitido, Descifrador.Descifrar(cifrado).Motivo);
    }

    [Fact]
    public void Descifrar_SinProteccionDeIntegridad_SeRechaza()
    {
        var cifrado = CredencialesDePrueba.Cifrar("""{"apiKey":"x"}""", conIntegridad: false);

        Assert.Equal(MotivoRechazoCredenciales.SinProteccionIntegridad, Descifrador.Descifrar(cifrado).Motivo);
    }

    [Fact]
    public void Resultado_ToString_NoIncluyeLasCredenciales()
    {
        var resultado = Descifrador.Descifrar(CredencialesDePrueba.Cifrar("""{"authToken":"secreto-que-no-debe-salir"}"""));

        Assert.NotNull(resultado.Json);
        Assert.DoesNotContain("secreto", resultado.ToString(), StringComparison.Ordinal);
    }

    private static DescifradorCredencialesOpenPgp Crear(string clave) =>
        new(clave);
}
