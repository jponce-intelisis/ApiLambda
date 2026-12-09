namespace ApiLambda.Infrastructure.Seguridad;

/// <summary>
/// Clave compartida para descifrar el campo <c>credentials</c> (ADR-023, docs/CIFRADO_CREDENCIALES.md).
/// </summary>
/// <remarks>
/// Fija en el código por decisión del proyecto: debe ser idéntica a
/// la constante <c>v_clave</c> de <c>fn_encrypt_credentials</c> y <c>fn_decrypt_credentials</c> en <c>sql/postgresql/seguridad/01_credenciales.sql</c> y a
/// <c>CLAVE_CREDENCIALES</c> en <c>nucleo/Credenciales.php</c> de la versión PHP. Si se cambia, cambiarla en los
/// tres lugares y comprobarlo con <c>scripts/probar-cifrado-cruzado.sh</c>. Nunca registrarla ni devolverla.
/// </remarks>
public static class ClaveCredenciales
{
    /// <summary>Contraseña OpenPGP: ASCII imprimible sin espacios, 64 caracteres.</summary>
    public const string Valor = "kidNckto7DD0ASLPATlK086wqwGw6yqLs9VR+ixRHUwRb6KkrOrOIaSUEX0tXOx/";
}
