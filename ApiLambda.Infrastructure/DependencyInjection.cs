using ApiLambda.Application.Abstracciones;
using ApiLambda.Infrastructure.Correo;
using ApiLambda.Infrastructure.Linkedin;
using ApiLambda.Infrastructure.Mailchimp;
using ApiLambda.Infrastructure.Meta;
using ApiLambda.Infrastructure.Resiliencia;
using ApiLambda.Infrastructure.Seguridad;
using ApiLambda.Infrastructure.Sistema;
using ApiLambda.Infrastructure.Twilio;
using Microsoft.Extensions.DependencyInjection;

namespace ApiLambda.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registra las implementaciones técnicas de las abstracciones de Application.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services)
    {
        services.AddSingleton<IInformacionAplicacion, InformacionAplicacion>();

        // Clave compartida fija (ADR-023).
        services.AddSingleton<IDescifradorCredenciales>(_ => new DescifradorCredencialesOpenPgp(ClaveCredenciales.Valor));
        services.AddSingleton<IEnviadorCorreo, EnviadorCorreoSmtp>();
        services.AddResilientHttpClient<IClienteOutlook, ClienteOutlookGraph>();

        // Subir hasta 25 MB a Gmail puede tardar más que el timeout por intento estándar (10 s); el
        // muestreo del Circuit Breaker debe ser al menos el doble de ese timeout.
        services.AddResilientHttpClient<IClienteGmail, ClienteGmailApi>(opciones =>
        {
            opciones.AttemptTimeout.Timeout = TimeSpan.FromSeconds(25);
            opciones.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
        });

        // La imagen del anuncio (hasta 20 MB) se sube en una sola llamada; mismo ajuste que Gmail.
        services.AddResilientHttpClient<IClienteMeta, ClienteMetaGraph>(opciones =>
        {
            opciones.AttemptTimeout.Timeout = TimeSpan.FromSeconds(25);
            opciones.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
        });

        // El HTML de la campaña puede ser grande; mismo ajuste que Gmail y Meta.
        services.AddResilientHttpClient<IClienteMailchimp, ClienteMailchimpApi>(opciones =>
        {
            opciones.AttemptTimeout.Timeout = TimeSpan.FromSeconds(25);
            opciones.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
        });

        // Un POST de formulario por mensaje; los valores estándar bastan.
        services.AddResilientHttpClient<IClienteTwilio, ClienteTwilioApi>();

        // Cada imagen (hasta 10 MB) se sube con un PUT; mismo ajuste que Gmail y Meta. Los GET de
        // consulta se reintentan ante 429/5xx respetando Retry-After, como hacía el CLR.
        services.AddResilientHttpClient<IClienteLinkedin, ClienteLinkedinApi>(opciones =>
        {
            opciones.AttemptTimeout.Timeout = TimeSpan.FromSeconds(25);
            opciones.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(60);
        });

        return services;
    }
}
