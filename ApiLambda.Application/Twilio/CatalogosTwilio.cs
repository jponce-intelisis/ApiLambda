namespace ApiLambda.Application.Twilio;

/// <summary>
/// Tipos de archivo para mensajes de Twilio, copiados de <c>TwilioWhatsappService</c> del CLR
/// (<c>AllowedMimeTypes</c> y <c>GetMimeFromUrl</c>).
/// </summary>
internal static class CatalogosTwilio
{
    /// <summary>Tipos que Twilio acepta en <c>MediaUrl</c>. <c>image/webp</c> queda fuera, como en el CLR (solo stickers).</summary>
    public static readonly HashSet<string> TiposPermitidos = new(StringComparer.OrdinalIgnoreCase)
    {
        // Imágenes
        "image/jpeg", "image/jpg", "image/gif", "image/png",
        "image/heic", "image/heif", "image/tiff", "image/bmp",

        // Video
        "video/mpeg4", "video/mp4", "video/mpeg", "video/webm",
        "video/quicktime", "video/3gpp", "video/3gpp2", "video/3gpp-tt",
        "video/h261", "video/h263", "video/h263-1998", "video/h263-2000",
        "video/h264", "video/h265",

        // Audio
        "audio/ogg", "audio/mpeg", "audio/mp4", "audio/mp3",
        "audio/3gpp", "audio/3gpp2", "audio/basic", "audio/l24",
        "audio/vnd.rn-realaudio", "audio/vnd.wave", "audio/ac3",
        "audio/webm", "audio/amr-nb", "audio/amr",

        // Texto
        "text/vcard", "text/x-vcard", "text/directory", "text/csv",
        "text/richtext", "text/rtf", "text/calendar",

        // Aplicación
        "application/pdf", "application/vcard",
        "application/msword", "application/vnd.ms-excel",
        "application/vnd.ms-powerpoint",
        "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
    };

    /// <summary>Tipo MIME por extensión (con punto), o <see langword="null"/> si no se reconoce.</summary>
    public static string? TipoPorExtension(string? extension) => extension?.ToUpperInvariant() switch
    {
        ".JPEG" or ".JPG" => "image/jpeg",
        ".GIF" => "image/gif",
        ".PNG" => "image/png",
        ".HEIC" => "image/heic",
        ".HEIF" => "image/heif",
        ".TIFF" or ".TIF" => "image/tiff",
        ".BMP" => "image/bmp",
        ".WEBP" => "image/webp",

        ".MP4" => "video/mp4",
        ".MPEG" or ".MPG" => "video/mpeg",
        ".WEBM" => "video/webm",
        ".MOV" => "video/quicktime",
        ".3GP" => "video/3gpp",
        ".3G2" => "video/3gpp2",

        ".OGG" => "audio/ogg",
        ".MP3" => "audio/mpeg",
        ".WAV" => "audio/vnd.wave",
        ".M4A" => "audio/mp4",
        ".AMR" => "audio/amr",

        ".VCF" => "text/vcard",
        ".CSV" => "text/csv",
        ".RTF" => "text/rtf",

        ".PDF" => "application/pdf",
        ".DOC" => "application/msword",
        ".DOCX" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".XLS" => "application/vnd.ms-excel",
        ".XLSX" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ".PPT" => "application/vnd.ms-powerpoint",
        ".PPTX" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        _ => null,
    };
}
