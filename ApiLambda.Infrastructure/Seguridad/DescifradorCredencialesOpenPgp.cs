using System.Security.Cryptography;
using System.Text;
using ApiLambda.Application.Abstracciones;
using Org.BouncyCastle.Bcpg;
using Org.BouncyCastle.Bcpg.OpenPgp;

namespace ApiLambda.Infrastructure.Seguridad;

/// <summary>
/// Descifra con BouncyCastle (OpenPGP, RFC 4880) los mensajes de <c>pgp_sym_encrypt</c> de pgcrypto.
/// </summary>
/// <remarks>
/// <para>
/// El resultado de <c>pgp_sym_encrypt</c> no es un bloque AES: es un mensaje OpenPGP con un paquete SKESK
/// (derivación S2K iterada y con sal) y un paquete de datos cifrados en el modo CFB de OpenPGP con MDC
/// (SHA-1 de integridad). Por eso no se usan <see cref="Aes"/> ni <see cref="AesGcm"/>.
/// </para>
/// <para>
/// Se admite exactamente lo que produce <c>fn_encrypt_credentials</c> (ver
/// <c>sql/postgresql/seguridad/01_credenciales.sql</c>): un único SKESK v4 sin clave de sesión cifrada,
/// AES-256, S2K iterado y con sal, y datos con MDC. La contraseña se usa como bytes ASCII
/// (<see cref="PgpPbeEncryptedData.GetDataStreamRaw"/>), igual que pgcrypto y PHP. Se aceptan paquetes
/// literales de texto o binarios y, por compatibilidad con otras bibliotecas, datos comprimidos (con el mismo
/// límite de tamaño).
/// </para>
/// </remarks>
public sealed class DescifradorCredencialesOpenPgp : IDescifradorCredenciales
{
    /// <summary>Longitud máxima del Base64 recibido: unas credenciales ocupan pocos KB.</summary>
    public const int LongitudMaximaBase64 = 64 * 1024;

    /// <summary>Tamaño máximo del JSON descifrado (también limita la descompresión).</summary>
    public const int LongitudMaximaContenido = 32 * 1024;

    /// <summary>
    /// Máximo de bytes procesados por el S2K: pgcrypto elige al azar de 65536 a 253952; el límite evita
    /// derivaciones costosas con mensajes fabricados (el mismo valor que la versión PHP).
    /// </summary>
    public const long IteracionesMaximasS2k = 8 * 1024 * 1024;

    private static readonly UTF8Encoding Utf8Estricto = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly byte[] clave;

    /// <param name="claveCompartida">
    /// Contraseña OpenPGP (en la API, <see cref="ClaveCredenciales.Valor"/>); las pruebas usan otras.
    /// </param>
    public DescifradorCredencialesOpenPgp(string claveCompartida)
    {
        ArgumentException.ThrowIfNullOrEmpty(claveCompartida);
        clave = Encoding.ASCII.GetBytes(claveCompartida);
    }

    public ResultadoDescifradoCredenciales Descifrar(string credencialesBase64)
    {
        ArgumentNullException.ThrowIfNull(credencialesBase64);

        if (credencialesBase64.Length > LongitudMaximaBase64)
        {
            return ResultadoDescifradoCredenciales.Rechazado(MotivoRechazoCredenciales.DemasiadoGrande);
        }

        byte[] mensaje;
        try
        {
            mensaje = Convert.FromBase64String(credencialesBase64);
        }
        catch (FormatException)
        {
            return ResultadoDescifradoCredenciales.Rechazado(MotivoRechazoCredenciales.Base64Invalido);
        }

        if (ValidarCabecera(mensaje) is { } motivoCabecera)
        {
            return ResultadoDescifradoCredenciales.Rechazado(motivoCabecera);
        }

        PgpPbeEncryptedData cifrado;
        try
        {
            if (new PgpObjectFactory(mensaje).NextPgpObject() is not PgpEncryptedDataList { Count: 1 } lista
                || lista[0] is not PgpPbeEncryptedData pbe)
            {
                return ResultadoDescifradoCredenciales.Rechazado(MotivoRechazoCredenciales.FormatoOpenPgpInvalido);
            }

            cifrado = pbe;
        }
        catch (Exception ex) when (EsErrorDeDatos(ex))
        {
            return ResultadoDescifradoCredenciales.Rechazado(MotivoRechazoCredenciales.FormatoOpenPgpInvalido);
        }

        if (!cifrado.IsIntegrityProtected())
        {
            return ResultadoDescifradoCredenciales.Rechazado(MotivoRechazoCredenciales.SinProteccionIntegridad);
        }

        if (cifrado.Algorithm != SymmetricKeyAlgorithmTag.Aes256)
        {
            return ResultadoDescifradoCredenciales.Rechazado(MotivoRechazoCredenciales.AlgoritmoNoPermitido);
        }

        Stream claro;
        try
        {
            claro = cifrado.GetDataStreamRaw(clave);
        }
        catch (PgpDataValidationException)
        {
            // Los dos bytes de comprobación rápida no coinciden: la clave no es la correcta.
            return ResultadoDescifradoCredenciales.Rechazado(MotivoRechazoCredenciales.ClaveIncorrecta);
        }
        catch (Exception ex) when (EsErrorDeDatos(ex))
        {
            return ResultadoDescifradoCredenciales.Rechazado(MotivoRechazoCredenciales.FormatoOpenPgpInvalido);
        }

        byte[] contenido = [];
        try
        {
            using (claro)
            {
                var resultadoLectura = LeerLiteral(claro, out contenido);
                if (resultadoLectura is { } motivoLectura)
                {
                    return ResultadoDescifradoCredenciales.Rechazado(motivoLectura);
                }

                // El MDC se comprueba después de leer todo el contenido y antes de usarlo.
                if (!cifrado.Verify())
                {
                    return ResultadoDescifradoCredenciales.Rechazado(MotivoRechazoCredenciales.IntegridadFallida);
                }
            }

            var texto = Utf8Estricto.GetString(contenido);
            return ResultadoDescifradoCredenciales.Correcto(texto.StartsWith('﻿') ? texto[1..] : texto);
        }
        catch (DecoderFallbackException)
        {
            return ResultadoDescifradoCredenciales.Rechazado(MotivoRechazoCredenciales.ContenidoNoUtf8);
        }
        catch (Exception ex) when (EsErrorDeDatos(ex))
        {
            // Paquetes internos dañados: datos alterados (o, con probabilidad 1/65536, una clave
            // incorrecta que superó la comprobación rápida).
            return ResultadoDescifradoCredenciales.Rechazado(MotivoRechazoCredenciales.IntegridadFallida);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(contenido);
        }
    }

    /// <summary>
    /// Exige la estructura exacta de <c>pgp_sym_encrypt</c>: un SKESK v4 con AES-256, S2K iterado y con sal (con límite de
    /// iteraciones) y sin clave de sesión cifrada (descarta, por ejemplo, S2K Argon2 con parámetros de memoria arbitrarios),
    /// seguido solo de un paquete de datos cifrados con MDC versión 1.
    /// </summary>
    private static MotivoRechazoCredenciales? ValidarCabecera(byte[] mensaje)
    {
        try
        {
            using var entrada = new BcpgInputStream(new MemoryStream(mensaje, writable: false));
            if (entrada.ReadPacket() is not SymmetricKeyEncSessionPacket { Version: SymmetricKeyEncSessionPacket.Version4 } sesion)
            {
                return MotivoRechazoCredenciales.FormatoOpenPgpInvalido;
            }

            var secKeyData = sesion.GetSecKeyData();
            if (sesion.EncAlgorithm != SymmetricKeyAlgorithmTag.Aes256
                || sesion.S2k.Type != S2k.SaltedAndIterated
                || sesion.S2k.IterationCount > IteracionesMaximasS2k
                || secKeyData is { Length: > 0 })
            {
                return MotivoRechazoCredenciales.AlgoritmoNoPermitido;
            }

            // Segundo y último paquete: datos cifrados con MDC, versión 1. La versión no está cubierta por el
            // MDC y BouncyCastle no la comprueba; tampoco se admiten bytes después del paquete.
            switch (entrada.ReadPacket())
            {
                case SymmetricEncIntegrityPacket { Version: SymmetricEncIntegrityPacket.Version1 } datos:
                    datos.GetInputStream().ReadAll();
                    return entrada.ReadByte() < 0 ? null : MotivoRechazoCredenciales.FormatoOpenPgpInvalido;
                case SymmetricEncDataPacket:
                    return MotivoRechazoCredenciales.SinProteccionIntegridad;
                default:
                    return MotivoRechazoCredenciales.FormatoOpenPgpInvalido;
            }
        }
        catch (Exception ex) when (EsErrorDeDatos(ex))
        {
            return MotivoRechazoCredenciales.FormatoOpenPgpInvalido;
        }
    }

    private static MotivoRechazoCredenciales? LeerLiteral(Stream claro, out byte[] contenido)
    {
        contenido = [];
        var objeto = new PgpObjectFactory(claro).NextPgpObject();
        if (objeto is PgpCompressedData comprimido)
        {
            objeto = new PgpObjectFactory(comprimido.GetDataStream()).NextPgpObject();
        }

        if (objeto is not PgpLiteralData literal)
        {
            return MotivoRechazoCredenciales.IntegridadFallida;
        }

        // Se lee un byte más del máximo para detectar contenido demasiado grande sin cargarlo completo.
        var bufer = new byte[LongitudMaximaContenido + 1];
        var total = 0;
        using var datos = literal.GetInputStream();
        int leidos;
        while (total < bufer.Length && (leidos = datos.Read(bufer, total, bufer.Length - total)) > 0)
        {
            total += leidos;
        }

        if (total > LongitudMaximaContenido)
        {
            CryptographicOperations.ZeroMemory(bufer);
            return MotivoRechazoCredenciales.DemasiadoGrande;
        }

        contenido = bufer[..total];
        CryptographicOperations.ZeroMemory(bufer);
        return null;
    }

    /// <summary>Excepciones con que BouncyCastle informa datos truncados o mal formados.</summary>
    private static bool EsErrorDeDatos(Exception ex) =>
        ex is IOException or PgpException or UnsupportedPacketVersionException or ArgumentException
            or InvalidOperationException or InvalidCastException or NotSupportedException or FormatException
            or OverflowException or IndexOutOfRangeException;
}
