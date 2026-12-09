using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace ApiLambda.Api.Configuracion;

/// <summary>
/// Protección de las solicitudes entrantes con Middleware del framework:
/// timeout por solicitud y control de concurrencia global.
/// </summary>
public static class ResilienciaEntranteExtensions
{
    public static IServiceCollection AddResilienciaEntrante(this IServiceCollection services)
    {
        services.AddOptions<ResilienciaOptions>()
            .BindConfiguration(ResilienciaOptions.Seccion)
            .ValidateDataAnnotations()
            .ValidateOnStart();

        services.AddRequestTimeouts();
        services.AddOptions<RequestTimeoutOptions>()
            .Configure<IOptions<ResilienciaOptions>>((opciones, resiliencia) =>
            {
                opciones.DefaultPolicy = new RequestTimeoutPolicy
                {
                    Timeout = TimeSpan.FromSeconds(resiliencia.Value.TimeoutSolicitudSegundos),
                };
                opciones.AddPolicy(ResilienciaOptions.PoliticaOperacionLarga, TimeSpan.FromSeconds(resiliencia.Value.TimeoutOperacionLargaSegundos));
            });

        services.AddRateLimiter(_ => { });
        services.AddOptions<RateLimiterOptions>()
            .Configure<IOptions<ResilienciaOptions>>((opciones, resiliencia) =>
            {
                var limites = resiliencia.Value;
                opciones.RejectionStatusCode = StatusCodes.Status503ServiceUnavailable;
                opciones.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(_ =>
                    RateLimitPartition.GetConcurrencyLimiter("global", _ => new ConcurrencyLimiterOptions
                    {
                        PermitLimit = limites.LimiteConcurrencia,
                        QueueLimit = limites.LimiteCola,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    }));
            });

        return services;
    }
}