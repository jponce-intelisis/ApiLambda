using System.Net.Mail;
using System.Net.Sockets;
using System.Security.Authentication;

namespace ApiLambda.Infrastructure.Correo;

/// <summary>
/// Traduce una excepción de envío SMTP a un mensaje breve, en español y sin detalle técnico,
/// para el usuario final. Lógica portada de <c>SMTPCLR.ChangeError</c>.
/// </summary>
/// <remarks>
/// La clasificación se apoya en los códigos extendidos (5.7.60, 5.7.0...) y en las frases que
/// devuelve el servidor SMTP, que nunca se traducen. El texto que genera .NET sí está localizado
/// según el idioma del sistema, por eso no se usa para clasificar ni se muestra al usuario.
/// Cuando el error no se identifica se devuelve un mensaje genérico con una referencia corta
/// para soporte.
/// <para>
/// Limitación: en ciertas configuraciones Gmail no rechaza un alias no autorizado, sino que
/// reescribe el encabezado From con la cuenta autenticada y entrega el correo. En ese caso el
/// envío no lanza excepción y no hay nada que clasificar.
/// </para>
/// </remarks>
public static class ClasificadorErroresSmtp
{
    public const string MensajeGenerico = "No se pudo enviar el correo. Consulte con su administrador de correo.";

    private const string MensajeConexionSegura = "No se pudo establecer una conexión segura con el servidor de correo. Verifique el puerto configurado.";
    private const int ProfundidadMaxima = 6;

    private static readonly string[] CodigosAutenticacion = ["5.7.8", "5.5.1", "5.7.139", "5.7.57"];
    private static readonly string[] FrasesAutenticacion =
    [
        "username and password not accepted",
        "authentication required",
        "authentication unsuccessful",
        "authentication failed",
        "smtpclientauthentication is disabled",
        "application-specific password",
        "invalid credentials",
    ];

    // Frases confirmadas por proveedor:
    //   iCloud   -> 550 5.7.0 From address is not one of your addresses
    //   Gmail    -> 550 5.7.0 Sender address is not owned by user
    //   M365     -> 550 5.7.60 Client does not have permissions to send as this sender
    //   M365     -> 554 5.2.252 SendAsDenied; <cuenta> not allowed to send as <alias>
    //   Exchange -> 550 5.7.1 Client does not have permissions to send as this sender
    private static readonly string[] CodigosRemitente = ["5.7.60", "5.7.7", "5.2.252"];
    private static readonly string[] FrasesRemitente =
    [
        "sendasdenied",
        "does not have permissions to send as",
        "not allowed to send as",
        "not one of your addresses",
        "not owned by user",
        "not an allowed sender",
        "sender address rejected",
        "sender not allowed",
        "not authorized to send",
        "does not match authenticated user",
        "cannot send as this sender",
        "not a valid sender",
        "must be your own address",
        "sender rejected",
    ];

    private static readonly string[] CodigosRelay = ["5.7.64"];
    private static readonly string[] FrasesRelay = ["unable to relay", "relay access denied", "relaying denied", "relay not permitted"];

    private static readonly string[] CodigosDestinatario = ["5.1.1", "5.1.10"];
    private static readonly string[] FrasesDestinatario =
    [
        "recipient address rejected",
        "user unknown",
        "no such user",
        "mailbox not found",
        "does not exist",
    ];

    private static readonly string[] CodigosLimite = ["5.4.5", "4.5.3", "5.2.2", "4.7.0"];
    private static readonly string[] FrasesLimite =
    [
        "daily user sending limit",
        "rate limit",
        "too many messages",
        "quota",
        "over quota",
        "exceeded storage",
        "message rate",
    ];

    private static readonly string[] FrasesStartTls = ["must issue a starttls", "starttls"];
    private static readonly string[] CodigosNoAutorizado = ["5.7.1"];

    private static readonly string[] MencionesRemitente = ["from address", "sender address", "the sender", "sender is", "from:", "send as", "sendas"];
    private static readonly string[] IndicacionesRechazo =
    [
        "not one of", "not owned", "not allowed", "not permitted", "not authorized",
        "no permission", "does not have permission", "rejected", "denied", "must be",
    ];

    /// <param name="excepcion">Excepción producida durante el envío.</param>
    /// <param name="servidor">Host SMTP, para el mensaje de conexión.</param>
    /// <param name="usuario">Cuenta autenticada.</param>
    /// <param name="remitente">Dirección From (alias o cuenta autenticada).</param>
    public static string Clasificar(Exception excepcion, string servidor, string usuario, string remitente)
    {
        ArgumentNullException.ThrowIfNull(excepcion);

        try
        {
            return ClasificarExcepcion(excepcion, servidor, usuario, remitente);
        }
        catch (Exception)
        {
            // El clasificador nunca debe impedir que se reporte el error.
            return Generico(excepcion);
        }
    }

    private static string ClasificarExcepcion(Exception excepcion, string servidor, string usuario, string remitente) =>
        excepcion switch
        {
            // SmtpFailedRecipientsException hereda de SmtpFailedRecipientException, y esta de SmtpException.
            SmtpFailedRecipientException fallidos => ClasificarDestinatarios(fallidos),
            SmtpException smtp => ClasificarSmtp(smtp, servidor, usuario, remitente),
            AuthenticationException => MensajeConexionSegura,
            SocketException or IOException => MensajeConexion(servidor),
            _ => Generico(excepcion),
        };

    private static string ClasificarSmtp(SmtpException excepcion, string servidor, string usuario, string remitente)
    {
        var analizable = TextoCompleto(excepcion);

        // Fallos de transporte: el motivo real vive en InnerException.
        if (ContieneEnCadena<AuthenticationException>(excepcion))
        {
            return MensajeConexionSegura;
        }

        if (ContieneEnCadena<SocketException>(excepcion) || ContieneEnCadena<IOException>(excepcion))
        {
            return MensajeConexion(servidor);
        }

        // Autenticación. Va antes que el alias porque Gmail comparte el código 5.7.0
        // entre "Authentication Required" y el rechazo de remitente.
        if (ContieneAlgunCodigo(analizable, CodigosAutenticacion) || ContieneAlguno(analizable, FrasesAutenticacion))
        {
            return $"El servidor de correo rechazó la contraseña de la cuenta '{MostrarTexto(usuario)}'. Verifíquela; varios proveedores exigen una contraseña de aplicación.";
        }

        if (ContieneAlgunCodigo(analizable, CodigosRemitente)
            || ContieneAlguno(analizable, FrasesRemitente)
            || PareceRechazoDeRemitente(analizable))
        {
            return $"El servidor de correo no permite enviar como '{MostrarTexto(remitente)}'. Autorice esa dirección como alias de la cuenta '{MostrarTexto(usuario)}', o deje el alias vacío.";
        }

        // Relay denegado. Comparte el código 5.7.1 con el caso anterior.
        if (ContieneAlgunCodigo(analizable, CodigosRelay) || ContieneAlguno(analizable, FrasesRelay))
        {
            return "El servidor de correo no permite enviar a ese destinatario. Consulte con su administrador de correo.";
        }

        if (ContieneAlgunCodigo(analizable, CodigosDestinatario) || ContieneAlguno(analizable, FrasesDestinatario))
        {
            return "La dirección de destino no existe. Verifique que esté bien escrita.";
        }

        if (ContieneAlgunCodigo(analizable, CodigosLimite)
            || ContieneAlguno(analizable, FrasesLimite)
            || excepcion.StatusCode is SmtpStatusCode.ServiceNotAvailable
                or SmtpStatusCode.MailboxBusy
                or SmtpStatusCode.InsufficientStorage
                or SmtpStatusCode.ExceededStorageAllocation)
        {
            return "Se alcanzó el límite de envío del servidor de correo. Intente de nuevo más tarde.";
        }

        if (excepcion.StatusCode == SmtpStatusCode.MustIssueStartTlsFirst || ContieneAlguno(analizable, FrasesStartTls))
        {
            return "El servidor de correo exige una conexión segura. Verifique el puerto configurado.";
        }

        // 5.7.1 sin frase que permita distinguir la causa exacta.
        if (ContieneAlgunCodigo(analizable, CodigosNoAutorizado) || excepcion.StatusCode == SmtpStatusCode.ClientNotPermitted)
        {
            return $"El servidor de correo no autorizó el envío desde '{MostrarTexto(remitente)}'. Revise los permisos de la cuenta con su administrador de correo.";
        }

        return Generico(excepcion);
    }

    private static string ClasificarDestinatarios(SmtpFailedRecipientException excepcion)
    {
        IEnumerable<string?> candidatas = excepcion is SmtpFailedRecipientsException { InnerExceptions: { Length: > 0 } internas }
            ? internas.Select(i => i.FailedRecipient)
            : [excepcion.FailedRecipient];

        var direcciones = candidatas.Where(d => !string.IsNullOrEmpty(d)).ToArray();

        return direcciones.Length == 0
            ? "El servidor de correo rechazó la dirección de destino. Verifique que esté bien escrita."
            : $"El servidor de correo rechazó estas direcciones de destino: {string.Join(", ", direcciones)}.";
    }

    private static string MensajeConexion(string servidor) =>
        string.IsNullOrWhiteSpace(servidor)
            ? "No se pudo conectar con el servidor de correo. Verifique el nombre del servidor y el puerto."
            : $"No se pudo conectar con el servidor de correo '{servidor}'. Verifique el nombre del servidor y el puerto.";

    /// <summary>
    /// Mensaje para errores no identificados. La referencia permite que soporte relacione dos
    /// reportes del mismo problema sin exponer detalle técnico.
    /// </summary>
    private static string Generico(Exception excepcion) => $"{MensajeGenerico} (Ref. {Referencia(excepcion)})";

    private static string Referencia(Exception excepcion) =>
        excepcion is SmtpException { StatusCode: > 0 } smtp
            ? ((int)smtp.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture)
            : CodigoDeTipo(excepcion.GetType().Name);

    /// <summary>
    /// Código de cuatro dígitos derivado del nombre del tipo de excepción. No se usa
    /// <see cref="string.GetHashCode()"/> porque es aleatorio por proceso y la referencia
    /// debe ser siempre la misma.
    /// </summary>
    private static string CodigoDeTipo(string nombreTipo)
    {
        var acumulado = 0;

        foreach (var caracter in nombreTipo)
        {
            acumulado = ((acumulado * 31) + caracter) % 9000;
        }

        return (acumulado + 1000).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Mensajes de toda la cadena de excepciones en minúsculas, para clasificar aunque la
    /// respuesta del servidor venga anidada.
    /// </summary>
    private static string TextoCompleto(Exception excepcion) =>
        string.Join(' ', Cadena(excepcion).Select(e => e.Message)).ToLowerInvariant();

    private static bool ContieneEnCadena<TExcepcion>(Exception excepcion)
        where TExcepcion : Exception => Cadena(excepcion).Any(e => e is TExcepcion);

    private static IEnumerable<Exception> Cadena(Exception excepcion)
    {
        var actual = excepcion;

        for (var nivel = 0; actual is not null && nivel < ProfundidadMaxima; nivel++)
        {
            yield return actual;
            actual = actual.InnerException;
        }
    }

    /// <summary>
    /// Heurística de respaldo para rechazos de remitente cuya frase exacta no está catalogada:
    /// los proveedores cambian la redacción con frecuencia, así que se reconoce la combinación
    /// «habla del remitente» + «lo está rechazando».
    /// </summary>
    private static bool PareceRechazoDeRemitente(string textoEnMinusculas) =>
        ContieneAlguno(textoEnMinusculas, MencionesRemitente) && ContieneAlguno(textoEnMinusculas, IndicacionesRechazo);

    private static bool ContieneAlguno(string textoEnMinusculas, string[] frases) =>
        frases.Any(f => textoEnMinusculas.Contains(f, StringComparison.Ordinal));

    private static bool ContieneAlgunCodigo(string texto, string[] codigos) =>
        codigos.Any(c => ContieneCodigo(texto, c));

    /// <summary>
    /// Busca un código extendido SMTP exigiendo que el código termine ahí. No se puede usar
    /// <see cref="string.Contains(string)"/>: «5.2.2» aparece dentro de «5.2.252 SendAsDenied»
    /// (el rechazo de alias de Microsoft 365) y «5.7.1» dentro de «5.7.139»; comparar por
    /// subcadena hace que un código corto se robe los casos de uno más largo.
    /// </summary>
    private static bool ContieneCodigo(string texto, string codigo)
    {
        var desde = 0;

        while (desde <= texto.Length - codigo.Length)
        {
            var posicion = texto.IndexOf(codigo, desde, StringComparison.Ordinal);
            if (posicion < 0)
            {
                return false;
            }

            var fin = posicion + codigo.Length;
            var inicioLimpio = posicion == 0 || !EsParteDeCodigo(texto[posicion - 1]);
            var finalLimpio = fin >= texto.Length || !EsParteDeCodigo(texto[fin]);

            if (inicioLimpio && finalLimpio)
            {
                return true;
            }

            desde = posicion + 1;
        }

        return false;
    }

    private static bool EsParteDeCodigo(char caracter) => char.IsDigit(caracter) || caracter == '.';

    private static string MostrarTexto(string valor) => string.IsNullOrWhiteSpace(valor) ? "(sin dato)" : valor;
}
