using System.Net.Mail;
using System.Text.RegularExpressions;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Application.Correo.EnviarCorreo;
using ApiLambda.Contracts.Correo;

namespace ApiLambda.Application.Correo.EnviarCorreoOutlook;

/// <summary>
/// Caso de uso: envía un correo HTML con Microsoft Graph desde un buzón de Microsoft 365, con las
/// credenciales de una aplicación (client credentials).
/// </summary>
/// <remarks>
/// Sustituye a <c>Outlook360Service.SendMail</c> (<c>GraphMailService.SendMailInternalAsync</c>): un
/// único mensaje para todos los destinatarios, sin copia en Elementos enviados. El CLR solo
/// comprobaba que los parámetros no estuvieran vacíos y dejaba el resto a Microsoft; aquí se
/// validan antes de pedir el token y se informan todos los errores a la vez.
/// </remarks>
public sealed partial class EnviarCorreoOutlookHandler(IClienteOutlook cliente, TimeProvider reloj)
{
    /// <summary>Límite de Microsoft Graph para adjuntos enviados en la propia solicitud <c>sendMail</c>.</summary>
    public const int TamanoMaximoAdjuntos = 3 * 1024 * 1024;

    public async Task<ResultadoEnviarCorreo> HandleAsync(EnviarCorreoOutlookRequest solicitud, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var tenantId = solicitud.TenantId?.Trim() ?? string.Empty;
        var clientId = solicitud.ClientId?.Trim() ?? string.Empty;
        var remitente = solicitud.Remitente?.Trim() ?? string.Empty;
        var para = Direcciones(solicitud.Para);
        var adjuntos = solicitud.Adjuntos ?? [];

        var errores = new Dictionary<string, List<string>>();

        if (tenantId.Length == 0)
        {
            Agregar(errores, "tenantId", "No se indicó el tenant de Microsoft 365.");
        }
        else if (!Guid.TryParse(tenantId, out _) && !DominioTenant().IsMatch(tenantId))
        {
            Agregar(errores, "tenantId", $"El tenant '{tenantId}' no es válido. Indique el Id. de directorio (inquilino) o el dominio, por ejemplo: contoso.onmicrosoft.com.");
        }

        if (clientId.Length == 0)
        {
            Agregar(errores, "clientId", "No se indicó el client id de la aplicación.");
        }
        else if (!Guid.TryParse(clientId, out _))
        {
            Agregar(errores, "clientId", $"El client id '{clientId}' no es válido. Es el Id. de aplicación (cliente) de Microsoft Entra ID, con formato 00000000-0000-0000-0000-000000000000.");
        }

        if (string.IsNullOrEmpty(solicitud.ClientSecret))
        {
            Agregar(errores, "clientSecret", "No se indicó el client secret de la aplicación.");
        }

        if (remitente.Length == 0)
        {
            Agregar(errores, "remitente", "No se indicó el buzón remitente.");
        }
        else if (!EsDireccionValida(remitente) && !Guid.TryParse(remitente, out _))
        {
            Agregar(errores, "remitente", $"El remitente '{remitente}' no es válido. Indique la dirección del buzón (por ejemplo: avisos@empresa.com) o su Id. de objeto.");
        }

        if (para.Count == 0)
        {
            Agregar(errores, "para", "No se indicó ninguna dirección de destino.");
        }

        foreach (var direccion in para.Where(d => !EsDireccionValida(d)))
        {
            Agregar(errores, "para", $"La dirección de destino '{direccion}' no es válida. Separe varias direcciones con punto y coma.");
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

        var tamanoAdjuntos = adjuntos.Sum(a => (long)(a?.Contenido?.Length ?? 0));
        if (tamanoAdjuntos > TamanoMaximoAdjuntos)
        {
            Agregar(errores, "adjuntos", $"Los adjuntos suman {tamanoAdjuntos / 1024.0 / 1024.0:0.0} MB. Outlook admite hasta 3 MB por mensaje en este servicio.");
        }

        if (errores.Count > 0)
        {
            return new CorreoInvalido(errores.ToDictionary(e => e.Key, e => e.Value.ToArray()));
        }

        var acceso = await cliente.ObtenerAccesoAsync(new CredencialesOutlook(tenantId, clientId, solicitud.ClientSecret), cancellationToken).ConfigureAwait(false);
        if (acceso.TokenAcceso is null)
        {
            return new CorreoRechazado(acceso.Motivo ?? "No se pudo obtener acceso a Microsoft 365.");
        }

        var mensaje = new MensajeOutlook(
            Remitente: remitente,
            Para: para,
            Asunto: solicitud.Asunto ?? string.Empty,
            Cuerpo: solicitud.Cuerpo ?? string.Empty,
            Adjuntos: adjuntos);

        var motivo = await cliente.EnviarAsync(acceso.TokenAcceso, mensaje, cancellationToken).ConfigureAwait(false);
        if (motivo is not null)
        {
            return new CorreoRechazado(motivo);
        }

        return new CorreoEnviado(new EnviarCorreoResponse(para.Count, reloj.GetUtcNow().UtcDateTime));
    }

    // Compatibilidad con ParseRecipients del CLR: un elemento puede traer varias direcciones separadas por ';'.
    private static List<string> Direcciones(IReadOnlyList<string>? elementos) =>
    [
        .. (elementos ?? [])
            .Where(e => e is not null)
            .SelectMany(e => e.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase),
    ];

    private static bool EsDireccionValida(string direccion) => MailAddress.TryCreate(direccion.Trim(), out _);

    // Dominio verificado del tenant (contoso.onmicrosoft.com, empresa.com).
    [GeneratedRegex(@"^[A-Za-z0-9-]+(\.[A-Za-z0-9-]+)+$")]
    private static partial Regex DominioTenant();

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
