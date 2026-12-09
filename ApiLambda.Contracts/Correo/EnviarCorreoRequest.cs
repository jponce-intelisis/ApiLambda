namespace ApiLambda.Contracts.Correo;

/// <summary>
/// Solicitud de <c>POST /api/correo/enviar</c>. Sustituye a la función CLR
/// <c>SMTPCLR.EnvioMAIL</c>.
/// </summary>
/// <param name="Servidor">Host del servidor SMTP.</param>
/// <param name="Usuario">Cuenta con la que se autentica la conexión SMTP.</param>
/// <param name="Contrasena">Contraseña de <paramref name="Usuario"/> (en varios proveedores, contraseña de aplicación).</param>
/// <param name="Para">Destinatarios. Cada elemento admite varias direcciones separadas por <c>;</c>.</param>
/// <param name="Asunto">Asunto del mensaje.</param>
/// <param name="Cuerpo">Cuerpo del mensaje en HTML.</param>
/// <param name="Puerto">Puerto SMTP con STARTTLS; por defecto 587.</param>
/// <param name="Alias">Dirección From. Debe estar autorizada como alias de <paramref name="Usuario"/>; si se omite, se envía como <paramref name="Usuario"/>.</param>
/// <param name="Copia">Destinatarios con copia. Mismo formato que <paramref name="Para"/>.</param>
/// <param name="Adjuntos">Archivos adjuntos.</param>
public sealed record EnviarCorreoRequest(
    string Servidor,
    string Usuario,
    string Contrasena,
    IReadOnlyList<string> Para,
    string? Asunto = null,
    string? Cuerpo = null,
    int Puerto = 587,
    string? Alias = null,
    IReadOnlyList<string>? Copia = null,
    IReadOnlyList<AdjuntoCorreo>? Adjuntos = null)
{
    // El ToString generado por el record incluiría la contraseña en cualquier log.
    public override string ToString() =>
        $"{nameof(EnviarCorreoRequest)} {{ Servidor = {Servidor}, Puerto = {Puerto}, Usuario = {Usuario}, Alias = {Alias} }}";
}
