namespace ApiLambda.Api.Seguridad;

/// <summary>
/// Composición del descifrado de credenciales (ADR-022, docs/CIFRADO_CREDENCIALES.md).
/// </summary>
public static class CifradoCredencialesExtensions
{
    /// <summary>
    /// Descifra <c>credentials</c> en los Endpoints que lo exigen. Va después del limitador de concurrencia
    /// para no leer cuerpos de solicitudes que se van a rechazar.
    /// </summary>
    public static IApplicationBuilder UseCredencialesCifradas(this IApplicationBuilder app) =>
        app.UseMiddleware<CredencialesCifradasMiddleware>();
}
