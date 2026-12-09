using System.Globalization;
using System.Net.Mail;
using System.Text;
using ApiLambda.Application.Abstracciones;

namespace ApiLambda.Infrastructure.Correo;

/// <summary>
/// Construye el mensaje RFC 5322 (MIME) que se sube a Gmail, con las reglas de codificación de
/// <c>GmailWorkspace.CreateMimeMessage</c>: cuerpo HTML en Base64, cabeceras no ASCII como encoded-words
/// (RFC 2047) y nombres de adjunto no ASCII con <c>filename*</c> (RFC 2231).
/// </summary>
/// <remarks>
/// Diferencias con el CLR: saltos de línea CRLF en cualquier sistema operativo (<c>AppendLine</c> usa
/// LF en Linux), límite de partes aleatorio, tipo MIME del adjunto según su extensión en lugar de
/// <c>application/octet-stream</c> fijo y sin saltos de línea en asunto y nombres (evita inyectar cabeceras).
/// </remarks>
public static class MensajeMimeGmail
{
    private const string Crlf = "\r\n";

    // RFC 5322 recomienda líneas de hasta 78 caracteres y prohíbe más de 998.
    private const int LongitudMaximaCabeceraAscii = 900;

    // ~39 bytes por trozo deja cada encoded-word holgadamente bajo 75 caracteres (CLR).
    private const int BytesPorEncodedWord = 39;

    public static byte[] Crear(MensajeGmail mensaje, string limite)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        ArgumentException.ThrowIfNullOrWhiteSpace(limite);

        var mime = new StringBuilder();
        mime.Append("From: ").Append(FormatearDireccion(mensaje.Remitente)).Append(Crlf);
        mime.Append("To: ").Append(string.Join("," + Crlf + " ", mensaje.Para.Select(FormatearDireccion))).Append(Crlf);
        mime.Append("Subject: ").Append(CodificarCabecera(SinSaltos(mensaje.Asunto))).Append(Crlf);
        mime.Append("MIME-Version: 1.0").Append(Crlf);

        if (mensaje.Adjuntos.Count == 0)
        {
            AgregarCuerpo(mime, mensaje.Cuerpo);
        }
        else
        {
            mime.Append("Content-Type: multipart/mixed; boundary=\"").Append(limite).Append('"').Append(Crlf);
            mime.Append(Crlf);

            mime.Append("--").Append(limite).Append(Crlf);
            AgregarCuerpo(mime, mensaje.Cuerpo);

            foreach (var adjunto in mensaje.Adjuntos)
            {
                mime.Append("--").Append(limite).Append(Crlf);
                AgregarAdjunto(mime, adjunto.Nombre, adjunto.Contenido);
            }

            mime.Append("--").Append(limite).Append("--").Append(Crlf);
        }

        // Todo es ASCII salvo una dirección internacionalizada (EAI), que Gmail acepta en UTF-8.
        return Encoding.UTF8.GetBytes(mime.ToString());
    }

    /// <summary>
    /// Codifica una cabecera no ASCII con RFC 2047 (UTF-8, Base64) en encoded-words cortos plegados
    /// con CRLF + espacio, sin partir un carácter. Las cabeceras ASCII se dejan igual.
    /// </summary>
    public static string CodificarCabecera(string valor)
    {
        if (string.IsNullOrEmpty(valor) || (Ascii.IsValid(valor) && valor.Length <= LongitudMaximaCabeceraAscii))
        {
            return valor;
        }

        var palabras = new List<string>();
        var trozo = new List<byte>(BytesPorEncodedWord + 4);

        var elementos = StringInfo.GetTextElementEnumerator(valor);
        while (elementos.MoveNext())
        {
            var bytes = Encoding.UTF8.GetBytes(elementos.GetTextElement());
            if (trozo.Count > 0 && trozo.Count + bytes.Length > BytesPorEncodedWord)
            {
                palabras.Add(EncodedWord(trozo));
                trozo.Clear();
            }

            trozo.AddRange(bytes);
        }

        if (trozo.Count > 0)
        {
            palabras.Add(EncodedWord(trozo));
        }

        return string.Join(Crlf + " ", palabras);
    }

    /// <summary>
    /// <c>correo</c> o <c>Nombre &lt;correo&gt;</c>, con el nombre codificado o entre comillas según haga falta.
    /// </summary>
    public static string FormatearDireccion(string direccion)
    {
        var correo = new MailAddress(direccion);
        if (string.IsNullOrWhiteSpace(correo.DisplayName))
        {
            return correo.Address;
        }

        var nombre = SinSaltos(correo.DisplayName).Trim();
        if (!Ascii.IsValid(nombre))
        {
            return $"{CodificarCabecera(nombre)} <{correo.Address}>";
        }

        return nombre.Any(c => "()<>[]:;@\\,.\"".Contains(c, StringComparison.Ordinal))
            ? $"\"{nombre.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)}\" <{correo.Address}>"
            : $"{nombre} <{correo.Address}>";
    }

    private static void AgregarCuerpo(StringBuilder mime, string cuerpoHtml)
    {
        // Cuerpo siempre en Base64: ningún relay puede romper los acentos (CLR).
        mime.Append("Content-Type: text/html; charset=UTF-8").Append(Crlf);
        mime.Append("Content-Transfer-Encoding: base64").Append(Crlf);
        mime.Append(Crlf);
        mime.Append(Base64Mime(Encoding.UTF8.GetBytes(cuerpoHtml))).Append(Crlf);
    }

    private static void AgregarAdjunto(StringBuilder mime, string nombreOriginal, byte[] contenido)
    {
        var nombre = SanearNombreArchivo(nombreOriginal);
        var tipo = TiposMime.Obtener(nombre);

        if (Ascii.IsValid(nombre))
        {
            mime.Append("Content-Type: ").Append(tipo).Append("; name=\"").Append(nombre).Append('"').Append(Crlf);
            mime.Append("Content-Transfer-Encoding: base64").Append(Crlf);
            mime.Append("Content-Disposition: attachment; filename=\"").Append(nombre).Append('"').Append(Crlf);
        }
        else
        {
            // name con RFC 2047 para clientes antiguos; filename* con RFC 2231 para los actuales.
            mime.Append("Content-Type: ").Append(tipo).Append("; name=\"").Append(CodificarCabecera(nombre)).Append('"').Append(Crlf);
            mime.Append("Content-Transfer-Encoding: base64").Append(Crlf);
            mime.Append("Content-Disposition: attachment; filename*=UTF-8''").Append(CodificarNombreRfc2231(nombre)).Append(Crlf);
        }

        mime.Append(Crlf);
        mime.Append(Base64Mime(contenido)).Append(Crlf);
    }

    // Base64 en líneas de 76 caracteres separadas por CRLF.
    private static string Base64Mime(byte[] bytes) => Convert.ToBase64String(bytes, Base64FormattingOptions.InsertLineBreaks);

    private static string EncodedWord(List<byte> bytes) => $"=?UTF-8?B?{Convert.ToBase64String([.. bytes])}?=";

    // Percent-encoding UTF-8 de RFC 2231/5987 para filename*.
    private static string CodificarNombreRfc2231(string nombre)
    {
        var resultado = new StringBuilder();
        foreach (var b in Encoding.UTF8.GetBytes(nombre))
        {
            if (char.IsAsciiLetterOrDigit((char)b) || "!#$&+-.^_`|~".Contains((char)b, StringComparison.Ordinal))
            {
                resultado.Append((char)b);
            }
            else
            {
                resultado.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return resultado.ToString();
    }

    // Comillas dobles y caracteres de control romperían la cabecera (CLR: SanitizeFileName).
    private static string SanearNombreArchivo(string nombre) =>
        new string([.. nombre.Select(c => c == '"' ? '\'' : char.IsControl(c) ? ' ' : c)]).Trim();

    private static string SinSaltos(string valor) => valor.ReplaceLineEndings(" ");
}
