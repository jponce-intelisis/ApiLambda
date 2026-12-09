using System.Net;
using System.Text.Json;

namespace ApiLambda.Infrastructure.Linkedin;

/// <summary>
/// Traduce las respuestas de error de LinkedIn a mensajes para el usuario final.
/// </summary>
/// <remarks>
/// El CLR (<c>ExtractLinkedInError</c>) devolvía <c>message</c> (o <c>error_description</c>) más el
/// detalle de <c>errorDetails.inputErrors</c>; ese texto se conserva como detalle. Formatos:
/// API REST <c>{"status":401,"serviceErrorCode":65601,"code":"REVOKED_ACCESS_TOKEN","message":"..."}</c> y
/// OAuth <c>{"error":"invalid_client","error_description":"..."}</c>.
/// </remarks>
public static class ClasificadorErroresLinkedin
{
    /// <summary>Error del endpoint de OAuth al canjear el refresh token.</summary>
    public static string ClasificarInicioSesion(HttpStatusCode estado, string? cuerpo)
    {
        var error = LeerError(cuerpo);
        var descripcion = error.Descripcion ?? error.Mensaje;

        if (error.CodigoOAuth == "invalid_client")
        {
            return "LinkedIn rechazó el Client ID o el Client Secret de la aplicación. Verifíquelos en el portal de desarrolladores de LinkedIn.";
        }

        if (error.CodigoOAuth == "invalid_grant"
            || descripcion?.Contains("refresh token", StringComparison.OrdinalIgnoreCase) == true
            || descripcion?.Contains("refresh_token", StringComparison.OrdinalIgnoreCase) == true)
        {
            return "El refresh token de LinkedIn no es válido, venció o fue revocado. Autorice de nuevo la aplicación para obtener uno nuevo.";
        }

        return Generico(estado, descripcion, "LinkedIn rechazó el inicio de sesión");
    }

    /// <summary>Error de la API REST (<c>api.linkedin.com/rest</c>).</summary>
    public static string Clasificar(HttpStatusCode estado, string? cuerpo)
    {
        var error = LeerError(cuerpo);
        var detalle = Detalle(error);

        if ((int)estado == 426 || error.Codigo is "NONEXISTENT_VERSION" or "VERSION_MISSING")
        {
            return $"La versión de la API de LinkedIn indicada no está activa. Envíe una versión vigente en «version» (AAAAMM) o actualice LinkedIn:Version.{ConDetalle(detalle)}";
        }

        return estado switch
        {
            HttpStatusCode.Unauthorized => $"El access token de LinkedIn no es válido, venció o fue revocado. Autorice de nuevo la aplicación.{ConDetalle(detalle)}",
            HttpStatusCode.Forbidden => $"La aplicación o el usuario de LinkedIn no tienen permiso para esta operación. Verifique los scopes rw_ads y r_ads y el rol del usuario en la cuenta publicitaria y en la página de empresa.{ConDetalle(detalle)}",
            HttpStatusCode.NotFound => $"LinkedIn no encontró el recurso indicado.{ConDetalle(detalle)}",
            _ => Generico(estado, detalle, "LinkedIn rechazó la solicitud"),
        };
    }

    /// <summary>Fallos sin respuesta HTTP: conexión, timeout o Circuit Breaker abierto.</summary>
    public static string ClasificarExcepcion(Exception excepcion) => excepcion switch
    {
        Polly.Timeout.TimeoutRejectedException => "LinkedIn no respondió a tiempo. Revise en Campaign Manager antes de reintentar: la operación pudo haberse completado.",
        Polly.CircuitBreaker.BrokenCircuitException => "LinkedIn falla repetidamente. Intente de nuevo en unos minutos.",
        HttpRequestException => "No se pudo conectar con LinkedIn. Verifique la conexión a internet del servidor.",
        _ => "Ocurrió un error inesperado al comunicarse con LinkedIn.",
    };

    private static string Generico(HttpStatusCode estado, string? detalle, string prefijo) => (int)estado switch
    {
        429 => "LinkedIn limitó temporalmente las llamadas de esta aplicación. Intente de nuevo en unos minutos.",
        >= 500 => "LinkedIn no está disponible temporalmente. Intente de nuevo en unos minutos.",
        _ => $"{prefijo} (HTTP {(int)estado}).{ConDetalle(detalle)}",
    };

    private static string ConDetalle(string? detalle) => detalle is null ? string.Empty : $" Detalle: {detalle.TrimEnd('.')}.";

    /// <summary><c>message</c> más los <c>inputErrors</c> (campo: descripción), como el CLR.</summary>
    private static string? Detalle(ErrorLinkedin error)
    {
        var mensaje = error.Mensaje ?? error.Descripcion;
        if (error.ErroresEntrada.Count == 0)
        {
            return mensaje;
        }

        var entradas = string.Join(" || ", error.ErroresEntrada);
        return mensaje is null ? entradas : $"{mensaje.TrimEnd('.')} | {entradas}";
    }

    private sealed record ErrorLinkedin(string? Codigo, string? Mensaje, string? CodigoOAuth, string? Descripcion, IReadOnlyList<string> ErroresEntrada);

    private static ErrorLinkedin LeerError(string? cuerpo)
    {
        var vacio = new ErrorLinkedin(null, null, null, null, []);
        if (string.IsNullOrWhiteSpace(cuerpo))
        {
            return vacio;
        }

        try
        {
            using var documento = JsonDocument.Parse(cuerpo);
            var raiz = documento.RootElement;
            if (raiz.ValueKind != JsonValueKind.Object)
            {
                return vacio;
            }

            var entradas = new List<string>();
            if (raiz.TryGetProperty("errorDetails", out var detalles) && detalles.ValueKind == JsonValueKind.Object
                && detalles.TryGetProperty("inputErrors", out var errores) && errores.ValueKind == JsonValueKind.Array)
            {
                foreach (var e in errores.EnumerateArray())
                {
                    if (Texto(e, "description") is not { } descripcion)
                    {
                        continue;
                    }

                    var campo = e.TryGetProperty("input", out var input) && input.ValueKind == JsonValueKind.Object
                        && input.TryGetProperty("inputPath", out var ruta) ? Texto(ruta, "fieldPath") : null;
                    entradas.Add(campo is null ? descripcion : $"{campo}: {descripcion}");
                }
            }

            return new ErrorLinkedin(Texto(raiz, "code"), Texto(raiz, "message"), Texto(raiz, "error"), Texto(raiz, "error_description"), entradas);
        }
        catch (JsonException)
        {
            return vacio;
        }
    }

    private static string? Texto(JsonElement elemento, string propiedad) =>
        elemento.ValueKind == JsonValueKind.Object && elemento.TryGetProperty(propiedad, out var valor)
        && valor.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(valor.GetString())
            ? valor.GetString()
            : null;
}
