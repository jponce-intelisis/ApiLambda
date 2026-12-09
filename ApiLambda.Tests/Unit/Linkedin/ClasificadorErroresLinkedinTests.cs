using System.Net;
using ApiLambda.Infrastructure.Linkedin;

namespace ApiLambda.Tests.Unit.Linkedin;

public sealed class ClasificadorErroresLinkedinTests
{
    [Theory]
    [InlineData("""{"error":"invalid_client","error_description":"Client authentication failed"}""", "LinkedIn rechazó el Client ID o el Client Secret")]
    [InlineData("""{"error":"invalid_request","error_description":"The provided refresh token is invalid"}""", "El refresh token de LinkedIn no es válido")]
    [InlineData("""{"error":"invalid_grant"}""", "El refresh token de LinkedIn no es válido")]
    [InlineData("""{"error":"server_error","error_description":"Oops"}""", "LinkedIn rechazó el inicio de sesión (HTTP 400). Detalle: Oops.")]
    public void ClasificarInicioSesion_ErrorOAuth_DevuelveMotivoParaElUsuario(string cuerpo, string inicio) =>
        Assert.StartsWith(inicio, ClasificadorErroresLinkedin.ClasificarInicioSesion(HttpStatusCode.BadRequest, cuerpo), StringComparison.Ordinal);

    [Fact]
    public void Clasificar_ErroresDeEntrada_LosAgregaAlDetalleConSuCampo()
    {
        const string cuerpo = """
            {"status":422,"code":"FIELD_VALUE_INVALID","message":"Invalid budget.","errorDetails":{"inputErrors":[
              {"description":"Daily budget below minimum","input":{"inputPath":{"fieldPath":"dailyBudget"}}},
              {"description":"Unit cost too low"}]}}
            """;

        var motivo = ClasificadorErroresLinkedin.Clasificar(HttpStatusCode.UnprocessableEntity, cuerpo);

        Assert.Equal(
            "LinkedIn rechazó la solicitud (HTTP 422). Detalle: Invalid budget | dailyBudget: Daily budget below minimum || Unit cost too low.",
            motivo);
    }

    [Theory]
    [InlineData(401, "El access token de LinkedIn no es válido")]
    [InlineData(403, "La aplicación o el usuario de LinkedIn no tienen permiso")]
    [InlineData(404, "LinkedIn no encontró el recurso indicado.")]
    [InlineData(426, "La versión de la API de LinkedIn indicada no está activa.")]
    [InlineData(429, "LinkedIn limitó temporalmente las llamadas")]
    [InlineData(503, "LinkedIn no está disponible temporalmente.")]
    public void Clasificar_CodigoHttp_DevuelveMotivoParaElUsuario(int estado, string inicio) =>
        Assert.StartsWith(inicio, ClasificadorErroresLinkedin.Clasificar((HttpStatusCode)estado, """{"message":"x"}"""), StringComparison.Ordinal);

    [Fact]
    public void Clasificar_CuerpoQueNoEsJson_DevuelveElCodigoSinDetalle() =>
        Assert.Equal("LinkedIn rechazó la solicitud (HTTP 400).", ClasificadorErroresLinkedin.Clasificar(HttpStatusCode.BadRequest, "<html>"));

    [Fact]
    public void ClasificarExcepcion_TimeoutDePolly_AdviertePosibleOperacionCompletada() =>
        Assert.StartsWith(
            "LinkedIn no respondió a tiempo. Revise en Campaign Manager",
            ClasificadorErroresLinkedin.ClasificarExcepcion(new Polly.Timeout.TimeoutRejectedException()),
            StringComparison.Ordinal);
}
