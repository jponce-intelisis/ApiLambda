using ApiLambda.Application.Meta;
using ApiLambda.Application.Meta.ActualizarEstatusAnuncioMeta;
using ApiLambda.Application.Meta.ConsultarEstatusAnuncioMeta;
using ApiLambda.Contracts.Meta;

namespace ApiLambda.Tests.Unit.Meta;

public sealed class EstatusAnuncioMetaHandlersTests
{
    [Theory]
    [InlineData("ACTIVE", "Activa")]
    [InlineData("PENDING_REVIEW", "Pendiente de revisión")]
    [InlineData("CAMPAIGN_PAUSED", "Campaña pausada")]
    [InlineData("NUEVO_ESTATUS", "NUEVO_ESTATUS")]
    public async Task ConsultarAsync_MetaResponde_DevuelveElEstatusYSuTraduccion(string estatus, string descripcion)
    {
        var cliente = new ClienteMetaFalso { EstatusEfectivo = estatus };

        var resultado = await new ConsultarEstatusAnuncioMetaHandler(cliente)
            .HandleAsync(new ConsultarEstatusAnuncioMetaRequest("token-meta", " 120236 "), CancellationToken.None);

        var correcta = Assert.IsType<OperacionMetaCorrecta<EstatusAnuncioMetaResponse>>(resultado);
        Assert.Equal(new EstatusAnuncioMetaResponse("120236", estatus, descripcion), correcta.Respuesta);
        Assert.Equal(["estatus"], cliente.Operaciones);
    }

    [Fact]
    public async Task ConsultarAsync_DatosInvalidos_NoContactaAMeta()
    {
        var cliente = new ClienteMetaFalso();

        var resultado = await new ConsultarEstatusAnuncioMetaHandler(cliente)
            .HandleAsync(new ConsultarEstatusAnuncioMetaRequest("", "act_1"), CancellationToken.None);

        var invalida = Assert.IsType<SolicitudMetaInvalida<EstatusAnuncioMetaResponse>>(resultado);
        Assert.Equal(["accessToken", "anuncioId"], invalida.Errores.Keys);
        Assert.Empty(cliente.Operaciones);
    }

    [Fact]
    public async Task ConsultarAsync_MetaRechaza_DevuelveElMotivo()
    {
        var cliente = new ClienteMetaFalso { Rechazar = "estatus", MotivoRechazo = "El access token de Meta caducó. Genere uno nuevo." };

        var resultado = await new ConsultarEstatusAnuncioMetaHandler(cliente)
            .HandleAsync(new ConsultarEstatusAnuncioMetaRequest("token-meta", "120236"), CancellationToken.None);

        Assert.Equal("El access token de Meta caducó. Genere uno nuevo.", Assert.IsType<OperacionMetaRechazada<EstatusAnuncioMetaResponse>>(resultado).Motivo);
    }

    [Theory]
    [InlineData("paused", "PAUSED", "Pausada")]
    [InlineData("ACTIVE", "ACTIVE", "Activa")]
    [InlineData(" deleted ", "DELETED", "Eliminada")]
    public async Task ActualizarAsync_EstatusValido_LoEnviaEnMayusculas(string estatus, string enviado, string descripcion)
    {
        var cliente = new ClienteMetaFalso();

        var resultado = await new ActualizarEstatusAnuncioMetaHandler(cliente)
            .HandleAsync(new ActualizarEstatusAnuncioMetaRequest("token-meta", "120236", estatus), CancellationToken.None);

        var correcta = Assert.IsType<OperacionMetaCorrecta<EstatusAnuncioMetaResponse>>(resultado);
        Assert.Equal(new EstatusAnuncioMetaResponse("120236", enviado, descripcion), correcta.Respuesta);
        Assert.Equal(["actualizar"], cliente.Operaciones);
    }

    [Theory]
    [InlineData("", "No se indicó el estatus.")]
    [InlineData("PENDING_REVIEW", "El estatus 'PENDING_REVIEW' no es válido. Use ACTIVE, PAUSED, ARCHIVED o DELETED.")]
    public async Task ActualizarAsync_EstatusInvalido_NoContactaAMeta(string estatus, string mensaje)
    {
        var cliente = new ClienteMetaFalso();

        var resultado = await new ActualizarEstatusAnuncioMetaHandler(cliente)
            .HandleAsync(new ActualizarEstatusAnuncioMetaRequest("token-meta", "120236", estatus), CancellationToken.None);

        var invalida = Assert.IsType<SolicitudMetaInvalida<EstatusAnuncioMetaResponse>>(resultado);
        Assert.Equal(mensaje, Assert.Single(invalida.Errores["estatus"]));
        Assert.Empty(cliente.Operaciones);
    }

    [Fact]
    public async Task ActualizarAsync_MetaRechaza_DevuelveElMotivo()
    {
        var cliente = new ClienteMetaFalso { Rechazar = "actualizar", MotivoRechazo = "Sin permiso." };

        var resultado = await new ActualizarEstatusAnuncioMetaHandler(cliente)
            .HandleAsync(new ActualizarEstatusAnuncioMetaRequest("token-meta", "120236", "ACTIVE"), CancellationToken.None);

        Assert.Equal("Sin permiso.", Assert.IsType<OperacionMetaRechazada<EstatusAnuncioMetaResponse>>(resultado).Motivo);
    }

    [Fact]
    public void ToString_NoIncluyeElToken()
    {
        Assert.DoesNotContain("token-meta", new ConsultarEstatusAnuncioMetaRequest("token-meta", "1").ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("token-meta", new ActualizarEstatusAnuncioMetaRequest("token-meta", "1", "ACTIVE").ToString(), StringComparison.Ordinal);
    }
}
