namespace ApiLambda.Contracts.Correo;

/// <summary>
/// Archivo adjunto de <see cref="EnviarCorreoRequest"/>.
/// </summary>
/// <param name="Nombre">Nombre del archivo con extensión; la extensión determina el tipo MIME.</param>
/// <param name="Contenido">Bytes del archivo; en JSON, cadena Base64.</param>
public sealed record AdjuntoCorreo(string Nombre, byte[] Contenido);
