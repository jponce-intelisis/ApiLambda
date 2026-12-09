using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ApiLambda.Api.Seguridad;
using ApiLambda.Tests.Unit.Seguridad;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace ApiLambda.Tests.Integration;

/// <summary>
/// Hace en las pruebas lo que hacen las funciones PostgreSQL: mueve los campos de credenciales del Endpoint al
/// campo <c>credentials</c> cifrado. Así las pruebas de cada módulo recorren el descifrado real del Middleware
/// sin cambiar sus cuerpos. Si el cuerpo ya trae <c>credentials</c> o no es un objeto JSON, no lo toca.
/// </summary>
public sealed class CifradoCredencialesHandler(IServiceProvider servicios) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Content?.Headers.ContentType?.MediaType == "application/json"
            && request.RequestUri is not null
            && BuscarMetadata(request.RequestUri.AbsolutePath) is { } metadata)
        {
            var texto = await request.Content.ReadAsStringAsync(cancellationToken);
            JsonNode? nodo;
            try
            {
                nodo = JsonNode.Parse(texto);
            }
            catch (JsonException)
            {
                nodo = null;
            }

            if (nodo is JsonObject cuerpo && !cuerpo.ContainsKey(CredencialesCifradasMetadata.Campo))
            {
                var credenciales = new JsonObject();
                foreach (var nombre in cuerpo.Select(p => p.Key).Where(metadata.Campos.Contains).ToList())
                {
                    var valor = cuerpo[nombre];
                    cuerpo.Remove(nombre);
                    credenciales[nombre] = valor;
                }

                cuerpo[CredencialesCifradasMetadata.Campo] = CredencialesDePrueba.Cifrar(credenciales.ToJsonString());
                request.Content = new StringContent(cuerpo.ToJsonString(), Encoding.UTF8, "application/json");
            }
            else
            {
                request.Content = new StringContent(texto, Encoding.UTF8, "application/json");
            }
        }

        return await base.SendAsync(request, cancellationToken);
    }

    private CredencialesCifradasMetadata? BuscarMetadata(string ruta) =>
        servicios.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(e => string.Equals("/" + e.RoutePattern.RawText?.TrimStart('/'), ruta, StringComparison.OrdinalIgnoreCase))
            .Select(e => e.Metadata.GetMetadata<CredencialesCifradasMetadata>())
            .FirstOrDefault(m => m is not null);
}

public static class ClienteConCredencialesCifradasExtensions
{
    /// <summary>Cliente HTTP de prueba que cifra las credenciales como las funciones PostgreSQL.</summary>
    public static HttpClient CrearClienteConCredencialesCifradas(this WebApplicationFactory<Program> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        return factory.CreateDefaultClient(new CifradoCredencialesHandler(factory.Services));
    }
}
