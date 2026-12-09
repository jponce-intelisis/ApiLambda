using System.Security.Cryptography;
using System.Text.Json;

namespace ApiLambda.Tests.Unit.Correo;

/// <summary>
/// Clave JSON de una cuenta de servicio de Google con una clave RSA generada para las pruebas.
/// </summary>
internal static class CuentaServicioDePrueba
{
    public const string ClientEmail = "envios@proyecto-prueba.iam.gserviceaccount.com";

    private static readonly Lazy<RSA> Clave = new(() => RSA.Create(2048));

    /// <summary>Clave privada PKCS#8 en PEM, como <c>private_key</c> del JSON que descarga Google Cloud.</summary>
    public static string ClavePrivada => Clave.Value.ExportPkcs8PrivateKeyPem();

    public static RSA ClavePublica
    {
        get
        {
            var publica = RSA.Create();
            publica.ImportParameters(Clave.Value.ExportParameters(includePrivateParameters: false));
            return publica;
        }
    }

    public static string Json(string? tipo = "service_account", string? clientEmail = ClientEmail, string? clavePrivada = null) =>
        JsonSerializer.Serialize(new Dictionary<string, string?>
        {
            ["type"] = tipo,
            ["project_id"] = "proyecto-prueba",
            ["private_key_id"] = "0123456789abcdef",
            ["private_key"] = clavePrivada ?? ClavePrivada,
            ["client_email"] = clientEmail,
            ["token_uri"] = "https://oauth2.googleapis.com/token",
        });
}
