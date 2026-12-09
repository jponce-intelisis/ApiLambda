using System.Text;
using ApiLambda.Infrastructure.Seguridad;
using Org.BouncyCastle.Bcpg;
using Org.BouncyCastle.Bcpg.OpenPgp;
using Org.BouncyCastle.Security;

namespace ApiLambda.Tests.Unit.Seguridad;

/// <summary>
/// Cifrado para las pruebas del campo <c>credentials</c> (ADR-022) con la clave compartida fija (ADR-023), la
/// misma con la que PostgreSQL generó <c>vectores-postgresql.json</c>.
/// </summary>
public static class CredencialesDePrueba
{
    public const string Clave = ClaveCredenciales.Valor;

    /// <summary>
    /// Cifra como <c>fn_encrypt_credentials</c>: AES-256, S2K iterado y con sal (SHA-1), MDC y paquete literal
    /// UTF-8. Los parámetros permiten producir mensajes que la API debe rechazar.
    /// </summary>
    public static string Cifrar(
        string json,
        string clave = Clave,
        SymmetricKeyAlgorithmTag algoritmo = SymmetricKeyAlgorithmTag.Aes256,
        bool conIntegridad = true)
    {
        var contenido = Encoding.UTF8.GetBytes(json);
        using var salida = new MemoryStream();
        var generador = new PgpEncryptedDataGenerator(algoritmo, conIntegridad, new SecureRandom());
        generador.AddMethodRaw(Encoding.ASCII.GetBytes(clave), HashAlgorithmTag.Sha1);
        using (var cifrado = generador.Open(salida, new byte[4096]))
        {
            var literal = new PgpLiteralDataGenerator();
            using var datos = literal.Open(cifrado, PgpLiteralData.Utf8, string.Empty, contenido.Length, DateTime.UtcNow);
            datos.Write(contenido);
        }

        return Convert.ToBase64String(salida.ToArray());
    }
}

