using ApiLambda.Contracts.Correo;

namespace ApiLambda.Application.Abstracciones;

/// <summary>
/// Mensaje ya validado y normalizado que se entrega a <see cref="IEnviadorCorreo"/>.
/// </summary>
/// <param name="Remitente">Dirección From: el alias si se indicó, si no la cuenta autenticada.</param>
/// <param name="Para">Destinatarios sin duplicados, una dirección por elemento.</param>
/// <param name="Copia">Destinatarios con copia sin duplicados, una dirección por elemento.</param>
public sealed record MensajeCorreo(
    string Servidor,
    int Puerto,
    string Usuario,
    string Contrasena,
    string Remitente,
    IReadOnlyList<string> Para,
    IReadOnlyList<string> Copia,
    string Asunto,
    string Cuerpo,
    IReadOnlyList<AdjuntoCorreo> Adjuntos)
{
    // El ToString generado por el record incluiría la contraseña en cualquier log.
    public override string ToString() =>
        $"{nameof(MensajeCorreo)} {{ Servidor = {Servidor}, Puerto = {Puerto}, Usuario = {Usuario}, Remitente = {Remitente} }}";
}
