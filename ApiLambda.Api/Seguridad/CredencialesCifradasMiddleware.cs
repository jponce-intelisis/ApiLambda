using System.Buffers;
using System.Text.Json;
using ApiLambda.Application.Abstracciones;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Metadata;

namespace ApiLambda.Api.Seguridad;

/// <summary>
/// Descifra el campo <c>credentials</c> de los Endpoints marcados con
/// <see cref="CredencialesCifradasEndpointExtensions.RequiereCredencialesCifradas"/> y coloca las propiedades
/// descifradas en el cuerpo JSON antes del binding (ADR-022).
/// </summary>
/// <remarks>
/// <para>Se rechaza con 400, sin llamar al Handler, si:</para>
/// <list type="bullet">
/// <item>algún campo de credenciales llega en texto plano (no hay modo sin cifrado);</item>
/// <item>falta <c>credentials</c>, se repite o no es texto;</item>
/// <item>el descifrado falla (Base64, formato OpenPGP, algoritmo, clave, integridad);</item>
/// <item>el contenido descifrado no es un objeto JSON con solo los campos esperados.</item>
/// </list>
/// <para>
/// Al cliente solo se le informa que las credenciales no son válidas; el motivo concreto va al log, sin
/// credenciales ni clave. Si el cuerpo no es un objeto JSON se deja al binding, que responde con su error.
/// </para>
/// </remarks>
public sealed partial class CredencialesCifradasMiddleware(
    RequestDelegate siguiente,
    IDescifradorCredenciales descifrador,
    ILogger<CredencialesCifradasMiddleware> logger)
{
    internal const string Titulo = "Las credenciales no son válidas.";
    internal const string MensajeFaltan = "Falta el campo credentials con las credenciales cifradas (fn_encrypt_credentials).";
    internal const string MensajeNoValidas = "Las credenciales cifradas no son válidas o no se pudieron descifrar con la clave configurada.";
    internal const string MensajeContenido = "Las credenciales descifradas no tienen el formato esperado.";

    public async Task InvokeAsync(HttpContext contexto)
    {
        var metadata = contexto.GetEndpoint()?.Metadata.GetMetadata<CredencialesCifradasMetadata>();
        if (metadata is null || !contexto.Request.HasJsonContentType())
        {
            await siguiente(contexto);
            return;
        }

        AplicarLimiteDeCuerpo(contexto);

        // Guarda el cuerpo (en memoria hasta 30 KB y después en un archivo temporal) para leerlo dos veces.
        contexto.Request.EnableBuffering();
        var cuerpo = contexto.Request.Body;

        PropiedadesCuerpo propiedades;
        try
        {
            propiedades = await EscanerCuerpoJson.LeerAsync(cuerpo, metadata, contexto.RequestAborted);

            // Se termina de leer para conocer la longitud total.
            await cuerpo.CopyToAsync(Stream.Null, contexto.RequestAborted);
        }
        catch (BadHttpRequestException ex)
        {
            // Cuerpo mayor que el límite (413) o conexión interrumpida: mismo comportamiento que el binding.
            contexto.Response.StatusCode = ex.StatusCode;
            return;
        }

        cuerpo.Position = 0;

        if (!propiedades.EsObjeto)
        {
            await siguiente(contexto);
            return;
        }

        var ruta = contexto.Request.Path.Value ?? string.Empty;

        if (propiedades.CamposEnClaro.Count > 0)
        {
            var campos = string.Join(", ", propiedades.CamposEnClaro);
            LogCredencialesRechazadas(ruta, $"campos en texto plano ({campos})");
            await RechazarAsync(contexto, $"Las credenciales ({campos}) deben enviarse cifradas en el campo credentials, no en texto plano.");
            return;
        }

        if (propiedades.AparicionesCredenciales == 0)
        {
            LogCredencialesRechazadas(ruta, "falta credentials");
            await RechazarAsync(contexto, MensajeFaltan);
            return;
        }

        if (propiedades.AparicionesCredenciales > 1 || propiedades.Credenciales is null)
        {
            LogCredencialesRechazadas(ruta, "credentials repetido o no es texto");
            await RechazarAsync(contexto, MensajeNoValidas);
            return;
        }

        var descifrado = descifrador.Descifrar(propiedades.Credenciales);
        if (descifrado.Json is null)
        {
            LogCredencialesRechazadas(ruta, descifrado.Motivo.ToString()!);
            await RechazarAsync(contexto, MensajeNoValidas);
            return;
        }

        var prefijo = ConstruirPrefijo(descifrado.Json, metadata, out var motivoContenido);
        if (prefijo is null)
        {
            LogCredencialesRechazadas(ruta, motivoContenido!);
            await RechazarAsync(contexto, MensajeContenido);
            return;
        }

        var longitudOriginal = cuerpo.Length;
        cuerpo.Position = propiedades.InicioObjeto + 1;
        var reescrito = new FlujoCuerpoConCredenciales(prefijo, cuerpo);
        contexto.Response.RegisterForDispose(reescrito);
        contexto.Request.Body = reescrito;
        contexto.Request.ContentLength = prefijo.Length + (longitudOriginal - propiedades.InicioObjeto - 1);

        await siguiente(contexto);
    }

    /// <summary>
    /// Escribe <c>{</c> + las propiedades descifradas (+ <c>,</c> si hay alguna). Devuelve <c>null</c> si el
    /// contenido no es un objeto JSON o tiene campos que no son de credenciales de este Endpoint.
    /// </summary>
    internal static byte[]? ConstruirPrefijo(string json, CredencialesCifradasMetadata metadata, out string? motivo)
    {
        var bufer = new ArrayBufferWriter<byte>();
        try
        {
            using var documento = JsonDocument.Parse(json);
            if (documento.RootElement.ValueKind != JsonValueKind.Object)
            {
                motivo = "el contenido descifrado no es un objeto JSON";
                return null;
            }

            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var escritor = new Utf8JsonWriter(bufer))
            {
                escritor.WriteStartObject();
                foreach (var propiedad in documento.RootElement.EnumerateObject())
                {
                    if (!metadata.Campos.Contains(propiedad.Name) || !vistos.Add(propiedad.Name))
                    {
                        // Solo el nombre, que no es secreto, y solo si es un nombre esperado.
                        motivo = metadata.Campos.Contains(propiedad.Name)
                            ? $"campo repetido en el contenido descifrado ({propiedad.Name})"
                            : "campo no permitido en el contenido descifrado";
                        return null;
                    }

                    propiedad.WriteTo(escritor);
                }

                escritor.WriteEndObject();
            }

            motivo = null;
            var escrito = bufer.WrittenSpan;
            if (vistos.Count == 0)
            {
                return "{"u8.ToArray();
            }

            // "{...}" -> "{...,": el resto del cuerpo original continúa después de la llave de apertura.
            var prefijo = escrito.ToArray();
            prefijo[^1] = (byte)',';
            return prefijo;
        }
        catch (JsonException)
        {
            motivo = "el contenido descifrado no es JSON";
            return null;
        }
        finally
        {
            // Clear() también pone en cero los bytes escritos (credenciales en claro).
            bufer.Clear();
        }
    }

    private static void AplicarLimiteDeCuerpo(HttpContext contexto)
    {
        // El cuerpo se lee aquí, antes del Endpoint: se aplica el límite propio del Endpoint (LinkedIn crear
        // admite 150 MB) mientras todavía se puede cambiar.
        var limite = contexto.GetEndpoint()?.Metadata.GetMetadata<IRequestSizeLimitMetadata>();
        var caracteristica = contexto.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (limite is not null && caracteristica is { IsReadOnly: false })
        {
            caracteristica.MaxRequestBodySize = limite.MaxRequestBodySize;
        }
    }

    private static Task RechazarAsync(HttpContext contexto, string mensaje) =>
        TypedResults.ValidationProblem(
                new Dictionary<string, string[]> { [CredencialesCifradasMetadata.Campo] = [mensaje] },
                title: Titulo)
            .ExecuteAsync(contexto);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Se rechazaron las credenciales de {Ruta}: {Motivo}")]
    private partial void LogCredencialesRechazadas(string ruta, string motivo);
}
