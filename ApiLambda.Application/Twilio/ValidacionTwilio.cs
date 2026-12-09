using System.Text.Json;
using System.Text.RegularExpressions;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Twilio;

namespace ApiLambda.Application.Twilio;

/// <summary>
/// Validaciones y normalizaciones comunes a los casos de uso de Twilio. Acumula los errores por campo
/// para devolverlos todos a la vez.
/// </summary>
internal sealed partial class ValidacionTwilio
{
    /// <summary>Límite de Twilio para el parámetro <c>Body</c>.</summary>
    public const int LongitudMaximaTexto = 1600;

    /// <summary>Archivos por mensaje que admite Twilio (el CLR tomaba los 10 primeros).</summary>
    public const int MaximoArchivos = 10;

    private const string PrefijoWhatsapp = "whatsapp:";

    private readonly Dictionary<string, List<string>> _errores = [];

    public bool HayErrores => _errores.Count > 0;

    public SolicitudTwilioInvalida<MensajeTwilioResponse> ComoResultado() =>
        new(_errores.ToDictionary(e => e.Key, e => e.Value.ToArray()));

    public void Agregar(string campo, string mensaje)
    {
        if (!_errores.TryGetValue(campo, out var mensajes))
        {
            mensajes = [];
            _errores[campo] = mensajes;
        }

        mensajes.Add(mensaje);
    }

    /// <summary>
    /// Account SID y Auth Token. El Account SID forma parte de la URL de Twilio, por lo que solo se
    /// admite su formato (el CLR lo ponía en la ruta sin validarlo).
    /// </summary>
    public CredencialesTwilio Credenciales(string? accountSid, string? authToken)
    {
        var sid = accountSid?.Trim() ?? string.Empty;
        if (sid.Length == 0)
        {
            Agregar("accountSid", "No se indicó el Account SID de Twilio.");
        }
        else if (!FormatoAccountSid().IsMatch(sid))
        {
            Agregar("accountSid", $"El Account SID '{sid}' no es válido; empieza con AC y le siguen 32 caracteres hexadecimales.");
        }

        var token = authToken?.Trim() ?? string.Empty;
        if (token.Length == 0)
        {
            Agregar("authToken", "No se indicó el Auth Token de Twilio.");
        }

        return new CredencialesTwilio(sid, token);
    }

    /// <summary>
    /// Número de WhatsApp en E.164, con o sin el prefijo <c>whatsapp:</c> y separadores; se devuelve con
    /// el prefijo (el CLR lo añadía siempre, aunque ya viniera).
    /// </summary>
    public string NumeroWhatsapp(string campo, string? valor, string descripcion)
    {
        var texto = valor?.Trim() ?? string.Empty;
        if (texto.StartsWith(PrefijoWhatsapp, StringComparison.OrdinalIgnoreCase))
        {
            texto = texto[PrefijoWhatsapp.Length..].Trim();
        }

        if (texto.Length == 0)
        {
            Agregar(campo, $"No se indicó el {descripcion}.");
            return string.Empty;
        }

        var numero = SinSeparadores(texto);
        if (!FormatoE164().IsMatch(numero))
        {
            Agregar(campo, $"El {descripcion} '{texto}' no es válido. Use el formato internacional con +, por ejemplo: +5215512345678.");
        }

        return PrefijoWhatsapp + numero;
    }

    /// <summary>
    /// Celular de México para plantillas, como <c>FormatearNumeroMexico</c> del CLR: 10 dígitos con o sin
    /// <c>52</c>/<c>521</c>, enviado como <c>+521</c> + 10 dígitos. A diferencia del CLR, el <c>52</c> solo
    /// se quita si sobra (un número de 10 dígitos que empieza con 52 ya no se recorta).
    /// </summary>
    public string NumeroWhatsappMexico(string campo, string? valor)
    {
        var texto = valor?.Trim() ?? string.Empty;
        if (texto.Length == 0)
        {
            Agregar(campo, "No se indicó el número de destino.");
            return string.Empty;
        }

        var digitos = new string([.. texto.Where(char.IsAsciiDigit)]);
        var nacional = digitos switch
        {
            { Length: 13 } when digitos.StartsWith("521", StringComparison.Ordinal) => digitos[3..],
            { Length: 12 } when digitos.StartsWith("52", StringComparison.Ordinal) => digitos[2..],
            { Length: 11 } when digitos.StartsWith('1') => digitos[1..],
            { Length: 10 } => digitos,
            _ => null,
        };

        if (nacional is null)
        {
            Agregar(campo, $"El número de destino '{texto}' no es válido; debe tener 10 dígitos (celular de México), con o sin 52 al inicio.");
            return string.Empty;
        }

        return $"{PrefijoWhatsapp}+521{nacional}";
    }

    /// <summary>Número de origen de SMS: E.164 o remitente alfanumérico (hasta 11 caracteres).</summary>
    public string NumeroOrigenSms(string campo, string? valor)
    {
        var texto = valor?.Trim() ?? string.Empty;
        if (texto.Length == 0)
        {
            Agregar(campo, "No se indicó el número de origen.");
            return string.Empty;
        }

        if (RemitenteAlfanumerico().IsMatch(texto))
        {
            return texto;
        }

        var numero = SinSeparadores(texto);
        if (!FormatoE164().IsMatch(numero))
        {
            Agregar(campo, $"El número de origen '{texto}' no es válido. Use el número de Twilio en formato internacional con +, por ejemplo: +14155238886.");
        }

        return numero;
    }

    /// <summary>
    /// Número de destino de SMS. Como en el CLR no se exige el +: Twilio completa algunos números
    /// nacionales. Solo se quitan los separadores y se rechaza lo que no es un número.
    /// </summary>
    public string NumeroDestinoSms(string campo, string? valor)
    {
        var texto = valor?.Trim() ?? string.Empty;
        if (texto.Length == 0)
        {
            Agregar(campo, "No se indicó el número de destino.");
            return string.Empty;
        }

        var numero = SinSeparadores(texto);
        if (!NumeroTelefonico().IsMatch(numero))
        {
            Agregar(campo, $"El número de destino '{texto}' no es válido. Use el formato internacional con +, por ejemplo: +5215512345678.");
        }

        return numero;
    }

    /// <summary>Texto opcional; <see langword="null"/> si viene vacío.</summary>
    public string? Texto(string campo, string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        if (valor.Length > LongitudMaximaTexto)
        {
            Agregar(campo, $"El mensaje tiene {valor.Length} caracteres; Twilio admite hasta {LongitudMaximaTexto}.");
        }

        return valor;
    }

    /// <summary>
    /// URL de archivos separadas por <c>;</c>, como <c>Auth.SendCampaingTwilio</c>. Se valida el tipo
    /// con la extensión de la ruta y la lista de tipos del CLR; a diferencia del CLR, la consulta de la
    /// URL (<c>?token=…</c>) no impide reconocer la extensión.
    /// </summary>
    public List<Uri> Archivos(string campo, string? valor)
    {
        var archivos = new List<Uri>();
        var elementos = (valor ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (elementos.Length > MaximoArchivos)
        {
            Agregar(campo, $"Se indicaron {elementos.Length} archivos; Twilio admite hasta {MaximoArchivos} por mensaje.");
        }

        foreach (var elemento in elementos)
        {
            if (!Uri.TryCreate(elemento, UriKind.Absolute, out var url) || (url.Scheme != Uri.UriSchemeHttps && url.Scheme != Uri.UriSchemeHttp))
            {
                Agregar(campo, $"'{elemento}' no es una URL http(s) válida. Twilio descarga el archivo desde una URL pública.");
                continue;
            }

            var tipo = CatalogosTwilio.TipoPorExtension(Path.GetExtension(url.AbsolutePath));
            if (tipo is null || !CatalogosTwilio.TiposPermitidos.Contains(tipo))
            {
                Agregar(campo, $"El archivo '{elemento}' no es un tipo permitido por Twilio. MIME detectado: {tipo ?? "desconocido"}.");
                continue;
            }

            archivos.Add(url);
        }

        return archivos;
    }

    /// <summary>
    /// Variables de la plantilla: objeto JSON cuyos valores se envían como texto (Twilio espera
    /// <c>{"1":"valor"}</c>). Como el CLR (que lo leía como <c>Dictionary&lt;string,string&gt;</c>), admite
    /// números y booleanos y rechaza objetos y listas. <see langword="null"/> si no hay variables.
    /// </summary>
    public string? Variables(string campo, string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        try
        {
            using var documento = JsonDocument.Parse(valor);
            if (documento.RootElement.ValueKind != JsonValueKind.Object)
            {
                Agregar(campo, "Las variables de la plantilla deben ser un objeto JSON, por ejemplo: {\"1\":\"Alfredo\",\"2\":\"FOLIO-123\"}.");
                return null;
            }

            var variables = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var propiedad in documento.RootElement.EnumerateObject())
            {
                string? texto = propiedad.Value.ValueKind switch
                {
                    JsonValueKind.String => propiedad.Value.GetString(),
                    JsonValueKind.Number => propiedad.Value.GetRawText(),
                    JsonValueKind.True => "true",
                    JsonValueKind.False => "false",
                    JsonValueKind.Null => string.Empty,
                    _ => null,
                };

                if (texto is null)
                {
                    Agregar(campo, $"La variable '{propiedad.Name}' de la plantilla debe ser un texto o un número.");
                    continue;
                }

                variables[propiedad.Name] = texto;
            }

            return variables.Count == 0 ? null : JsonSerializer.Serialize(variables);
        }
        catch (JsonException)
        {
            Agregar(campo, "Las variables de la plantilla no son un JSON válido. Ejemplo: {\"1\":\"Alfredo\",\"2\":\"FOLIO-123\"}.");
            return null;
        }
    }

    /// <summary>Content SID de una plantilla de Twilio Content.</summary>
    public string PlantillaSid(string campo, string? valor)
    {
        var texto = valor?.Trim() ?? string.Empty;
        if (texto.Length == 0)
        {
            Agregar(campo, "No se indicó el ContentSid (HX…) de la plantilla.");
        }
        else if (!FormatoContentSid().IsMatch(texto))
        {
            Agregar(campo, $"El ContentSid '{texto}' no es válido; empieza con HX y le siguen 32 caracteres hexadecimales.");
        }

        return texto;
    }

    // Espacios, guiones, puntos y paréntesis: "+52 (55) 1234-5678" → "+525512345678".
    private static string SinSeparadores(string numero) =>
        new([.. numero.Where(c => c is not (' ' or '-' or '.' or '(' or ')'))]);

    [GeneratedRegex("^AC[0-9a-fA-F]{32}$")]
    private static partial Regex FormatoAccountSid();

    [GeneratedRegex("^HX[0-9a-fA-F]{32}$")]
    private static partial Regex FormatoContentSid();

    [GeneratedRegex(@"^\+[1-9][0-9]{6,14}$")]
    private static partial Regex FormatoE164();

    [GeneratedRegex(@"^\+?[0-9]{7,15}$")]
    private static partial Regex NumeroTelefonico();

    // Remitente alfanumérico de SMS: hasta 11 letras, dígitos o espacios, con al menos una letra.
    [GeneratedRegex("^(?=.*[A-Za-z])[A-Za-z0-9 ]{1,11}$")]
    private static partial Regex RemitenteAlfanumerico();
}
