using ApiLambda.Application.Abstracciones;
using ApiLambda.Application.Twilio;
using ApiLambda.Application.Twilio.EnviarPlantillaWhatsappTwilio;
using ApiLambda.Application.Twilio.EnviarSmsTwilio;
using ApiLambda.Application.Twilio.EnviarWhatsappTwilio;
using ApiLambda.Contracts.Twilio;

namespace ApiLambda.Tests.Unit.Twilio;

public sealed class TwilioHandlersTests
{
    public const string AccountSid = "AC0123456789abcdef0123456789abcdef";
    public const string AuthToken = "token-secreto-de-twilio";
    public const string ContentSid = "HX0123456789abcdef0123456789abcdef";

    public static EnviarSmsTwilioRequest Sms() => new(AccountSid, AuthToken, "+14155238886", "+5215512345678", "Hola");

    public static EnviarWhatsappTwilioRequest Whatsapp() => new(AccountSid, AuthToken, "+14155238886", "+5215512345678", "Hola", null);

    public static EnviarPlantillaWhatsappTwilioRequest Plantilla() => new(AccountSid, AuthToken, "+14155238886", "55 1234 5678", ContentSid, """{"1":"Alfredo","2":"FOLIO-123"}""");

    // --- SMS ---------------------------------------------------------------------------------

    [Fact]
    public async Task Sms_SolicitudValida_EnviaSinPrefijoWhatsappYDevuelveElSid()
    {
        var cliente = new ClienteTwilioFalso();

        var resultado = await new EnviarSmsTwilioHandler(cliente).HandleAsync(Sms() with { To = "+52 (55) 1234-5678" }, CancellationToken.None);

        var correcta = Assert.IsType<OperacionTwilioCorrecta<MensajeTwilioResponse>>(resultado);
        Assert.Equal("SM123", correcta.Respuesta.Sid);
        var (credenciales, mensaje) = Assert.Single(cliente.Enviados);
        Assert.Equal(new CredencialesTwilio(AccountSid, AuthToken), credenciales);
        Assert.Equal(("+14155238886", "+525512345678", "Hola"), (mensaje.De, mensaje.Para, mensaje.Texto));
        Assert.Empty(mensaje.Archivos);
        Assert.Null(mensaje.PlantillaSid);
    }

    [Theory]
    [InlineData("MiEmpresa")]
    [InlineData("CRM 2026")]
    public async Task Sms_RemitenteAlfanumerico_LoAcepta(string remitente)
    {
        var cliente = new ClienteTwilioFalso();

        var resultado = await new EnviarSmsTwilioHandler(cliente).HandleAsync(Sms() with { FromNumber = remitente }, CancellationToken.None);

        Assert.IsType<OperacionTwilioCorrecta<MensajeTwilioResponse>>(resultado);
        Assert.Equal(remitente, Assert.Single(cliente.Enviados).Mensaje.De);
    }

    [Fact]
    public async Task Sms_TodoVacio_InformaTodosLosErroresSinContactarATwilio()
    {
        var cliente = new ClienteTwilioFalso();

        var resultado = await new EnviarSmsTwilioHandler(cliente).HandleAsync(new EnviarSmsTwilioRequest(null, " ", null, null, null), CancellationToken.None);

        var invalida = Assert.IsType<SolicitudTwilioInvalida<MensajeTwilioResponse>>(resultado);
        Assert.Equal(["accountSid", "authToken", "fromNumber", "to", "message"], invalida.Errores.Keys);
        Assert.Empty(cliente.Enviados);
    }

    [Theory]
    [InlineData("AC123")]
    [InlineData("AC0123456789abcdef0123456789abcdef/../Otro")]
    [InlineData("SK0123456789abcdef0123456789abcdef")]
    public async Task Sms_AccountSidMalFormado_LoRechazaPorqueVaEnLaUrl(string sid)
    {
        var resultado = await new EnviarSmsTwilioHandler(new ClienteTwilioFalso()).HandleAsync(Sms() with { AccountSid = sid }, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudTwilioInvalida<MensajeTwilioResponse>>(resultado);
        Assert.Equal(["accountSid"], invalida.Errores.Keys);
    }

    [Fact]
    public async Task Sms_TextoDemasiadoLargoYNumerosInvalidos_LoInforma()
    {
        var resultado = await new EnviarSmsTwilioHandler(new ClienteTwilioFalso()).HandleAsync(
            Sms() with { FromNumber = "14155238886", To = "abc", Message = new string('x', 1601) }, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudTwilioInvalida<MensajeTwilioResponse>>(resultado);
        Assert.Equal(["fromNumber", "to", "message"], invalida.Errores.Keys);
        Assert.Equal("El mensaje tiene 1601 caracteres; Twilio admite hasta 1600.", Assert.Single(invalida.Errores["message"]));
    }

    [Fact]
    public async Task Sms_TwilioRechaza_DevuelveElMotivo()
    {
        var resultado = await new EnviarSmsTwilioHandler(new ClienteTwilioFalso { MotivoRechazo = "Número inválido." }).HandleAsync(Sms(), CancellationToken.None);

        Assert.Equal(new OperacionTwilioRechazada<MensajeTwilioResponse>("Número inválido."), resultado);
    }

    // --- WhatsApp ----------------------------------------------------------------------------

    [Fact]
    public async Task Whatsapp_ConArchivos_AgregaElPrefijoUnaVezYValidaLasUrl()
    {
        var cliente = new ClienteTwilioFalso();
        var solicitud = Whatsapp() with
        {
            FromNumber = "whatsapp:+14155238886",
            MediaUrls = " https://cdn.empresa.com/catalogo.pdf?token=abc ; ;https://cdn.empresa.com/foto.JPG",
        };

        var resultado = await new EnviarWhatsappTwilioHandler(cliente).HandleAsync(solicitud, CancellationToken.None);

        Assert.IsType<OperacionTwilioCorrecta<MensajeTwilioResponse>>(resultado);
        var mensaje = Assert.Single(cliente.Enviados).Mensaje;
        Assert.Equal(("whatsapp:+14155238886", "whatsapp:+5215512345678"), (mensaje.De, mensaje.Para));
        Assert.Equal(["https://cdn.empresa.com/catalogo.pdf?token=abc", "https://cdn.empresa.com/foto.JPG"], mensaje.Archivos.Select(a => a.AbsoluteUri));
    }

    [Fact]
    public async Task Whatsapp_SoloArchivo_NoExigeTexto()
    {
        var cliente = new ClienteTwilioFalso();

        var resultado = await new EnviarWhatsappTwilioHandler(cliente).HandleAsync(Whatsapp() with { Message = " ", MediaUrls = "https://x.mx/a.mp4" }, CancellationToken.None);

        Assert.IsType<OperacionTwilioCorrecta<MensajeTwilioResponse>>(resultado);
        Assert.Null(Assert.Single(cliente.Enviados).Mensaje.Texto);
    }

    [Fact]
    public async Task Whatsapp_ArchivosNoPermitidos_ExplicaCadaUno()
    {
        var urls = "https://x.mx/sticker.webp;https://x.mx/programa.exe;ftp://x.mx/a.pdf;no-es-url";

        var resultado = await new EnviarWhatsappTwilioHandler(new ClienteTwilioFalso()).HandleAsync(Whatsapp() with { MediaUrls = urls }, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudTwilioInvalida<MensajeTwilioResponse>>(resultado);
        Assert.Equal(
            [
                "El archivo 'https://x.mx/sticker.webp' no es un tipo permitido por Twilio. MIME detectado: image/webp.",
                "El archivo 'https://x.mx/programa.exe' no es un tipo permitido por Twilio. MIME detectado: desconocido.",
                "'ftp://x.mx/a.pdf' no es una URL http(s) válida. Twilio descarga el archivo desde una URL pública.",
                "'no-es-url' no es una URL http(s) válida. Twilio descarga el archivo desde una URL pública.",
            ],
            invalida.Errores["mediaUrls"]);
    }

    [Fact]
    public async Task Whatsapp_MasDeDiezArchivos_LoRechaza()
    {
        var urls = string.Join(";", Enumerable.Range(1, 11).Select(i => $"https://x.mx/{i}.png"));

        var resultado = await new EnviarWhatsappTwilioHandler(new ClienteTwilioFalso()).HandleAsync(Whatsapp() with { MediaUrls = urls }, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudTwilioInvalida<MensajeTwilioResponse>>(resultado);
        Assert.Equal("Se indicaron 11 archivos; Twilio admite hasta 10 por mensaje.", Assert.Single(invalida.Errores["mediaUrls"]));
    }

    [Theory]
    [InlineData("5512345678")]
    [InlineData("whatsapp:")]
    [InlineData("+0123456789")]
    public async Task Whatsapp_NumeroSinFormatoInternacional_LoRechaza(string numero)
    {
        var resultado = await new EnviarWhatsappTwilioHandler(new ClienteTwilioFalso()).HandleAsync(Whatsapp() with { To = numero }, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudTwilioInvalida<MensajeTwilioResponse>>(resultado);
        Assert.Equal(["to"], invalida.Errores.Keys);
    }

    [Fact]
    public async Task Whatsapp_SinTextoNiArchivos_LoRechaza()
    {
        var resultado = await new EnviarWhatsappTwilioHandler(new ClienteTwilioFalso()).HandleAsync(Whatsapp() with { Message = null, MediaUrls = "" }, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudTwilioInvalida<MensajeTwilioResponse>>(resultado);
        Assert.Equal("No se indicó el texto del mensaje ni archivos.", Assert.Single(invalida.Errores["message"]));
    }

    // --- Plantilla ---------------------------------------------------------------------------

    [Theory]
    [InlineData("5512345678")]
    [InlineData("+52 55 1234 5678")]
    [InlineData("5215512345678")]
    [InlineData("whatsapp:+5215512345678")]
    [InlineData("15512345678")]
    public async Task Plantilla_NumeroDeMexico_LoEnviaComoMas521(string numero)
    {
        var cliente = new ClienteTwilioFalso();

        var resultado = await new EnviarPlantillaWhatsappTwilioHandler(cliente).HandleAsync(Plantilla() with { To = numero }, CancellationToken.None);

        Assert.IsType<OperacionTwilioCorrecta<MensajeTwilioResponse>>(resultado);
        Assert.Equal("whatsapp:+5215512345678", Assert.Single(cliente.Enviados).Mensaje.Para);
    }

    [Fact]
    public async Task Plantilla_DiezDigitosQueEmpiezanCon52_NoLosRecorta()
    {
        // El CLR quitaba el 52 siempre y rechazaba el número por quedar con 8 dígitos.
        var cliente = new ClienteTwilioFalso();

        await new EnviarPlantillaWhatsappTwilioHandler(cliente).HandleAsync(Plantilla() with { To = "5212345678" }, CancellationToken.None);

        Assert.Equal("whatsapp:+5215212345678", Assert.Single(cliente.Enviados).Mensaje.Para);
    }

    [Fact]
    public async Task Plantilla_SolicitudValida_EnviaContentSidYVariablesComoTexto()
    {
        var cliente = new ClienteTwilioFalso();

        await new EnviarPlantillaWhatsappTwilioHandler(cliente).HandleAsync(Plantilla() with { VariablesJson = """{"1":"Ana","2":123,"3":true,"4":null}""" }, CancellationToken.None);

        var mensaje = Assert.Single(cliente.Enviados).Mensaje;
        Assert.Equal(("whatsapp:+14155238886", ContentSid, null), (mensaje.De, mensaje.PlantillaSid, mensaje.Texto));
        Assert.Equal("""{"1":"Ana","2":"123","3":"true","4":""}""", mensaje.VariablesPlantilla);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    [InlineData("{}")]
    public async Task Plantilla_SinVariables_NoEnviaContentVariables(string? variables)
    {
        var cliente = new ClienteTwilioFalso();

        await new EnviarPlantillaWhatsappTwilioHandler(cliente).HandleAsync(Plantilla() with { VariablesJson = variables }, CancellationToken.None);

        Assert.Null(Assert.Single(cliente.Enviados).Mensaje.VariablesPlantilla);
    }

    [Theory]
    [InlineData("no es json", "Las variables de la plantilla no son un JSON válido.")]
    [InlineData("""["a","b"]""", "Las variables de la plantilla deben ser un objeto JSON")]
    [InlineData("""{"1":{"a":1}}""", "La variable '1' de la plantilla debe ser un texto o un número.")]
    public async Task Plantilla_VariablesInvalidas_LoInforma(string variables, string inicioMensaje)
    {
        var resultado = await new EnviarPlantillaWhatsappTwilioHandler(new ClienteTwilioFalso()).HandleAsync(Plantilla() with { VariablesJson = variables }, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudTwilioInvalida<MensajeTwilioResponse>>(resultado);
        Assert.StartsWith(inicioMensaje, Assert.Single(invalida.Errores["variablesJson"]), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Plantilla_DatosInvalidos_InformaTodosLosErrores()
    {
        var cliente = new ClienteTwilioFalso();

        var resultado = await new EnviarPlantillaWhatsappTwilioHandler(cliente).HandleAsync(
            new EnviarPlantillaWhatsappTwilioRequest(AccountSid, AuthToken, "+14155238886", "123", "HX123", null), CancellationToken.None);

        var invalida = Assert.IsType<SolicitudTwilioInvalida<MensajeTwilioResponse>>(resultado);
        Assert.Equal(["to", "contentSid"], invalida.Errores.Keys);
        Assert.Empty(cliente.Enviados);
    }

    [Fact]
    public void ToString_NoIncluyeElAuthToken()
    {
        Assert.DoesNotContain(AuthToken, Sms().ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(AuthToken, Whatsapp().ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(AuthToken, Plantilla().ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(AuthToken, new CredencialesTwilio(AccountSid, AuthToken).ToString(), StringComparison.Ordinal);
    }
}
