#:project ../../ApiLambda.Infrastructure/ApiLambda.Infrastructure.csproj

// Paso 2 (C#) de la prueba cruzada de cifrado de credenciales (ADR-022), como aplicación de un solo archivo:
//
//   dotnet run scripts/prueba-cruzada/prueba-csharp.cs -- postgresql.json csharp.tsv
//
// 1. Descifra con DescifradorCredencialesOpenPgp (el mismo componente de la API) los mensajes que produjo
//    PostgreSQL y compara el JSON byte a byte con el original.
// 2. Cifra cada caso con BouncyCastle en el formato de pgp_sym_encrypt y lo escribe en el TSV de salida para
//    que PostgreSQL lo descifre (paso 3).
//
// Usa la clave fija de la API (ClaveCredenciales.Valor): si difiere de la de PostgreSQL, falla con ClaveIncorrecta.
using System.Text;
using System.Text.Json;
using ApiLambda.Infrastructure.Seguridad;
using Org.BouncyCastle.Bcpg;
using Org.BouncyCastle.Bcpg.OpenPgp;
using Org.BouncyCastle.Security;

if (args.Length != 2)
{
    Console.Error.WriteLine("Uso: dotnet run prueba-csharp.cs -- <postgresql.json> <salida.tsv>");
    return 2;
}

const string clave = ClaveCredenciales.Valor;
var descifrador = new DescifradorCredencialesOpenPgp(clave);

using var casos = JsonDocument.Parse(File.ReadAllBytes(args[0]));
var correctos = 0;
var total = 0;
var salida = new StringBuilder();

foreach (var caso in casos.RootElement.EnumerateArray())
{
    var nombre = caso.GetProperty("nombre").GetString()!;
    var original = caso.GetProperty("credenciales").GetString()!;
    var resultado = descifrador.Descifrar(caso.GetProperty("cifrado").GetString()!);

    total++;
    if (string.Equals(resultado.Json, original, StringComparison.Ordinal))
    {
        correctos++;
    }
    else
    {
        Console.Error.WriteLine($"  FALLA {nombre}: {resultado.Motivo?.ToString() ?? "el JSON descifrado no coincide"}");
    }

    salida.Append("csharp\t").Append(nombre).Append('\t').Append(Cifrar(original, clave)).Append('\n');
}

File.WriteAllText(args[1], salida.ToString());
Console.WriteLine($"C# descifra PostgreSQL: {correctos}/{total}");
return correctos == total && total > 0 ? 0 : 1;

// Mismo formato que fn_encrypt_credentials: AES-256, S2K iterado y con sal (SHA-1), MDC, literal UTF-8.
static string Cifrar(string json, string clave)
{
    var contenido = Encoding.UTF8.GetBytes(json);
    using var mensaje = new MemoryStream();
    var generador = new PgpEncryptedDataGenerator(SymmetricKeyAlgorithmTag.Aes256, true, new SecureRandom());
    generador.AddMethodRaw(Encoding.ASCII.GetBytes(clave), HashAlgorithmTag.Sha1);
    using (var cifrado = generador.Open(mensaje, new byte[4096]))
    {
        var literal = new PgpLiteralDataGenerator();
        using var datos = literal.Open(cifrado, PgpLiteralData.Utf8, string.Empty, contenido.Length, DateTime.UtcNow);
        datos.Write(contenido);
    }

    return Convert.ToBase64String(mensaje.ToArray());
}
