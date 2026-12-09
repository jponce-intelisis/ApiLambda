using System.Net;
using ApiLambda.Infrastructure.Meta;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace ApiLambda.Tests.Unit.Meta;

public sealed class ClasificadorErroresMetaTests
{
    [Theory]
    [InlineData(190, 463, "El access token de Meta caducó. Genere uno nuevo.")]
    [InlineData(190, 460, "El access token de Meta dejó de ser válido porque cambió la contraseña de la cuenta. Genere uno nuevo.")]
    [InlineData(190, null, "El access token de Meta no es válido o caducó. Genere uno nuevo (código 190).")]
    [InlineData(17, null, "Meta limitó temporalmente las llamadas de esta cuenta. Intente de nuevo en unos minutos.")]
    [InlineData(80004, null, "Meta limitó temporalmente las llamadas de esta cuenta. Intente de nuevo en unos minutos.")]
    [InlineData(2, null, "Meta no está disponible temporalmente. Intente de nuevo en unos minutos.")]
    [InlineData(100, 33, "El objeto no existe o el token no tiene acceso a él (código 100/33).")]
    public void Clasificar_CodigoConocido_DevuelveMensajePropio(int codigo, int? subcodigo, string esperado)
    {
        var subcodigoJson = subcodigo is null ? string.Empty : $",\"error_subcode\":{subcodigo}";
        var cuerpo = $$$"""{"error":{"message":"(#{{{codigo}}}) Error","type":"OAuthException","code":{{{codigo}}}{{{subcodigoJson}}}}}""";

        Assert.Equal(esperado, ClasificadorErroresMeta.Clasificar(HttpStatusCode.BadRequest, cuerpo));
    }

    [Fact]
    public void Clasificar_SinPermiso_IncluyeLosPermisosYElDetalle()
    {
        const string cuerpo = """{"error":{"message":"(#200) Requires ads_management permission","code":200}}""";

        var motivo = ClasificadorErroresMeta.Clasificar(HttpStatusCode.Forbidden, cuerpo);

        Assert.StartsWith("El access token no tiene permiso para esta operación.", motivo, StringComparison.Ordinal);
        Assert.Contains("ads_management", motivo, StringComparison.Ordinal);
        Assert.EndsWith("(código 200). (#200) Requires ads_management permission", motivo, StringComparison.Ordinal);
    }

    [Fact]
    public void Clasificar_ConMensajeParaElUsuario_LoPrefiereComoElClr()
    {
        const string cuerpo = """{"error":{"message":"Invalid parameter","code":100,"error_subcode":1885183,"error_user_title":"Puja","error_user_msg":"La puja es demasiado baja."}}""";

        Assert.Equal("La puja es demasiado baja. (código 100/1885183)", ClasificadorErroresMeta.Clasificar(HttpStatusCode.BadRequest, cuerpo));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway, "<html>Bad Gateway</html>", "Meta no está disponible temporalmente. Intente de nuevo en unos minutos.")]
    [InlineData(HttpStatusCode.BadRequest, "", "Meta rechazó la solicitud (HTTP 400).")]
    [InlineData(HttpStatusCode.NotFound, """{"error":"x"}""", "Meta rechazó la solicitud (HTTP 404).")]
    public void Clasificar_SinErrorReconocible_UsaElEstadoHttp(HttpStatusCode estado, string cuerpo, string esperado)
    {
        Assert.Equal(esperado, ClasificadorErroresMeta.Clasificar(estado, cuerpo));
    }

    [Fact]
    public void ClasificarExcepcion_SegunElTipo_DevuelveMensajeAccionable()
    {
        Assert.StartsWith("Meta no respondió a tiempo.", ClasificadorErroresMeta.ClasificarExcepcion(new TimeoutRejectedException()), StringComparison.Ordinal);
        Assert.Equal("Meta falla repetidamente. Intente de nuevo en unos minutos.", ClasificadorErroresMeta.ClasificarExcepcion(new BrokenCircuitException()));
        Assert.Equal("No se pudo conectar con Meta. Verifique la conexión a internet del servidor.", ClasificadorErroresMeta.ClasificarExcepcion(new HttpRequestException("sin red")));
        Assert.Equal("Ocurrió un error inesperado al comunicarse con Meta.", ClasificadorErroresMeta.ClasificarExcepcion(new InvalidOperationException()));
    }
}
