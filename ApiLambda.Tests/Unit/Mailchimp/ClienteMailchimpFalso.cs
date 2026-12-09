using System.Collections.Concurrent;
using ApiLambda.Application.Abstracciones;

namespace ApiLambda.Tests.Unit.Mailchimp;

/// <summary>
/// Sustituto de <see cref="IClienteMailchimp"/> que registra cada llamada y devuelve Id. fijos.
/// </summary>
public sealed class ClienteMailchimpFalso : IClienteMailchimp
{
    private readonly ConcurrentQueue<string> _operaciones = new();
    private readonly ConcurrentQueue<ContactoMailchimp> _contactos = new();

    /// <summary>Paso que falla: audiencia, segmento, campana, contenido o envio.</summary>
    public string? Rechazar { get; init; }

    public string MotivoRechazo { get; init; } = "Rechazado por Mailchimp.";

    /// <summary>Resultado de registrar cada dirección (sin distinguir mayúsculas); el resto se registra.</summary>
    public IReadOnlyDictionary<string, RegistroContactoMailchimp> RegistrosContacto { get; init; } =
        new Dictionary<string, RegistroContactoMailchimp>(StringComparer.OrdinalIgnoreCase);

    public string IdSegmento { get; init; } = "5001";

    public IReadOnlyList<string> Operaciones => [.. _operaciones];

    public IReadOnlyList<ContactoMailchimp> Contactos => [.. _contactos];

    public CuentaMailchimp? Cuenta { get; private set; }

    public string? NombreSegmento { get; private set; }

    public IReadOnlyList<string>? CorreosSegmento { get; private set; }

    public CampanaMailchimp? Campana { get; private set; }

    public string? Html { get; private set; }

    public Task<RespuestaMailchimp> ObtenerPrimeraAudienciaAsync(CuentaMailchimp cuenta, CancellationToken cancellationToken)
    {
        Cuenta = cuenta;
        return Responder("audiencia", "aud1");
    }

    public Task<RegistroContactoMailchimp> RegistrarContactoAsync(CuentaMailchimp cuenta, string audienciaId, ContactoMailchimp contacto, CancellationToken cancellationToken)
    {
        _contactos.Enqueue(contacto);
        return Task.FromResult(RegistrosContacto.TryGetValue(contacto.Correo, out var registro) ? registro : RegistroContactoMailchimp.Registrado);
    }

    public Task<RespuestaMailchimp> CrearSegmentoAsync(CuentaMailchimp cuenta, string audienciaId, string nombre, IReadOnlyList<string> correos, CancellationToken cancellationToken)
    {
        NombreSegmento = nombre;
        CorreosSegmento = correos;
        return Responder("segmento", IdSegmento);
    }

    public Task<RespuestaMailchimp> CrearCampanaAsync(CuentaMailchimp cuenta, CampanaMailchimp campana, CancellationToken cancellationToken)
    {
        Campana = campana;
        return Responder("campana", "camp9");
    }

    public Task<RespuestaMailchimp> AsignarContenidoAsync(CuentaMailchimp cuenta, string campanaId, string html, CancellationToken cancellationToken)
    {
        Html = html;
        return Responder("contenido", campanaId);
    }

    public Task<RespuestaMailchimp> EnviarCampanaAsync(CuentaMailchimp cuenta, string campanaId, CancellationToken cancellationToken) =>
        Responder("envio", campanaId);

    private Task<RespuestaMailchimp> Responder(string operacion, string valor)
    {
        _operaciones.Enqueue(operacion);
        return Task.FromResult(Rechazar == operacion ? RespuestaMailchimp.Rechazada(MotivoRechazo) : RespuestaMailchimp.Correcta(valor));
    }
}
