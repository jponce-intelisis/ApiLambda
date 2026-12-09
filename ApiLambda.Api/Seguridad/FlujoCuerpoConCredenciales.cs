using System.Security.Cryptography;

namespace ApiLambda.Api.Seguridad;

/// <summary>
/// Cuerpo reescrito: <c>{</c> + las propiedades descifradas + <c>,</c> + el cuerpo original a partir de la
/// llave de apertura. Evita copiar cuerpos grandes; el binding ignora <c>credentials</c> porque ningún contrato
/// lo declara. Al liberarse borra de memoria las credenciales en claro.
/// </summary>
internal sealed class FlujoCuerpoConCredenciales : Stream
{
    private readonly byte[] prefijo;
    private readonly Stream resto;
    private int posicionPrefijo;

    /// <param name="prefijo">Bytes iniciales (incluye las credenciales en claro).</param>
    /// <param name="resto">Cuerpo original posicionado justo después de la llave de apertura.</param>
    public FlujoCuerpoConCredenciales(byte[] prefijo, Stream resto)
    {
        this.prefijo = prefijo;
        this.resto = resto;
    }

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        if (posicionPrefijo < prefijo.Length)
        {
            return CopiarPrefijo(buffer);
        }

        return resto.Read(buffer);
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        if (posicionPrefijo < prefijo.Length)
        {
            return ValueTask.FromResult(CopiarPrefijo(buffer.Span));
        }

        return resto.ReadAsync(buffer, cancellationToken);
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        CryptographicOperations.ZeroMemory(prefijo);
        base.Dispose(disposing);
    }

    private int CopiarPrefijo(Span<byte> destino)
    {
        var cantidad = Math.Min(destino.Length, prefijo.Length - posicionPrefijo);
        prefijo.AsSpan(posicionPrefijo, cantidad).CopyTo(destino);
        posicionPrefijo += cantidad;
        return cantidad;
    }
}
