using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

namespace ApiLambda.Infrastructure.Resiliencia;

/// <summary>
/// Punto único para registrar clientes HTTP hacia sistemas externos con la estrategia de
/// resiliencia estándar de Microsoft.Extensions.Http.Resilience (Polly v8).
/// </summary>
/// <remarks>
/// El pipeline estándar aplica, en orden: limitador de concurrencia, timeout total,
/// reintentos con backoff exponencial y jitter, Circuit Breaker y timeout por intento.
/// Los reintentos se desactivan para métodos no idempotentes (POST, PATCH, PUT, DELETE,
/// CONNECT) para no duplicar efectos secundarios; una operación que use clave de
/// idempotencia puede volver a habilitarlos mediante <paramref name="configurar"/>.
/// </remarks>
public static class HttpClientResilienteExtensions
{
    public static IHttpClientBuilder AddResilientHttpClient<TCliente, TImplementacion>(
        this IServiceCollection services,
        Action<HttpStandardResilienceOptions>? configurar = null)
        where TCliente : class
        where TImplementacion : class, TCliente
    {
        var builder = services.AddHttpClient<TCliente, TImplementacion>();

        builder.AddStandardResilienceHandler(opciones =>
        {
            opciones.Retry.DisableForUnsafeHttpMethods();
            configurar?.Invoke(opciones);
        });

        return builder;
    }
}
