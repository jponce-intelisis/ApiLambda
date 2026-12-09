using System.Net.Mail;
using System.Security.Cryptography;
using System.Text.Json;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Application.Correo.EnviarCorreo;
using ApiLambda.Contracts.Correo;

namespace ApiLambda.Application.Correo.EnviarCorreoGmail;

/// <summary>
/// Caso de uso: envía un correo HTML con la API de Gmail desde un buzón de Google Workspace, con una
/// cuenta de servicio que lo suplanta (delegación de todo el dominio).
/// </summary>
/// <remarks>
/// Sustituye a <c>GmailWorkspace.CorreoEnvia</c>: un único mensaje para todos los destinatarios. El
/// CLR no validaba nada y devolvía el mensaje de la excepción; aquí se validan la cuenta de servicio,
/// las direcciones y los adjuntos antes de pedir el token y se informan todos los errores a la vez.
/// </remarks>
public sealed class EnviarCorreoGmailHandler(IClienteGmail cliente, TimeProvider reloj)
{
    /// <summary>
    /// Gmail admite mensajes de hasta 25 MB ya codificados; en Base64 los adjuntos crecen un tercio.
    /// </summary>
    public const int TamanoMaximoAdjuntos = 18 * 1024 * 1024;

    private static readonly char[] SeparadoresDireccion = [';', ','];

    public async Task<ResultadoEnviarCorreo> HandleAsync(EnviarCorreoGmailRequest solicitud, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(solicitud);

        var usuario = solicitud.Usuario?.Trim() ?? string.Empty;
        var remitente = solicitud.Remitente?.Trim() ?? string.Empty;
        var para = Direcciones(solicitud.Para);
        var adjuntos = solicitud.Adjuntos ?? [];

        var errores = new Dictionary<string, List<string>>();

        var cuenta = LeerCuentaServicio(solicitud.CuentaServicio, errores);

        if (usuario.Length == 0)
        {
            Agregar(errores, "usuario", "No se indicó el buzón de Google Workspace que envía el correo.");
        }
        else if (!EsDireccionSimple(usuario))
        {
            Agregar(errores, "usuario", $"El usuario '{usuario}' no es válido. Indique solo la dirección del buzón, por ejemplo: avisos@empresa.com.");
        }

        if (remitente.Length > 0 && !MailAddress.TryCreate(remitente, out _))
        {
            Agregar(errores, "remitente", $"El remitente '{remitente}' no es válido. Use correo@dominio.com o Nombre <correo@dominio.com>.");
        }

        if (para.Count == 0)
        {
            Agregar(errores, "para", "No se indicó ninguna dirección de destino.");
        }

        foreach (var direccion in para.Where(d => !MailAddress.TryCreate(d, out _)))
        {
            Agregar(errores, "para", $"La dirección de destino '{direccion}' no es válida. Separe varias direcciones con punto y coma.");
        }

        for (var i = 0; i < adjuntos.Count; i++)
        {
            if (adjuntos[i]?.Contenido is null)
            {
                Agregar(errores, $"adjuntos[{i}].contenido", $"El adjunto {i + 1} no tiene contenido.");
            }
        }

        var tamanoAdjuntos = adjuntos.Sum(a => (long)(a?.Contenido?.Length ?? 0));
        if (tamanoAdjuntos > TamanoMaximoAdjuntos)
        {
            Agregar(errores, "adjuntos", $"Los adjuntos suman {tamanoAdjuntos / 1024.0 / 1024.0:0.0} MB. Gmail admite hasta 18 MB de adjuntos por mensaje (25 MB una vez codificados).");
        }

        if (errores.Count > 0 || cuenta is null)
        {
            return new CorreoInvalido(errores.ToDictionary(e => e.Key, e => e.Value.ToArray()));
        }

        var acceso = await cliente.ObtenerAccesoAsync(cuenta, usuario, cancellationToken).ConfigureAwait(false);
        if (acceso.TokenAcceso is null)
        {
            return new CorreoRechazado(acceso.Motivo ?? "No se pudo obtener acceso a Google Workspace.");
        }

        var mensaje = new MensajeGmail(
            Usuario: usuario,
            Remitente: remitente.Length > 0 ? remitente : usuario,
            Para: [.. para.DistinctBy(d => MailAddress.TryCreate(d, out var a) ? a.Address : d, StringComparer.OrdinalIgnoreCase)],
            Asunto: solicitud.Asunto ?? string.Empty,
            Cuerpo: solicitud.Cuerpo ?? string.Empty,
            Adjuntos: [.. adjuntos.Select((a, i) => string.IsNullOrWhiteSpace(a.Nombre) ? a with { Nombre = $"Adjunto_{i + 1}{ExtensionPorContenido(a.Contenido)}" } : a)]);

        var motivo = await cliente.EnviarAsync(acceso.TokenAcceso, mensaje, cancellationToken).ConfigureAwait(false);
        if (motivo is not null)
        {
            return new CorreoRechazado(motivo);
        }

        return new CorreoEnviado(new EnviarCorreoResponse(mensaje.Para.Count, reloj.GetUtcNow().UtcDateTime));
    }

    /// <summary>
    /// Lee <c>client_email</c> y <c>private_key</c> del JSON de la clave y comprueba que la clave RSA se
    /// pueda cargar, para responder 400 en lugar de un rechazo de Google.
    /// </summary>
    private static CuentaServicioGmail? LeerCuentaServicio(string? json, Dictionary<string, List<string>> errores)
    {
        const string Campo = "cuentaServicio";

        if (string.IsNullOrWhiteSpace(json))
        {
            Agregar(errores, Campo, "No se indicó la cuenta de servicio de Google.");
            return null;
        }

        string? tipo, clientEmail, clavePrivada;
        try
        {
            using var documento = JsonDocument.Parse(json);
            if (documento.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException();
            }

            tipo = Texto(documento.RootElement, "type");
            clientEmail = Texto(documento.RootElement, "client_email")?.Trim();
            clavePrivada = Texto(documento.RootElement, "private_key");
        }
        catch (JsonException)
        {
            Agregar(errores, Campo, "La cuenta de servicio no es un JSON válido. Indique el contenido completo del archivo de clave (.json) de la cuenta de servicio.");
            return null;
        }

        if (tipo is not null && tipo != "service_account")
        {
            Agregar(errores, Campo, $"El JSON indicado es de tipo '{tipo}', no de una cuenta de servicio. Cree una clave JSON en Google Cloud (IAM > Cuentas de servicio > Claves).");
            return null;
        }

        if (string.IsNullOrEmpty(clientEmail) || !EsDireccionSimple(clientEmail))
        {
            Agregar(errores, Campo, "La cuenta de servicio no tiene un client_email válido.");
        }

        if (string.IsNullOrWhiteSpace(clavePrivada))
        {
            Agregar(errores, Campo, "La cuenta de servicio no tiene private_key.");
        }
        else if (!EsClaveRsaValida(clavePrivada))
        {
            Agregar(errores, Campo, "La private_key de la cuenta de servicio no es una clave RSA válida. Copie el archivo JSON sin modificarlo.");
        }

        return errores.ContainsKey(Campo) ? null : new CuentaServicioGmail(clientEmail!, clavePrivada!);
    }

    private static bool EsClaveRsaValida(string pem)
    {
        try
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(pem);
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or CryptographicException)
        {
            return false;
        }
    }

    // El CLR pasaba el destino tal cual a la cabecera To, donde la coma separa direcciones; se admite
    // también ';' como en el resto del módulo Correo.
    private static List<string> Direcciones(IReadOnlyList<string>? elementos) =>
    [
        .. (elementos ?? [])
            .Where(e => e is not null)
            .SelectMany(e => e.Split(SeparadoresDireccion, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .Distinct(StringComparer.OrdinalIgnoreCase),
    ];

    // El usuario y el client_email van en la URL y en el JWT: solo la dirección, sin nombre.
    private static bool EsDireccionSimple(string direccion) =>
        MailAddress.TryCreate(direccion, out var a) && string.Equals(a.Address, direccion, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Extensión según la firma del contenido, como <c>DetectFileExtension</c> del CLR.
    /// </summary>
    public static string ExtensionPorContenido(ReadOnlySpan<byte> contenido) => contenido switch
    {
        [0x25, 0x50, 0x44, 0x46, ..] => ".pdf",
        [0x89, 0x50, 0x4E, 0x47, ..] => ".png",
        [0xFF, 0xD8, _, _, ..] => ".jpg",
        [0x47, 0x49, 0x46, _, ..] => ".gif",
        [0x50, 0x4B, _, _, ..] => ".zip",
        [0x52, 0x61, 0x72, 0x21, ..] => ".rar",
        [_, _, _, _, 0x66, 0x74, 0x79, 0x70, _, ..] => ".mp4",
        _ => ".bin",
    };

    private static string? Texto(JsonElement elemento, string propiedad) =>
        elemento.TryGetProperty(propiedad, out var valor) && valor.ValueKind == JsonValueKind.String ? valor.GetString() : null;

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
