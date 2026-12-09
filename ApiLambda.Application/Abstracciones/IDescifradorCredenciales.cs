namespace ApiLambda.Application.Abstracciones;

/// <summary>
/// Descifra el campo <c>credentials</c> que envían las funciones PostgreSQL: el Base64 de un mensaje
/// OpenPGP producido por <c>pgp_sym_encrypt</c> (AES-256, con MDC) con la clave compartida (ADR-022).
/// </summary>
public interface IDescifradorCredenciales
{
    /// <summary>
    /// Descifra el mensaje. Nunca lanza excepciones por datos inválidos: devuelve el motivo del rechazo.
    /// </summary>
    ResultadoDescifradoCredenciales Descifrar(string credencialesBase64);
}

/// <summary>
/// Motivo interno del rechazo. Sirve para diagnosticar en los logs; al cliente solo se le informa que las
/// credenciales no son válidas.
/// </summary>
public enum MotivoRechazoCredenciales
{
    /// <summary>El texto no es Base64.</summary>
    Base64Invalido,

    /// <summary>El mensaje o su contenido superan el tamaño admitido para unas credenciales.</summary>
    DemasiadoGrande,

    /// <summary>No es un mensaje OpenPGP cifrado con contraseña (SKESK v4 + datos cifrados) o está truncado.</summary>
    FormatoOpenPgpInvalido,

    /// <summary>El mensaje no usa AES-256 o su S2K no es el iterado y con sal de OpenPGP.</summary>
    AlgoritmoNoPermitido,

    /// <summary>Los datos cifrados no tienen protección de integridad (MDC).</summary>
    SinProteccionIntegridad,

    /// <summary>La clave no corresponde (falla la comprobación rápida de OpenPGP).</summary>
    ClaveIncorrecta,

    /// <summary>El MDC no coincide o los datos descifrados están dañados: el mensaje fue alterado.</summary>
    IntegridadFallida,

    /// <summary>El contenido descifrado no es texto UTF-8.</summary>
    ContenidoNoUtf8,
}

/// <summary>
/// Resultado de <see cref="IDescifradorCredenciales.Descifrar"/>. <see cref="ToString"/> no incluye las
/// credenciales para que no lleguen a un log por accidente.
/// </summary>
public sealed class ResultadoDescifradoCredenciales
{
    private ResultadoDescifradoCredenciales(string? json, MotivoRechazoCredenciales? motivo)
    {
        Json = json;
        Motivo = motivo;
    }

    /// <summary>JSON descifrado (texto que cifró PostgreSQL); <c>null</c> si se rechazó.</summary>
    public string? Json { get; }

    /// <summary>Motivo del rechazo; <c>null</c> si se descifró.</summary>
    public MotivoRechazoCredenciales? Motivo { get; }

    public static ResultadoDescifradoCredenciales Correcto(string json) => new(json, null);

    public static ResultadoDescifradoCredenciales Rechazado(MotivoRechazoCredenciales motivo) => new(null, motivo);

    public override string ToString() =>
        Motivo is { } motivo ? $"Rechazado ({motivo})" : "Correcto";
}
