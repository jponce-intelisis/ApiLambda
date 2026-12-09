using ApiLambda.Application.Abstracciones;
using ApiLambda.Application.Linkedin;
using ApiLambda.Application.Linkedin.CambiarEstadoPublicidadLinkedin;
using ApiLambda.Application.Linkedin.ConsultarEstadoCampanaLinkedin;
using ApiLambda.Contracts.Linkedin;
using Microsoft.Extensions.Time.Testing;

namespace ApiLambda.Tests.Unit.Linkedin;

public sealed class EstadoPublicidadLinkedinHandlersTests
{
    private static readonly CreativeLeidoLinkedin CreativePausado = new("urn:li:sponsoredCreative:1", "PAUSED", "APPROVED");
    private static readonly CreativeLeidoLinkedin CreativeActivo = new("urn:li:sponsoredCreative:2", "ACTIVE", "PENDING");

    // ── CambiarEstadoPublicidad ──

    [Fact]
    public async Task CambiarAsync_ActivarBorradorConGrupoPausado_ActivaGrupoCampanaYCreatives()
    {
        var cliente = new ClienteLinkedinFalso
        {
            Campana = ClienteLinkedinFalso.CampanaDePrueba("DRAFT"),
            CampanaReleida = ClienteLinkedinFalso.CampanaDePrueba("ACTIVE", entrega: ["RUNNABLE"]),
            EstadoGrupo = "PAUSED",
            Creatives = [CreativePausado, CreativeActivo],
        };

        var resultado = await CrearHandler(cliente).HandleAsync(Solicitud(activar: true), CancellationToken.None);

        var r = Assert.IsType<OperacionLinkedinCorrecta<CambiarEstadoPublicidadLinkedinResponse>>(resultado).Respuesta;
        Assert.Equal(("929623786", "DRAFT", "ACTIVE", false, "Publicándose"), (r.IdCampania, r.EstadoAnterior, r.EstadoNuevo, r.SinCambios, r.Entrega));
        Assert.Equal(
            [("grupo", "700", "ACTIVE"), ("campana", "929623786", "ACTIVE"), ("creative", "urn:li:sponsoredCreative:1", "ACTIVE")],
            cliente.CambiosEstado);
        Assert.Contains(r.Bitacora, l => l.Contains("urn:li:sponsoredCreative:2 ya está ACTIVE", StringComparison.Ordinal));
        Assert.Equal(2, cliente.Operaciones.Count(o => o == "leerCampana"));
    }

    [Fact]
    public async Task CambiarAsync_TodoYaEnElEstadoPedido_NoEnviaCambiosNiReleeLaCampana()
    {
        var cliente = new ClienteLinkedinFalso
        {
            Campana = ClienteLinkedinFalso.CampanaDePrueba("PAUSED"),
            EstadoGrupo = "PAUSED",
            Creatives = [CreativePausado],
        };

        var resultado = await CrearHandler(cliente).HandleAsync(Solicitud(activar: false), CancellationToken.None);

        var r = Assert.IsType<OperacionLinkedinCorrecta<CambiarEstadoPublicidadLinkedinResponse>>(resultado).Respuesta;
        Assert.Equal(("PAUSED", "PAUSED", true), (r.EstadoAnterior, r.EstadoNuevo, r.SinCambios));
        Assert.Equal("No se publica (Pausada)", r.Entrega);
        Assert.Empty(cliente.CambiosEstado);
        Assert.Single(cliente.Operaciones, o => o == "leerCampana");
    }

    [Fact]
    public async Task CambiarAsync_PausarBorrador_LaCampanaYaCuentaComoInactiva()
    {
        var cliente = new ClienteLinkedinFalso { Campana = ClienteLinkedinFalso.CampanaDePrueba("DRAFT"), EstadoGrupo = "ACTIVE" };

        var resultado = await CrearHandler(cliente).HandleAsync(Solicitud(activar: false), CancellationToken.None);

        Assert.IsType<OperacionLinkedinCorrecta<CambiarEstadoPublicidadLinkedinResponse>>(resultado);
        Assert.Equal([("grupo", "700", "PAUSED")], cliente.CambiosEstado);
    }

    [Fact]
    public async Task CambiarAsync_PausarConCreativeEnRevision_AnotaUnAvisoYContinua()
    {
        var cliente = new ClienteLinkedinFalso
        {
            Campana = ClienteLinkedinFalso.CampanaDePrueba("ACTIVE"),
            CampanaReleida = ClienteLinkedinFalso.CampanaDePrueba("PAUSED"),
            Creatives = [CreativeActivo],
            CreativesEnRevision = new HashSet<string> { CreativeActivo.Urn },
        };

        var resultado = await CrearHandler(cliente).HandleAsync(Solicitud(activar: false), CancellationToken.None);

        var r = Assert.IsType<OperacionLinkedinCorrecta<CambiarEstadoPublicidadLinkedinResponse>>(resultado).Respuesta;
        Assert.Equal(("ACTIVE", "PAUSED", false), (r.EstadoAnterior, r.EstadoNuevo, r.SinCambios));
        Assert.Contains(
            "AVISO: no se pudo pausar el creative urn:li:sponsoredCreative:2 (revisión: PENDING): Creative under review cannot be paused. No se sirve porque la campaña no está activa.",
            r.Bitacora);
    }

    [Fact]
    public async Task CambiarAsync_LinkedinReportaOtroEstadoTrasElCambio_AnotaUnAviso()
    {
        var cliente = new ClienteLinkedinFalso
        {
            Campana = ClienteLinkedinFalso.CampanaDePrueba("PAUSED"),
            CampanaReleida = ClienteLinkedinFalso.CampanaDePrueba("PAUSED"),
        };

        var resultado = await CrearHandler(cliente).HandleAsync(Solicitud(activar: true), CancellationToken.None);

        var r = Assert.IsType<OperacionLinkedinCorrecta<CambiarEstadoPublicidadLinkedinResponse>>(resultado).Respuesta;
        Assert.Equal("PAUSED", r.EstadoNuevo);
        Assert.Contains(r.Bitacora, l => l.StartsWith("AVISO: LinkedIn reporta PAUSED tras el cambio (se esperaba ACTIVE).", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("COMPLETED", true, "La campaña está en estado COMPLETED y ya no puede activarse.")]
    [InlineData("ARCHIVED", false, "La campaña está en estado ARCHIVED y ya no puede pausarse.")]
    public async Task CambiarAsync_CampanaEnEstadoFinal_Rechaza(string estado, bool activar, string motivo)
    {
        var cliente = new ClienteLinkedinFalso { Campana = ClienteLinkedinFalso.CampanaDePrueba(estado) };

        var resultado = await CrearHandler(cliente).HandleAsync(Solicitud(activar), CancellationToken.None);

        Assert.Equal(motivo, Assert.IsType<OperacionLinkedinRechazada<CambiarEstadoPublicidadLinkedinResponse>>(resultado).Motivo);
        Assert.Empty(cliente.CambiosEstado);
    }

    [Fact]
    public async Task CambiarAsync_ActivarConFechaFinVencida_Rechaza()
    {
        var cliente = new ClienteLinkedinFalso
        {
            Campana = ClienteLinkedinFalso.CampanaDePrueba("PAUSED", fin: new DateTime(2026, 11, 1, 6, 0, 0, DateTimeKind.Utc)),
        };

        var resultado = await CrearHandler(cliente).HandleAsync(Solicitud(activar: true), CancellationToken.None);

        Assert.Equal(
            "La fecha de fin de la campaña (2026-11-01 06:00 UTC) ya pasó; no puede activarse.",
            Assert.IsType<OperacionLinkedinRechazada<CambiarEstadoPublicidadLinkedinResponse>>(resultado).Motivo);
    }

    [Fact]
    public async Task CambiarAsync_ActivarConGrupoArchivado_Rechaza()
    {
        var cliente = new ClienteLinkedinFalso { Campana = ClienteLinkedinFalso.CampanaDePrueba("PAUSED"), EstadoGrupo = "ARCHIVED" };

        var resultado = await CrearHandler(cliente).HandleAsync(Solicitud(activar: true), CancellationToken.None);

        Assert.Equal(
            "El grupo de campañas urn:li:sponsoredCampaignGroup:700 está en estado ARCHIVED y no puede reactivarse.",
            Assert.IsType<OperacionLinkedinRechazada<CambiarEstadoPublicidadLinkedinResponse>>(resultado).Motivo);
    }

    [Fact]
    public async Task CambiarAsync_CampanaInexistente_IndicaCampanaYCuenta()
    {
        var cliente = new ClienteLinkedinFalso { Rechazar = "leerCampana", EstadoHttpRechazo = 404 };

        var resultado = await CrearHandler(cliente).HandleAsync(Solicitud(activar: true), CancellationToken.None);

        Assert.Equal(
            "No se encontró la campaña 929623786 en la cuenta 512345678.",
            Assert.IsType<OperacionLinkedinRechazada<CambiarEstadoPublicidadLinkedinResponse>>(resultado).Motivo);
    }

    [Fact]
    public async Task CambiarAsync_DatosInvalidos_NoContactaALinkedin()
    {
        var cliente = new ClienteLinkedinFalso();
        var solicitud = new CambiarEstadoPublicidadLinkedinRequest("", "secreto", "refresh", null, "urn:li:sponsoredAccount:abc", "929623786", null);

        var resultado = await CrearHandler(cliente).HandleAsync(solicitud, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudLinkedinInvalida<CambiarEstadoPublicidadLinkedinResponse>>(resultado);
        Assert.Equal(["clientId", "cuentaPublicitariaId", "activar"], invalida.Errores.Keys);
        Assert.Empty(cliente.Operaciones);
    }

    // ── GetCampaignStatus ──

    [Fact]
    public async Task ConsultarAsync_CampanaActiva_DevuelveLosTextosEnEspanol()
    {
        var cliente = new ClienteLinkedinFalso
        {
            Campana = ClienteLinkedinFalso.CampanaDePrueba("ACTIVE", entrega: ["CAMPAIGN_GROUP_STATUS_HOLD", "BILLING_HOLD"]),
        };
        var solicitud = new ConsultarEstadoCampanaLinkedinRequest("cliente", "secreto", "refresh", "202610", "512345678", "urn:li:sponsoredCampaign:929623786");

        var resultado = await new ConsultarEstadoCampanaLinkedinHandler(cliente).HandleAsync(solicitud, CancellationToken.None);

        var r = Assert.IsType<OperacionLinkedinCorrecta<EstadoCampanaLinkedinResponse>>(resultado).Respuesta;
        Assert.Equal(("929623786", "camp_01012026_000000", "Activa"), (r.IdCampania, r.Nombre, r.Estado));
        Assert.Equal("El grupo de campañas no está activo; Falta método de pago o hay un problema de facturación", r.Entrega);
        Assert.Equal(
            ("Generación de contactos (leads)", "Contenido patrocinado", "Costo por clic (CPC)"),
            (r.Objetivo, r.TipoAnuncio, r.TipoCosto));
        Assert.Equal((250m, 7500m, "MXN"), (r.PresupuestoDiario, r.PresupuestoTotal, r.Moneda));
        Assert.Equal(("ACTIVE", 2), (r.CodigoEstado, r.CodigosEntrega.Count));
        Assert.Equal("202610", cliente.VersionPedida);
        Assert.Equal(["sesion", "leerCampana"], cliente.Operaciones);
    }

    [Fact]
    public async Task ConsultarAsync_CodigosFueraDelCatalogo_LosDevuelveTalCual()
    {
        var cliente = new ClienteLinkedinFalso
        {
            Campana = ClienteLinkedinFalso.CampanaDePrueba("ACTIVE") with { Objetivo = "NUEVO_OBJETIVO", TipoCosto = null },
        };

        var resultado = await new ConsultarEstadoCampanaLinkedinHandler(cliente).HandleAsync(SolicitudConsulta(), CancellationToken.None);

        var r = Assert.IsType<OperacionLinkedinCorrecta<EstadoCampanaLinkedinResponse>>(resultado).Respuesta;
        Assert.Equal(("NUEVO_OBJETIVO", "", "Publicándose"), (r.Objetivo, r.TipoCosto, r.Entrega));
    }

    [Fact]
    public async Task ConsultarAsync_CampanaInexistente_IndicaCampanaYCuenta()
    {
        var cliente = new ClienteLinkedinFalso { Rechazar = "leerCampana", EstadoHttpRechazo = 404 };

        var resultado = await new ConsultarEstadoCampanaLinkedinHandler(cliente).HandleAsync(SolicitudConsulta(), CancellationToken.None);

        Assert.Equal(
            "No se encontró la campaña 929623786 en la cuenta 512345678.",
            Assert.IsType<OperacionLinkedinRechazada<EstadoCampanaLinkedinResponse>>(resultado).Motivo);
    }

    [Fact]
    public async Task ConsultarAsync_LinkedinRechazaElToken_DevuelveElMotivo()
    {
        var cliente = new ClienteLinkedinFalso { Rechazar = "sesion", MotivoRechazo = "El Client Secret no es válido." };

        var resultado = await new ConsultarEstadoCampanaLinkedinHandler(cliente).HandleAsync(SolicitudConsulta(), CancellationToken.None);

        Assert.Equal("El Client Secret no es válido.", Assert.IsType<OperacionLinkedinRechazada<EstadoCampanaLinkedinResponse>>(resultado).Motivo);
    }

    [Fact]
    public async Task ConsultarAsync_DatosInvalidos_NoContactaALinkedin()
    {
        var cliente = new ClienteLinkedinFalso();
        var solicitud = new ConsultarEstadoCampanaLinkedinRequest("cliente", "secreto", "", "v1", "", "urn:li:sponsoredCampaignGroup:1");

        var resultado = await new ConsultarEstadoCampanaLinkedinHandler(cliente).HandleAsync(solicitud, CancellationToken.None);

        var invalida = Assert.IsType<SolicitudLinkedinInvalida<EstadoCampanaLinkedinResponse>>(resultado);
        Assert.Equal(["refreshToken", "version", "accountId", "campaignUrn"], invalida.Errores.Keys);
        Assert.Empty(cliente.Operaciones);
    }

    public static CambiarEstadoPublicidadLinkedinRequest Solicitud(bool activar) =>
        new("cliente", "secreto", "refresh", null, "512345678", "urn:li:sponsoredCampaign:929623786", activar);

    public static ConsultarEstadoCampanaLinkedinRequest SolicitudConsulta() =>
        new("cliente", "secreto", "refresh", null, "512345678", "929623786");

    private static CambiarEstadoPublicidadLinkedinHandler CrearHandler(ClienteLinkedinFalso cliente) =>
        new(cliente, new FakeTimeProvider(CrearPublicidadLinkedinHandlerTests.Ahora));
}
