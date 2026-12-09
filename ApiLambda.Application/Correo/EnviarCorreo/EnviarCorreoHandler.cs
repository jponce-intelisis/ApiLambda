using System.Net.Mail;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Correo;

namespace ApiLambda.Application.Correo.EnviarCorreo;

/// <summary>
/// Caso de uso: envía un correo HTML por SMTP con la cuenta indicada en la solicitud.
/// </summary>
/// <remarks>
/// Sustituye a <c>SMTPCLR.EnvioMAIL</c>. La función CLR detectaba los datos mal formados
/// cuando el envío fallaba con <see cref="FormatException"/>; aquí se validan antes de
/// contactar al servidor, con los mismos mensajes, y se informan todos a la vez.
/// </remarks>
public sealed class EnviarCorreoHandler(IEnviadorCorreo enviador, TimeProvider reloj)
{
    public async Task<ResultadoEnviarCorreo> HandleAsync(EnviarCorreoRequest solicitud, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var para = Direcciones(solicitud.Para);
        var copia = Direcciones(solicitud.Copia);
        var adjuntos = solicitud.Adjuntos ?? [];
        var alias = string.IsNullOrWhiteSpace(solicitud.Alias) ? null : solicitud.Alias.Trim();

        var errores = new Dictionary<string, List<string>>();

        if (string.IsNullOrWhiteSpace(solicitud.Servidor))
        {
            Agregar(errores, "servidor", "No se indicó el servidor de correo.");
        }

        if (solicitud.Puerto is < 1 or > 65535)
        {
            Agregar(errores, "puerto", $"El puerto '{solicitud.Puerto}' no es válido. Normalmente se usa el puerto 587.");
        }

        // El alias es el remitente real cuando viene informado; si no, lo es la cuenta autenticada.
        if (alias is not null && !EsDireccionValida(alias))
        {
            Agregar(errores, "alias", $"El alias '{alias}' no es una dirección de correo válida. Escriba una dirección completa, por ejemplo: avisos@empresa.com.");
        }

        if (string.IsNullOrWhiteSpace(solicitud.Usuario))
        {
            Agregar(errores, "usuario", "No se indicó la cuenta de correo.");
        }
        else if (alias is null && !EsDireccionValida(solicitud.Usuario))
        {
            Agregar(errores, "usuario", $"La cuenta de correo '{solicitud.Usuario.Trim()}' no es una dirección válida.");
        }

        if (string.IsNullOrEmpty(solicitud.Contrasena))
        {
            Agregar(errores, "contrasena", "No se indicó la contraseña de la cuenta de correo.");
        }

        if (para.Count == 0)
        {
            Agregar(errores, "para", "No se indicó ninguna dirección de destino.");
        }

        foreach (var direccion in para.Where(d => !EsDireccionValida(d)))
        {
            Agregar(errores, "para", $"La dirección de destino '{direccion}' no es válida. Separe varias direcciones con punto y coma.");
        }

        foreach (var direccion in copia.Where(d => !EsDireccionValida(d)))
        {
            Agregar(errores, "copia", $"La dirección con copia '{direccion}' no es válida. Separe varias direcciones con punto y coma.");
        }

        for (var i = 0; i < adjuntos.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(adjuntos[i]?.Nombre))
            {
                Agregar(errores, $"adjuntos[{i}].nombre", $"El adjunto {i + 1} no tiene nombre de archivo.");
            }

            if (adjuntos[i]?.Contenido is null)
            {
                Agregar(errores, $"adjuntos[{i}].contenido", $"El adjunto {i + 1} no tiene contenido.");
            }
        }

        if (errores.Count > 0)
        {
            return new CorreoInvalido(errores.ToDictionary(e => e.Key, e => e.Value.ToArray()));
        }

        var usuario = solicitud.Usuario.Trim();
        var mensaje = new MensajeCorreo(
            Servidor: solicitud.Servidor.Trim(),
            Puerto: solicitud.Puerto,
            Usuario: usuario,
            Contrasena: solicitud.Contrasena,
            Remitente: alias ?? usuario,
            Para: para,
            Copia: copia,
            Asunto: solicitud.Asunto ?? string.Empty,
            Cuerpo: solicitud.Cuerpo ?? string.Empty,
            Adjuntos: adjuntos);

        var motivo = await enviador.EnviarAsync(mensaje, cancellationToken).ConfigureAwait(false);
        if (motivo is not null)
        {
            return new CorreoRechazado(motivo);
        }

        var destinatarios = para.Concat(copia).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        return new CorreoEnviado(new EnviarCorreoResponse(destinatarios, reloj.GetUtcNow().UtcDateTime));
    }

    // Compatibilidad con EnvioMAIL: un elemento puede traer varias direcciones separadas por ';'.
    private static List<string> Direcciones(IReadOnlyList<string>? elementos) =>
    [
        .. (elementos ?? [])
            .Where(e => e is not null)
            .SelectMany(e => e.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase),
    ];

    private static bool EsDireccionValida(string direccion) => MailAddress.TryCreate(direccion.Trim(), out _);

    private static void Agregar(Dictionary<string, List<string>> errores, string campo, string mensaje)
    {
        if (!errores.TryGetValue(campo, out var mensajes))
        {
            mensajes = [];
            errores[campo] = mensajes;
        }

        mensajes.Add(mensaje);
    }
}
