using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;
using ApiLambda.Application.Abstracciones;
using ApiLambda.Contracts.Correo;
using ApiLambda.Infrastructure.Correo;

namespace ApiLambda.Tests.Unit.Correo;

public sealed partial class MensajeMimeGmailTests
{
    private const string Limite = "=_limite_prueba";

    [Fact]
    public void Crear_SinAdjuntos_GeneraUnaParteHtmlEnBase64ConSaltosCrlf()
    {
        var mime = Texto(new MensajeGmail("avisos@empresa.com", "avisos@empresa.com", ["uno@cliente.com", "dos@cliente.com"], "Prueba", "<p>Hola</p>", []));

        Assert.Equal(
            "From: avisos@empresa.com\r\n" +
            "To: uno@cliente.com,\r\n dos@cliente.com\r\n" +
            "Subject: Prueba\r\n" +
            "MIME-Version: 1.0\r\n" +
            "Content-Type: text/html; charset=UTF-8\r\n" +
            "Content-Transfer-Encoding: base64\r\n" +
            "\r\n" +
            Convert.ToBase64String("<p>Hola</p>"u8) + "\r\n",
            mime);
    }

    [Fact]
    public void Crear_ConAdjuntos_GeneraMultipartConTipoMimeYNombres()
    {
        var mime = Texto(new MensajeGmail(
            "avisos@empresa.com",
            "Avisos <avisos@empresa.com>",
            ["destino@cliente.com"],
            "Factura",
            "<p>Adjunto</p>",
            [new AdjuntoCorreo("factura.pdf", "%PDF-1.7"u8.ToArray()), new AdjuntoCorreo("Año \"2026\".txt", "hola"u8.ToArray())]));

        Assert.Contains("From: Avisos <avisos@empresa.com>\r\n", mime, StringComparison.Ordinal);
        Assert.Contains($"Content-Type: multipart/mixed; boundary=\"{Limite}\"\r\n\r\n--{Limite}\r\nContent-Type: text/html; charset=UTF-8\r\n", mime, StringComparison.Ordinal);
        Assert.Contains(
            $"--{Limite}\r\n" +
            "Content-Type: application/pdf; name=\"factura.pdf\"\r\n" +
            "Content-Transfer-Encoding: base64\r\n" +
            "Content-Disposition: attachment; filename=\"factura.pdf\"\r\n" +
            "\r\n" +
            Convert.ToBase64String("%PDF-1.7"u8) + "\r\n",
            mime,
            StringComparison.Ordinal);

        // Nombre no ASCII: comillas sustituidas, name con RFC 2047 y filename* con RFC 2231.
        Assert.Contains("Content-Disposition: attachment; filename*=UTF-8''A%C3%B1o%20%272026%27.txt\r\n", mime, StringComparison.Ordinal);
        Assert.Contains("Content-Type: text/plain; name=\"=?UTF-8?B?", mime, StringComparison.Ordinal);
        Assert.EndsWith($"--{Limite}--\r\n", mime, StringComparison.Ordinal);
        Assert.DoesNotMatch(LfSinCr(), mime);
    }

    [Fact]
    public void Crear_AsuntoConSaltoDeLinea_NoInyectaCabeceras()
    {
        var mime = Texto(new MensajeGmail("a@empresa.com", "a@empresa.com", ["b@cliente.com"], "Hola\r\nBcc: espia@otro.com", "x", []));

        Assert.Contains("Subject: Hola Bcc: espia@otro.com\r\n", mime, StringComparison.Ordinal);
        Assert.DoesNotContain("\r\nBcc:", mime, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Asunto ASCII")]
    [InlineData("")]
    public void CodificarCabecera_Ascii_NoLaModifica(string asunto)
    {
        Assert.Equal(asunto, MensajeMimeGmail.CodificarCabecera(asunto));
    }

    [Fact]
    public void CodificarCabecera_NoAscii_GeneraEncodedWordsCortosQueRecuperanElTexto()
    {
        var asunto = "Facturación de octubre: año fiscal 2026, señor Muñoz 👨‍👩‍👧 — revisión pendiente";

        var codificado = MensajeMimeGmail.CodificarCabecera(asunto);

        var palabras = codificado.Split("\r\n ");
        Assert.True(palabras.Length > 1);
        Assert.All(palabras, p => Assert.InRange(p.Length, 1, 75));
        var bytes = palabras.SelectMany(p => Convert.FromBase64String(p["=?UTF-8?B?".Length..^2])).ToArray();
        Assert.Equal(asunto, new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes));

        // Ninguna palabra parte un carácter: cada una es UTF-8 válido por sí sola.
        Assert.All(palabras, p => new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(Convert.FromBase64String(p["=?UTF-8?B?".Length..^2])));
    }

    [Theory]
    [InlineData("ana@cliente.com", "ana@cliente.com")]
    [InlineData("Ana Ruiz <ana@cliente.com>", "Ana Ruiz <ana@cliente.com>")]
    [InlineData("\"Ruiz, Ana\" <ana@cliente.com>", "\"Ruiz, Ana\" <ana@cliente.com>")]
    [InlineData("Ana López <ana@cliente.com>", "=?UTF-8?B?QW5hIEzDs3Bleg==?= <ana@cliente.com>")]
    public void FormatearDireccion_ConOSinNombre_CodificaSoloElNombre(string direccion, string esperada)
    {
        Assert.Equal(esperada, MensajeMimeGmail.FormatearDireccion(direccion));
        Assert.True(MailAddress.TryCreate(MensajeMimeGmail.FormatearDireccion(direccion), out _));
    }

    private static string Texto(MensajeGmail mensaje) => Encoding.UTF8.GetString(MensajeMimeGmail.Crear(mensaje, Limite));

    [GeneratedRegex("(?<!\r)\n")]
    private static partial Regex LfSinCr();
}
