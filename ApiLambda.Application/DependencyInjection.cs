using ApiLambda.Application.Correo.EnviarCorreo;
using ApiLambda.Application.Correo.EnviarCorreoGmail;
using ApiLambda.Application.Correo.EnviarCorreoOutlook;
using ApiLambda.Application.Linkedin.CambiarEstadoPublicidadLinkedin;
using ApiLambda.Application.Linkedin.ConsultarEstadoCampanaLinkedin;
using ApiLambda.Application.Linkedin.CrearPublicidadLinkedin;
using ApiLambda.Application.Mailchimp.EnviarCampanaMailchimp;
using ApiLambda.Application.Meta.ActualizarEstatusAnuncioMeta;
using ApiLambda.Application.Meta.ConsultarEstatusAnuncioMeta;
using ApiLambda.Application.Meta.ConsultarProspectosMeta;
using ApiLambda.Application.Meta.CrearAnuncioMeta;
using ApiLambda.Application.Sistema.ObtenerEstado;
using ApiLambda.Application.Twilio.EnviarPlantillaWhatsappTwilio;
using ApiLambda.Application.Twilio.EnviarSmsTwilio;
using ApiLambda.Application.Twilio.EnviarWhatsappTwilio;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ApiLambda.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Registra los casos de uso. Cada Vertical Slice añade aquí su handler.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<ObtenerEstadoSistemaHandler>();
        services.AddScoped<EnviarCorreoHandler>();
        services.AddScoped<EnviarCorreoOutlookHandler>();
        services.AddScoped<EnviarCorreoGmailHandler>();
        services.AddScoped<CrearAnuncioMetaHandler>();
        services.AddScoped<ConsultarEstatusAnuncioMetaHandler>();
        services.AddScoped<ActualizarEstatusAnuncioMetaHandler>();
        services.AddScoped<ConsultarProspectosMetaHandler>();
        services.AddScoped<EnviarCampanaMailchimpHandler>();
        services.AddScoped<EnviarSmsTwilioHandler>();
        services.AddScoped<EnviarWhatsappTwilioHandler>();
        services.AddScoped<EnviarPlantillaWhatsappTwilioHandler>();
        services.AddScoped<CrearPublicidadLinkedinHandler>();
        services.AddScoped<CambiarEstadoPublicidadLinkedinHandler>();
        services.AddScoped<ConsultarEstadoCampanaLinkedinHandler>();

        return services;
    }
}
