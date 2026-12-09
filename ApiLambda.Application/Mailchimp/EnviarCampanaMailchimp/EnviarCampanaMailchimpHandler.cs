using System.Globalization;
using System.Net.Mail;
using System.Text.RegularExpressions;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Mailchimp;

namespace ApiLambda.Application.Mailchimp.EnviarCampanaMailchimp;

/// <summary>
/// Caso de uso: envía una campaña de Mailchimp a una lista de destinatarios.
/// </summary>
/// <remarks>
/// Sustituye a <c>Auth.SendCampaingMailChimp</c> + <c>MailchimpCampaignService.SendCampaignAsync</c>
/// con los mismos pasos: primera audiencia de la cuenta → alta o actualización de cada contacto como
/// suscrito → segmento estático con esos contactos → campaña regular → contenido HTML → envío.
/// <para>
/// Diferencias con el CLR: valida los datos antes de contactar a Mailchimp; un nombre ausente ya no
/// provoca un error (el CLR fallaba si había menos nombres que correos); el apellido es todo lo que
/// sigue a la primera palabra (el CLR solo tomaba la segunda); las direcciones repetidas o inválidas
/// se omiten y se informan; el segmento solo incluye los contactos que Mailchimp aceptó; los
/// contactos se registran en paralelo; y un fallo de cualquier paso, incluido el envío, se informa
/// como error (el CLR devolvía éxito aunque Mailchimp no enviara la campaña).
/// </para>
/// </remarks>
public sealed partial class EnviarCampanaMailchimpHandler(IClienteMailchimp cliente, TimeProvider reloj)
{
    /// <summary>Registros de contactos simultáneos; Mailchimp admite hasta 10 conexiones por cuenta.</summary>
    public const int ContactosEnParalelo = 4;

    public async Task<ResultadoMailchimp<EnviarCampanaMailchimpResponse>> HandleAsync(EnviarCampanaMailchimpRequest solicitud, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var errores = new Dictionary<string, List<string>>();

        var apiKey = solicitud.ApiKey?.Trim() ?? string.Empty;
        var centroDatos = string.Empty;
        if (apiKey.Length == 0)
        {
            Agregar(errores, "apiKey", "No se indicó la API key de Mailchimp.");
        }
        else if (FormatoApiKey().Match(apiKey) is { Success: true } coincidencia)
        {
            centroDatos = coincidencia.Groups["centro"].Value;
        }
        else
        {
            // No se repite la clave en el mensaje: acabaría en logs y en la base de datos.
            Agregar(errores, "apiKey", "La API key de Mailchimp no tiene el formato esperado: la clave seguida de un guion y el centro de datos, por ejemplo: 0123456789abcdef0123456789abcdef-us21.");
        }

        var asunto = Requerido(errores, "subject", solicitud.Subject, "No se indicó el asunto de la campaña.");
        var remitente = Requerido(errores, "fromName", solicitud.FromName, "No se indicó el nombre del remitente.");
        var responderA = Requerido(errores, "replyTo", solicitud.ReplyTo, "No se indicó la dirección de respuesta.");
        if (responderA.Length > 0 && !EsDireccion(responderA))
        {
            Agregar(errores, "replyTo", $"La dirección de respuesta '{responderA}' no es válida.");
        }

        // El CLR enviaba "<h1>Sin contenido</h1>" si no había HTML; aquí no se envía una campaña vacía.
        if (string.IsNullOrWhiteSpace(solicitud.Html))
        {
            Agregar(errores, "html", "No se indicó el contenido HTML de la campaña.");
        }

        var (contactos, omitidos) = Destinatarios(solicitud.Email, solicitud.Name);
        if (contactos.Count == 0)
        {
            Agregar(errores, "email", omitidos.Count == 0
                ? "No se indicó ningún destinatario."
                : $"Ninguna dirección de destino es válida: {string.Join(", ", omitidos.Select(o => $"'{o.Email}'"))}. Separe varias direcciones con punto y coma.");
        }

        if (errores.Count > 0)
        {
            return new SolicitudMailchimpInvalida<EnviarCampanaMailchimpResponse>(errores.ToDictionary(e => e.Key, e => e.Value.ToArray()));
        }

        var cuenta = new CuentaMailchimp(apiKey, centroDatos);

        // 1. Audiencia: el CLR siempre usaba la primera de la cuenta.
        var audiencia = await cliente.ObtenerPrimeraAudienciaAsync(cuenta, cancellationToken).ConfigureAwait(false);
        if (audiencia.Valor is not { } audienciaId)
        {
            return Rechazo($"No se obtuvo la audiencia de Mailchimp: {audiencia.Motivo}");
        }

        // 2. Contactos: alta como suscritos o actualización del nombre si ya existen.
        var registros = new RegistroContactoMailchimp[contactos.Count];
        await Parallel.ForEachAsync(
            Enumerable.Range(0, contactos.Count),
            new ParallelOptions { MaxDegreeOfParallelism = ContactosEnParalelo, CancellationToken = cancellationToken },
            async (i, ct) => registros[i] = await cliente.RegistrarContactoAsync(cuenta, audienciaId, contactos[i], ct).ConfigureAwait(false)).ConfigureAwait(false);

        if (registros.FirstOrDefault(r => r.Estado == EstadoRegistroContacto.Fallido) is { } fallido)
        {
            return Rechazo($"No se registraron los destinatarios en Mailchimp: {fallido.Motivo}");
        }

        var aceptados = new List<string>();
        for (var i = 0; i < contactos.Count; i++)
        {
            if (registros[i].Estado == EstadoRegistroContacto.Registrado)
            {
                aceptados.Add(contactos[i].Correo.ToLowerInvariant());
            }
            else
            {
                omitidos.Add(new ContactoOmitidoMailchimp(contactos[i].Correo, registros[i].Motivo ?? "Mailchimp rechazó el contacto."));
            }
        }

        if (aceptados.Count == 0)
        {
            return Rechazo($"Mailchimp rechazó todos los destinatarios. {string.Join(" ", omitidos.Select(o => $"{o.Email}: {o.Motivo}"))}");
        }

        // 3. Segmento estático con los contactos aceptados.
        var nombreSegmento = string.Create(CultureInfo.InvariantCulture, $"SegmentoAuto_{reloj.GetUtcNow():yyyyMMddHHmmssfff}");
        var segmento = await cliente.CrearSegmentoAsync(cuenta, audienciaId, nombreSegmento, aceptados, cancellationToken).ConfigureAwait(false);
        if (segmento.Valor is not { } segmentoId)
        {
            return Rechazo($"No se creó el segmento de destinatarios: {segmento.Motivo}");
        }

        var creados = new Dictionary<string, string> { ["segmento"] = segmentoId };
        if (!long.TryParse(segmentoId, NumberStyles.None, CultureInfo.InvariantCulture, out var segmentoNumerico))
        {
            return Rechazo($"Mailchimp devolvió un Id. de segmento inesperado ({segmentoId}).", creados);
        }

        // 4. Campaña regular dirigida al segmento.
        var campana = await cliente.CrearCampanaAsync(cuenta, new CampanaMailchimp(audienciaId, segmentoNumerico, asunto, remitente, responderA), cancellationToken).ConfigureAwait(false);
        if (campana.Valor is not { } campanaId)
        {
            return Rechazo($"No se creó la campaña: {campana.Motivo}", creados);
        }

        creados["campana"] = campanaId;

        // 5. Contenido HTML.
        var contenido = await cliente.AsignarContenidoAsync(cuenta, campanaId, solicitud.Html!, cancellationToken).ConfigureAwait(false);
        if (contenido.Valor is null)
        {
            return Rechazo($"No se asignó el contenido de la campaña; quedó como borrador en Mailchimp: {contenido.Motivo}", creados);
        }

        // 6. Envío.
        var envio = await cliente.EnviarCampanaAsync(cuenta, campanaId, cancellationToken).ConfigureAwait(false);
        if (envio.Valor is null)
        {
            return Rechazo($"Mailchimp no envió la campaña; quedó como borrador: {envio.Motivo}", creados);
        }

        return new OperacionMailchimpCorrecta<EnviarCampanaMailchimpResponse>(
            new EnviarCampanaMailchimpResponse("sent", audienciaId, segmentoId, campanaId, aceptados.Count, omitidos));
    }

    /// <summary>
    /// Empareja correos y nombres por posición como <c>Auth.SendCampaingMailChimp</c> (ambas listas
    /// separadas por <c>;</c>, sin elementos vacíos). Devuelve los contactos válidos sin repetir y las
    /// direcciones descartadas.
    /// </summary>
    private static (List<ContactoMailchimp> Contactos, List<ContactoOmitidoMailchimp> Omitidos) Destinatarios(string? correos, string? nombres)
    {
        var listaCorreos = (correos ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries);
        var listaNombres = (nombres ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries);

        var contactos = new List<ContactoMailchimp>();
        var omitidos = new List<ContactoOmitidoMailchimp>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < listaCorreos.Length; i++)
        {
            var correo = listaCorreos[i].Trim();
            if (correo.Length == 0)
            {
                continue;
            }

            if (!EsDireccion(correo))
            {
                omitidos.Add(new ContactoOmitidoMailchimp(correo, "La dirección no es válida."));
                continue;
            }

            if (!vistos.Add(correo))
            {
                continue;
            }

            var partes = i < listaNombres.Length
                ? listaNombres[i].Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                : [];
            contactos.Add(new ContactoMailchimp(
                correo,
                partes.Length > 0 ? partes[0] : string.Empty,
                string.Join(' ', partes.Skip(1))));
        }

        return (contactos, omitidos);
    }

    // Solo la dirección, sin nombre para mostrar ("Ana <ana@x.com>" no es válido para Mailchimp).
    private static bool EsDireccion(string direccion) =>
        MailAddress.TryCreate(direccion, out var analizada) && string.Equals(analizada.Address, direccion, StringComparison.Ordinal);

    private static OperacionMailchimpRechazada<EnviarCampanaMailchimpResponse> Rechazo(string motivo, Dictionary<string, string>? creados = null) =>
        new(motivo, creados);

    private static string Requerido(Dictionary<string, List<string>> errores, string campo, string? valor, string mensaje)
    {
        var texto = valor?.Trim() ?? string.Empty;
        if (texto.Length == 0)
        {
            Agregar(errores, campo, mensaje);
        }

        return texto;
    }

    private static void Agregar(Dictionary<string, List<string>> errores, string campo, string mensaje)
    {
        if (!errores.TryGetValue(campo, out var mensajes))
        {
            mensajes = [];
            errores[campo] = mensajes;
        }

        mensajes.Add(mensaje);
    }

    // <clave>-<centro de datos>. El centro de datos forma el host de la API
    // (https://us21.api.mailchimp.com), por lo que solo se admiten letras y dígitos: el CLR tomaba
    // cualquier texto tras el último guion y lo ponía en la URL.
    [GeneratedRegex(@"^[A-Za-z0-9]+-(?<centro>[a-z]{2,10}[0-9]{1,4})$")]
    private static partial Regex FormatoApiKey();
}
